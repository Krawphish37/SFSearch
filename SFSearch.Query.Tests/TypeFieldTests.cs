// GAPS S224: a record's own Type field. "Type" is the row's record type only in a view over several types
// (ObjectModification); in a view of one type it is the record's field of that name where it has one (a keyword's, a
// package's, a spell's). Named with another field column, the read of named columns from the bytes left it out, the
// view's Type was null in every row, and the statement got no rows. Held here against the whole-record read (a
// statement that also reads Json): the same groups and counts, and a filter on Type finds its group's count.
using static SFSearch.Query.Tests.Ctx;

namespace SFSearch.Query.Tests;

static class TypeFieldTests
{
    const string SF = "Starfield.esm";

    static QueryEngine Fresh(Ctx c, string folder)
    {
        string path = Path.Combine(c.Work, folder);
        if (Directory.Exists(path)) Directory.Delete(path, true);
        return c.NewEngine(folder);
    }

    public static string Run(Ctx c)
    {
        int types = 0, groups = 0, records = 0;
        foreach (string type in new[] { "Keyword", "Package", "Spell", "Light", "HeadPart" })
        {
            QueryAnswer Ask(string folder, string sql)
            {
                using var e = Fresh(c, folder);
                return Must(e.Run(new QueryRequest { Sql = sql, Plugins = new[] { SF }, PageRows = 1_000_000, AllowHeavy = true }), $"{type}: {sql}");
            }
            var bytes = Ask($"typefield-{type}-b", $"SELECT Type, count(*), max(FormVersion) FROM {type} GROUP BY 1 ORDER BY 1");
            Check(bytes.Cost.Read.Any(r => r.Contains("own bytes", StringComparison.Ordinal)), $"{type}: Type and FormVersion come from the records' own bytes ({string.Join("; ", bytes.Cost.Read)})");
            Check(bytes.Rows.Count > 0, $"{type}: Type with another column gives rows");
            var whole = Ask($"typefield-{type}-w", $"SELECT Type, count(*), max(FormVersion) FROM {type} WHERE length(Json) > 0 GROUP BY 1 ORDER BY 1");
            Check(!whole.Cost.Read.Any(r => r.Contains("own bytes", StringComparison.Ordinal)), $"{type}: the statement that reads Json reads whole records ({string.Join("; ", whole.Cost.Read)})");
            Same($"{type} by Type", Rows(bytes), Rows(whole), ordered: true);
            // A filter on Type with another column: the group's count
            var first = bytes.Rows.First(r => r[0] is string);
            var filtered = Ask($"typefield-{type}-f", $"SELECT count(*) FROM {type} WHERE Type = '{first[0]}' AND FormVersion >= 0");
            Check(Convert.ToInt64(filtered.Rows[0][0]) == Convert.ToInt64(first[1]), $"{type}: WHERE Type = '{first[0]}' finds {filtered.Rows[0][0]}, its group has {first[1]}");
            types++; groups += bytes.Rows.Count; records += bytes.Rows.Sum(r => (int)Convert.ToInt64(r[1]));
        }
        // The view over several types keeps Type as the row's record type
        using (var e = Fresh(c, "typefield-union"))
        {
            var u = Must(e.Run(new QueryRequest { Sql = "SELECT Type, count(*) FROM ObjectModification GROUP BY 1 ORDER BY 1", Plugins = new[] { SF }, PageRows = 1000, AllowHeavy = true }), "ObjectModification by Type");
            Check(u.Rows.Count > 1 && u.Rows.All(r => r[0] is string s && s.EndsWith("Modification", StringComparison.Ordinal)), $"ObjectModification's Type is the record type ({string.Join(", ", u.Rows.Select(r => r[0]))})");
        }
        return $"{types} record types of {SF} with a field called Type: Type named with another column reads from the bytes and gives the whole-record read's groups ({groups} groups, {records:N0} records); a filter on Type finds its group; ObjectModification's Type is still the record type";
    }
}
