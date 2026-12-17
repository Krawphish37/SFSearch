// The stored queries "unused" and "npc-template" (2.6.3), each held against the same question asked of Mutagen.
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;
using SFSearch.Query;
using static SFSearch.Query.Tests.Ctx;

namespace SFSearch.Query.Tests;

static class StoredWalks
{
    const string KGC = "kgcdoom.esm";

    static List<string> Cols(QueryAnswer a, params string[] columns)
    {
        var at = columns.Select(col =>
        {
            int i = a.Columns.FindIndex(x => x.Equals(col, StringComparison.OrdinalIgnoreCase));
            if (i < 0) throw new TestFailed($"the answer has no column {col} (it has {string.Join(", ", a.Columns)})");
            return i;
        }).ToArray();
        return a.Rows.Select(r => string.Join(" | ", at.Select(i => (r[i]?.ToString() ?? "").ToLowerInvariant()))).ToList();
    }

    static string Key(FormKey? k) => k is { IsNull: false } v ? v.ToString().ToLowerInvariant() : "";

    public static string Run(Ctx c)
    {
        var lib = Stored.Lib(c);
        var said = new List<string>();

        // ---- unused: the plugin's own records that no other record of the plugin links to, as Mutagen lists links.
        // A record that holds other records gives their links too in Mutagen; the Links table has each link under the
        // record it is written in, so the links of the records inside are taken off (as in stored-mutagen).
        {
            var mod = c.Mod(KGC);
            var all = mod.EnumerateMajorRecords().ToList();
            var own = new Dictionary<FormKey, Dictionary<FormKey, int>>();
            Dictionary<FormKey, int> Own(IMajorRecordGetter rec)
            {
                if (own.TryGetValue(rec.FormKey, out var have)) return have;
                var full = new Dictionary<FormKey, int>();
                foreach (var link in rec.EnumerateFormLinks()) if (!link.IsNull) full[link.FormKey] = full.GetValueOrDefault(link.FormKey) + 1;
                if (rec is IMajorRecordGetterEnumerable holder)
                    foreach (var inner in holder.EnumerateMajorRecords())
                    {
                        if (inner.FormKey == rec.FormKey) continue;
                        foreach (var (k, n) in Own(inner)) { int left = full.GetValueOrDefault(k) - n; if (left > 0) full[k] = left; else full.Remove(k); }
                    }
                return own[rec.FormKey] = full;
            }
            var pointedAt = new HashSet<FormKey>();
            foreach (var rec in all)
                foreach (var key in Own(rec).Keys)
                    if (key != rec.FormKey) pointedAt.Add(key);
            var want = all.Where(r => r.FormKey.ModKey == mod.ModKey && !pointedAt.Contains(r.FormKey)).Select(r => Key(r.FormKey)).Distinct().ToList();
            var everything = Stored.Ok(lib, "unused", $"plugin={KGC} all=1").Tables[0].Answer;
            Same($"unused of {KGC}, all=1", Cols(everything, "FormKey"), want, ordered: false);
            var usual = Stored.Ok(lib, "unused", $"plugin={KGC}").Tables[0].Answer;
            var marked = Cols(everything, "FormKey", "Remark").Where(l => !l.EndsWith(" | ", StringComparison.Ordinal)).ToList();
            Check(marked.Count > 0, "all=1 marks no record type the game uses without a link");
            Same($"unused of {KGC}", Cols(usual, "FormKey"), Cols(everything, "FormKey", "Remark").Where(l => l.EndsWith(" | ", StringComparison.Ordinal)).Select(l => l[..^3]).ToList(), ordered: false);
            Check(Cols(usual, "Remark").All(r => r.Length == 0), "a row without all=1 has a remark");
            var keywords = Stored.Ok(lib, "unused", $"plugin={KGC} type=LMSW").Tables[0].Answer;
            Check(Cols(keywords, "Sig").All(s => s == "lmsw") && keywords.Rows.Count == Cols(usual, "Sig").Count(s => s == "lmsw"), "type=LMSW doesn't give the LMSW rows of the whole answer");
            said.Add($"unused {KGC}: {all.Count:N0} records, {want.Count:N0} of its own with no link from another record, as Mutagen lists links; {usual.Rows.Count} of them of a type that needs a link, {marked.Count:N0} marked");
        }

        // ---- npc-template: the walk for factions over every NPC of the load order, done again on Mutagen's winners
        {
            var lo = new Mutagen.Bethesda.Plugins.Order.LoadOrder<Mutagen.Bethesda.Plugins.Order.IModListingGetter<IStarfieldModGetter>>(
                MutagenOrder.Loaded(c).Select(m => (Mutagen.Bethesda.Plugins.Order.IModListingGetter<IStarfieldModGetter>)new Mutagen.Bethesda.Plugins.Order.ModListing<IStarfieldModGetter>(m, enabled: true)));
            var npcs = lo.PriorityOrder.Npc().WinningOverrides().ToDictionary(n => n.FormKey);
            var lists = lo.PriorityOrder.LeveledNpc().WinningOverrides().ToDictionary(l => l.FormKey);

            foreach (var (part, flag, slot) in new (string, Npc.TemplateActorType, Func<ITemplateActorsGetter, IFormLinkGetter<INpcTemplateTargetGetter>>)[]
                     {
                         ("Factions", Npc.TemplateActorType.Factions, t => t.FactionsTemplate),
                         ("Inventory", Npc.TemplateActorType.Inventory, t => t.InventoryTemplate),
                     })
            {
                bool Uses(INpcGetter n) => n.UseTemplateActors.HasFlag(flag);
                FormKey? Next(INpcGetter n)
                {
                    var own = n.TemplateActors == null ? null : slot(n.TemplateActors);
                    if (own != null && !own.IsNull) return own.FormKey;
                    return n.DefaultTemplate.IsNull ? null : n.DefaultTemplate.FormKey;
                }
                var want = new HashSet<string>();
                foreach (var start in npcs.Values)
                {
                    if (!Uses(start)) { want.Add($"{Key(start.FormKey)} | {Key(start.FormKey)}"); continue; }
                    var seen = new HashSet<FormKey>();
                    var todo = new Stack<FormKey?>();
                    todo.Push(Next(start));
                    while (todo.Count > 0)
                    {
                        var cur = todo.Pop();
                        if (cur is not { } k) { want.Add($"{Key(start.FormKey)} | "); continue; }
                        if (npcs.TryGetValue(k, out var n) && Uses(n)) { var nx = Next(n); if (nx is not { } nk || seen.Add(nk)) todo.Push(nx); continue; }
                        if (lists.TryGetValue(k, out var l) && l.Entries is { Count: > 0 } entries && entries.Any(e => !e.Reference.IsNull))
                        {
                            foreach (var e in entries) if (!e.Reference.IsNull && seen.Add(e.Reference.FormKey)) todo.Push(e.Reference.FormKey);
                            continue;
                        }
                        want.Add($"{Key(start.FormKey)} | {Key(k)}");
                    }
                }
                var got = Stored.Ok(lib, "npc-template", $"part={part}").Tables[0].Answer;
                Same($"npc-template part={part}, the load order", Cols(got, "FormKey", "Source").Distinct().ToList(), want.ToList(), ordered: false);
                int templated = npcs.Values.Count(Uses);
                said.Add($"npc-template {part}: {npcs.Count:N0} NPCs of the load order, {templated:N0} take it from a template, {want.Count:N0} NPC and source pairs, the same as a walk over Mutagen's winning records");
            }

            // One NPC by hand: its factions are its template's, two steps and a leveled list away
            var one = Stored.Ok(lib, "npc-template", "record=LvlCrimsonFleet_Boss_Male_Aggro");
            Same("LvlCrimsonFleet_Boss_Male_Aggro's source", Cols(one.Tables[0].Answer, "SourceEditorID", "ViaList"), new[] { "enccrimsonfleet01template | lcharcrimsonfleet" }, ordered: false);
            var src = npcs.Values.First(n => n.EditorID == "EncCrimsonFleet01Template");
            Same("its factions", Cols(one.Tables[1].Answer, "Faction", "Rank"), src.Factions.Select(f => $"{Key(f.Faction.FormKey)} | {f.Rank}").ToList(), ordered: false);
            Check(Stored.Ok(lib, "npc-template", "record=LvlCrimsonFleet_Boss_Male_Aggro part=Inventory").Tables[1].Answer.Rows.Count == 0, "the factions table has rows for another part");
            said.Add($"LvlCrimsonFleet_Boss_Male_Aggro has EncCrimsonFleet01Template's {src.Factions.Count} factions, through LCharCrimsonFleet");
        }
        return string.Join("; ", said);
    }
}
