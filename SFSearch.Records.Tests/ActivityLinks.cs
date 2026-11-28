// activity-links (GAPS S217): a perk activity's ConfigurationLinks, the FormIDs Mutagen 0.55.0-fixes.29 reads from the
// root "Stream" array of the activity's ATAV JSON text (ActivityMixIn.FindStream), read by the byte walk from their digits
// (LinkWalk.cs, ActivityText) and held to Mutagen's object.
//  - Mutagen's rules for the array, on texts made here: a FormID as a JSON string or number; none at all when an entry
//    isn't a whole number, when the array isn't the root object's, when a string is escaped, when the text is cut off.
//  - Every perk of Starfield.esm with an activity text: the walk's links equal Mutagen's ConfigurationLinks, in order.
using System.Globalization;
using Mutagen.Bethesda.Starfield;
using SFSearch.Index;
using SFSearch.Records;

namespace SFSearch.Records.Tests;

static class ActivityLinks
{
    public static string Run(Ctx ctx)
    {
        int texts = 0;
        void Stream(string text, params uint[] want)
        {
            var got = ItemLocator.ActivityStream(System.Text.Encoding.UTF8.GetBytes(text));
            Ctx.Check(got.Select(g => g.Raw).SequenceEqual(want), $"{text}: [{string.Join(", ", got.Select(g => g.Raw))}], not [{string.Join(", ", want)}]");
            foreach (var g in got)
                Ctx.Check(text.Substring(g.At, g.Length) == g.Raw.ToString(CultureInfo.InvariantCulture), $"{text}: the entry at {g.At} isn't its digits");
            texts++;
        }
        Stream("{\"Stream\":[\"4076550\",12],\"x\":1}", 4076550, 12);
        Stream("{\"Stream\":[\"4076550\",\"x\"]}");
        Stream("{\"a\":{\"Stream\":[\"1\"]}}");
        Stream("{\"Stream\":[\"\\u0031\"]}");
        Stream("{\"Stream\":[1, 2");
        Stream("not json \"Stream\"");
        Stream("{\"Other\":[1]}");
        Stream("{\"Stream\":[]}");

        var e = ctx.Engine;
        var schema = e.Schema;
        var p = ctx.DataIndex.Plugin("Starfield.esm") ?? throw new TestFailed("Starfield.esm isn't in the Data folder's index");
        e.Sessions.Use("Starfield.esm");
        var session = e.Sessions.Get("Starfield.esm");
        var fields = LinkByteWalker.FieldsOf(schema, "Perk");
        var at = Enumerable.Range(0, fields.Paths.Count).Where(i => fields.Paths[i].EndsWith(".ConfigurationLinks[*]", StringComparison.Ordinal)).ToHashSet();
        Ctx.Check(at.Count > 0 && at.All(i => fields.Left[i] == null), $"Perk's ConfigurationLinks: {(at.Count == 0 ? "no such link field" : string.Join("; ", at.Select(i => fields.Left[i])))}");
        var walker = new LinkByteWalker(schema);
        int perks = 0; long links = 0;
        var wrong = new List<string>();
        foreach (var entry in p.Segment!.EntriesOf("PERK"))
        {
            var raw = e.Raw(new RecordRef(p.Id, entry));
            if (!raw.Subrecords.Any(s => s.Signature == "ATAV")) continue;
            perks++;
            var fromBytes = walker.Walk(fields, raw, session.Localized, _ => null).Where(f => at.Contains(f.Field)).Select(f => f.Raw).ToList();
            var perk = (IPerkGetter)session.Positions(raw).Record;
            var fromMutagen = perk.Ranks.SelectMany(r => r.Activities ?? Enumerable.Empty<IActivityGetter>()).SelectMany(a => a.ConfigurationLinks).Select(l => l.FormKey).ToList();
            links += fromMutagen.Count;
            // Starfield.esm has no masters: a FormID it stores is its own record's (the top byte 0)
            bool same = fromBytes.Count == fromMutagen.Count && fromBytes.Zip(fromMutagen).All(z => z.First >> 24 == 0 && z.First == z.Second.ID && z.Second.ModKey.FileName == "Starfield.esm");
            if (!same) wrong.Add($"{raw.FormId:X8}: from the bytes [{string.Join(", ", fromBytes.Select(r => r.ToString("X8", CultureInfo.InvariantCulture)))}], Mutagen [{string.Join(", ", fromMutagen)}]");
        }
        Ctx.Check(perks > 0 && links > 0, $"{perks} perks with an activity text, {links} links: Starfield.esm should have some");
        Ctx.Check(wrong.Count == 0, $"{wrong.Count} perks whose activity links differ: {string.Join(" | ", wrong.Take(10))}");
        return $"{texts} made texts read by Mutagen's rules; {perks:N0} perks of Starfield.esm with an activity text: {links:N0} links from the digits, each Mutagen's, in order";
    }
}
