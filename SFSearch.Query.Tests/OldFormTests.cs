// old-forms: the byte readers' decodings for old form versions, which no plugin in Data has (every record there is of a
// current form). Mutagen writes records of Starfield.esm again at old form versions into a plugin made here, its writers
// laying each value out as that version stores it (a leveled list's chance as one byte below 510, an attack's angles and
// action points below 372 and 281, an effect's area as a whole number up to 221, a model's MOLM as permutations below
// 259, a biome's terrain settings below 458 and 385, the fields only older forms have: an ingestible's, an aim optical
// sight's, a blueprint's). The typed columns and the list views read from the bytes of that plugin are held against
// Mutagen's reading of the same bytes, value for value, as typed-all and lists-all hold Data's plugins.
// The other forms of a subrecord whose size alone tells its form (the XML's layoutSize: a magic effect's DATA of 142
// bytes, a SPIT or ENIT of 36, where each one-byte value is the low byte of four) aren't written by Mutagen at all: the
// test makes them from records Mutagen writes, by widening those bytes, and checks that Mutagen reads the same values
// from them and that the readers leave the fields placed for the usual size to Mutagen.
using System.Buffers.Binary;
using System.Globalization;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Plugins.Order;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;
using static SFSearch.Query.Tests.Ctx;

namespace SFSearch.Query.Tests;

static class OldFormTests
{
    /// <summary>The record types copied, with the form versions each is written at: just below each break its readers
    /// have, and the current form for comparison.</summary>
    static readonly (string Type, ushort[] Versions, string? Must)[] Types =
    {
        // (a contact shadow component's FLCS: four bytes before MaxDistance up to 415, the records that have one)
        ("Static", new ushort[] { 415 }, "ContactShadow"),
        ("MoveableStatic", new ushort[] { 415 }, "ContactShadow"),
        ("Activator", new ushort[] { 415 }, "ContactShadow"),
        ("Furniture", new ushort[] { 415 }, "ContactShadow"),
        ("GenericBaseForm", new ushort[] { 415 }, "ContactShadow"),
        ("LeveledItem", new ushort[] { 509, 300 }, null),
        ("LeveledNpc", new ushort[] { 509 }, null),
        ("LeveledPackIn", new ushort[] { 509 }, null),
        ("LeveledBaseForm", new ushort[] { 509 }, null),
        ("LeveledSpaceCell", new ushort[] { 509 }, null),
        ("Race", new ushort[] { 371, 280 }, null),
        ("Npc", new ushort[] { 371, 280 }, null),
        ("Spell", new ushort[] { 221, 222 }, null),
        ("ObjectEffect", new ushort[] { 221, 222 }, null),
        ("Ingestible", new ushort[] { 221, 295 }, null),
        ("Static", new ushort[] { 258, 279, 348 }, null),
        ("MoveableStatic", new ushort[] { 258 }, null),
        ("Activator", new ushort[] { 258 }, null),
        ("ArmorAddon", new ushort[] { 258 }, null),
        ("Armor", new ushort[] { 258 }, null),
        ("Biome", new ushort[] { 457, 384 }, null),
        ("AimOpticalSightMarker", new ushort[] { 526 }, null),
        ("GenericBaseForm", new ushort[] { 342, 379 }, null),
    };

    const int PerType = 24;

    public static string Run(Ctx c)
    {
        var source = c.Mod("Starfield.esm");
        var modKey = ModKey.FromFileName("OldForms.esm");
        var made = new StarfieldMod(modKey, StarfieldRelease.Starfield);
        uint next = 0x800;
        var counts = new List<string>();
        // Up to 4,000 records of each type, in one pass over Starfield.esm
        var wanted = Types.Select(t => t.Type).ToHashSet(StringComparer.Ordinal);
        var byType = new Dictionary<string, List<IMajorRecordGetter>>(StringComparer.Ordinal);
        foreach (var r in source.EnumerateMajorRecords())
        {
            string t = Ctx.Type(r);
            if (!wanted.Contains(t)) continue;
            var l = byType.TryGetValue(t, out var have) ? have : byType[t] = new();
            if (l.Count < 4000) l.Add(r);
        }
        int shadows = 0;
        foreach (var (type, versions, must) in Types)
        {
            // Records with something the old forms store differently first: the ones whose JSON is longest hold most
            // (with must: those whose JSON holds it)
            var picked = byType.GetValueOrDefault(type, new()).Select(r => (R: r, Json: System.Text.Encoding.UTF8.GetString(SFSearch.Records.RecordSerializer.ToUtf8(r))))
                .Where(x => must == null || x.Json.Contains(must, StringComparison.Ordinal)).OrderByDescending(x => x.Json.Length).Take(PerType).Select(x => x.R).ToList();
            if (must != null) { shadows += picked.Count; if (picked.Count == 0) continue; }
            Check(picked.Count > 0, $"{type}: no record in Starfield.esm");
            int n = 0;
            foreach (ushort version in versions)
                foreach (var r in picked)
                {
                    var copy = (StarfieldMajorRecord)r.Duplicate(new FormKey(modKey, next++));
                    copy.FormVersion = version;
                    // Every link into the plugin itself (no master, so nothing else need be loaded): a link is a number here
                    var mapping = copy.EnumerateFormLinks().Select(l => l.FormKey).Where(k => !k.IsNull && k.ModKey != modKey).Distinct()
                        .ToDictionary(k => k, k => new FormKey(modKey, k.ID));
                    copy.RemapLinks(mapping);
                    (made.TryGetTopLevelGroup(copy.GetType()) ?? throw new TestFailed($"{type}: no group in the made plugin")).AddUntyped(copy);
                    n++;
                }
            counts.Add($"{type}{(must != null ? " with " + must : "")} {n} ({string.Join("/", versions)})");
        }
        Check(shadows > 0, "no record with a contact shadow among the types looked at");
        string folder = Path.Combine(c.Work, "old-forms", "data");
        Directory.CreateDirectory(folder);
        foreach (var f in Directory.GetFiles(folder)) File.Delete(f);
        string path = Path.Combine(folder, modKey.FileName);
        Write(made, path);
        string others = OtherForms(source, folder);

        using var old = new Ctx(folder, Path.Combine(c.Work, "old-forms", "work"), c.Report, heavy: true);
        var said = new List<string>();
        long typedLeft = 0, listsLeft = 0;
        foreach (var (type, _) in Widened.Values)
        {
            // The other form: every field placed for the usual size goes to Mutagen, which reads it from where that form has it
            string typed = GSqlTests.RawAgainstMutagen(old, OtherKey.FileName, type);
            string lists = WorldReadTests.ListsAgainstMutagen(old, OtherKey.FileName, type);
            Check(typed.Contains("TargetType ", StringComparison.Ordinal) && !typed.Contains("none left to Mutagen", StringComparison.Ordinal),
                $"{type} of {OtherKey.FileName}: TargetType wasn't left to Mutagen in the other form: {typed}");
            said.Add(typed);
            said.Add(lists);
        }
        foreach (var type in Types.Select(t => t.Type).Distinct())
        {
            // Each holds every value it reads from the bytes against Mutagen's and fails on a difference
            string typed = GSqlTests.RawAgainstMutagen(old, modKey.FileName, type);
            string lists = WorldReadTests.ListsAgainstMutagen(old, modKey.FileName, type);
            if (!typed.Contains("none left to Mutagen", StringComparison.Ordinal)) typedLeft++;
            if (!lists.Contains("none left to Mutagen", StringComparison.Ordinal) && !lists.Contains("no list view", StringComparison.Ordinal)) listsLeft++;
            said.Add(typed);
            said.Add(lists);
        }
        c.Save("old-forms.txt", said);
        return $"{string.Join(", ", counts)} records of Starfield.esm written again by Mutagen at old form versions ({new FileInfo(path).Length:N0} bytes): "
            + $"every typed column and list view read from the bytes equal to Mutagen's reading of them; {typedLeft} types left a typed column to Mutagen for some record, {listsLeft} a list view; "
            + $"{others}, their placed fields left to Mutagen (old-forms.txt)";
    }

    static void Write(StarfieldMod mod, string path) => mod.WriteToBinary(path, new BinaryWriteParameters
    {
        ModKey = ModKeyOption.CorrectToPath,
        MasterFlagsLookup = new LoadOrder<IModMasterStyledGetter>(new[] { new KeyedMasterStyle(mod.ModKey, MasterStyle.Full) }),
    });

    static readonly ModKey OtherKey = ModKey.FromFileName("OtherForms.esm");

    /// <summary>The subrecords whose size tells their form: the record type, and the places of the one-byte values
    /// that are four bytes in the other form (a magic effect's CastType and TargetType at 100 and 101 of 136; a spell's
    /// Type, CastType and TargetType at 8, 13 and 14 of 27; an enchantment's CastType, TargetType and EnchantType).</summary>
    static readonly Dictionary<string, (string Type, (string Sub, int Size, int[] Widen))> Widened = new(StringComparer.Ordinal)
    {
        ["MGEF"] = ("MagicEffect", ("DATA", 136, new[] { 100, 101 })),
        ["SPEL"] = ("Spell", ("SPIT", 27, new[] { 8, 13, 14 })),
        ["ENCH"] = ("ObjectEffect", ("ENIT", 27, new[] { 8, 13, 14 })),
    };

    /// <summary>Writes up to 200 magic effects, spells and enchantments of Starfield.esm with Mutagen, widens their
    /// sized subrecord into the other form, and checks that Mutagen reads the same values from it.</summary>
    static string OtherForms(IStarfieldModGetter source, string folder)
    {
        var made = new StarfieldMod(OtherKey, StarfieldRelease.Starfield);
        uint next = 0x800;
        var copied = new Dictionary<FormKey, IMajorRecordGetter>();
        foreach (var group in new IEnumerable<IMajorRecordGetter>[] { source.MagicEffects, source.Spells, source.ObjectEffects })
            foreach (var r in group.Take(200))
            {
                var copy = (StarfieldMajorRecord)r.Duplicate(new FormKey(OtherKey, next++));
                copy.IsCompressed = false;
                var mapping = copy.EnumerateFormLinks().Select(l => l.FormKey).Where(k => !k.IsNull && k.ModKey != OtherKey).Distinct()
                    .ToDictionary(k => k, k => new FormKey(OtherKey, k.ID));
                copy.RemapLinks(mapping);
                made.TryGetTopLevelGroup(copy.GetType())!.AddUntyped(copy);
                copied[copy.FormKey] = r;
            }
        string path = Path.Combine(folder, OtherKey.FileName);
        Write(made, path);
        var bytes = File.ReadAllBytes(path);
        int widened = 0;
        var output = new MemoryStream();
        int pos = 0;
        // The plugin header as written, then each top group with its records widened
        int headerEnd = 24 + BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(4));
        output.Write(bytes, 0, headerEnd);
        pos = headerEnd;
        while (pos < bytes.Length)
        {
            Check(System.Text.Encoding.ASCII.GetString(bytes, pos, 4) == "GRUP", $"{OtherKey.FileName}: no group at {pos}");
            int groupEnd = pos + BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(pos + 4));
            var group = new MemoryStream();
            group.Write(bytes, pos, 24);
            int r = pos + 24;
            while (r < groupEnd)
            {
                string sig = System.Text.Encoding.ASCII.GetString(bytes, r, 4);
                int size = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(r + 4));
                uint flags = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(r + 8));
                var content = bytes.AsSpan(r + 24, size);
                Check((flags & 0x40000) == 0, $"{OtherKey.FileName}: a compressed {sig}");
                var (_, (sub, usual, widen)) = Widened[sig];
                var rebuilt = new MemoryStream();
                for (int s = 0; s < content.Length;)
                {
                    string ss = System.Text.Encoding.ASCII.GetString(content.Slice(s, 4));
                    int len = BinaryPrimitives.ReadUInt16LittleEndian(content[(s + 4)..]);
                    var data = content.Slice(s + 6, len).ToArray();
                    if (ss == sub)
                    {
                        Check(len == usual, $"{OtherKey.FileName}: a {sig} whose {sub} holds {len} bytes, not {usual}");
                        var wide = new List<byte>(data.Length + 3 * widen.Length);
                        for (int k = 0; k < data.Length; k++) { wide.Add(data[k]); if (widen.Contains(k)) wide.AddRange(new byte[3]); }
                        data = wide.ToArray();
                        widened++;
                    }
                    rebuilt.Write(content.Slice(s, 4));
                    rebuilt.Write(BitConverter.GetBytes((ushort)data.Length));
                    rebuilt.Write(data);
                    s += 6 + len;
                }
                var head = bytes.AsSpan(r, 24).ToArray();
                BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(4), (int)rebuilt.Length);
                group.Write(head);
                rebuilt.Position = 0;
                rebuilt.CopyTo(group);
                r += 24 + size;
            }
            var g = group.ToArray();
            BinaryPrimitives.WriteInt32LittleEndian(g.AsSpan(4), g.Length);
            output.Write(g);
            pos = groupEnd;
        }
        File.WriteAllBytes(path, output.ToArray());
        // Mutagen reads the other form: the same values as the record it was written from
        using (var back = StarfieldMod.CreateFromBinaryOverlay(path, StarfieldRelease.Starfield))
        {
            int same = 0;
            foreach (var r in back.EnumerateMajorRecords())
            {
                var from = copied[r.FormKey];
                (object A, object B)[] pairs = (r, from) switch
                {
                    (IMagicEffectGetter a, IMagicEffectGetter b) => new (object, object)[] { (a.CastType, b.CastType), (a.TargetType, b.TargetType), (a.DualCastingScale, b.DualCastingScale), (a.Flags, b.Flags), (a.TaperWeight, b.TaperWeight) },
                    (ISpellGetter a, ISpellGetter b) => new (object, object)[] { (a.Type, b.Type), (a.CastType, b.CastType), (a.TargetType, b.TargetType), (a.CastDuration, b.CastDuration), (a.Range, b.Range), (a.CastingPerk.FormKey.ID, b.CastingPerk.FormKey.ID) },
                    (IObjectEffectGetter a, IObjectEffectGetter b) => new (object, object)[] { (a.CastType, b.CastType), (a.TargetType, b.TargetType), (a.EnchantType, b.EnchantType), (a.ChargeTime, b.ChargeTime), (a.WornRestrictions.FormKey.ID, b.WornRestrictions.FormKey.ID) },
                    _ => throw new TestFailed($"{OtherKey.FileName}: a {r.GetType().Name}"),
                };
                foreach (var (a, b) in pairs) Check(Equals(a, b), $"{OtherKey.FileName} {r.FormKey}: Mutagen reads {a} from the other form, {b} from the usual one");
                same++;
            }
            Check(same == copied.Count && widened == copied.Count, $"{OtherKey.FileName}: {same} records read back, {widened} widened, of {copied.Count}");
        }
        return $"{widened} magic effects, spells and enchantments in their other form (DATA 142, SPIT and ENIT 36 bytes), read by Mutagen as in the usual one";
    }
}
