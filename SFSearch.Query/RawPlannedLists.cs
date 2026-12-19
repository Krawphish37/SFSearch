// A list view's named columns read from a bulky subrecord's bytes by Mutagen's own layout of it, compiled (LayoutPlan,
// J125, GAPS S153): a navmesh's NVNM geometry lists (vertices, triangles, edge links, door triangles, cover, cover
// triangle maps, waypoints, grid arrays), a surface tree's FNAM pattern grids, the navmesh info map's NVMI map infos and
// their lists. The layout (the package's Layouts/HandReadLayouts.xml: AnyRecord NVNM and Record SFTR from fixes.24, C84;
// Record NAVI from fixes.18, C47) says where each entry and value sits; the plan finds the lists' starts and counts in
// each record and reads each entry's values at their places, with no Mutagen object made. Each value is read by
// RawColumn's readers, as a fixed-layout list's (RawLists.cs). A value the layout gives no bytes in this record (below a
// Versioning's form version: a vertex's IsOnEdge before 485; in a Case the entry's bytes didn't pick: a water current's
// Vector4 in an entry of three rows) is Mutagen's default, read as zero bytes. A record whose bytes don't follow the
// layout (a count past the end, bytes left over, the subrecord more often than the layout takes it) goes to Mutagen.
// A layout with a list whose entries differ in size (a navmesh's GridSize x GridSize grid arrays, each with its own
// count; a navmesh info's second door list; a cell's water currents) is read by the plan that takes such lists
// (LayoutPlan's varying: true): each entry's values where that entry has them, a list inside an entry by where it
// starts there. An entry's Versioning (the version break its data ended at, which Mutagen's generated reader sets as it
// stops) is told by the field after each break: there or not (a water current's Break0: no Vector4).
// The tests world-reads and list-reads hold these against the records' JSON and, with --heavy, against Mutagen's object
// record by record; lists-all against Mutagen's object for every record of every type.
using System.Buffers.Binary;
using SFSearch.Records;
using SFSearch.SchemaGen;

namespace SFSearch.Query;

sealed partial class RawList
{
    /// <summary>Planned: the layout's Subs at the record's level, the one whose content holds the list, its plan.</summary>
    IReadOnlyList<(System.Xml.Linq.XElement Sub, string Sig, string? Field, bool Repeats, bool Optional)>? _pSubs;
    int _pSub;
    LayoutPlan? _plan;
    /// <summary>The list in the plan (-1: the entries are the Sub's subrecords, a SubRepeat's); the list inside its entries
    /// (-1: none); whether each subrecord is an entry of the outer list (a SubRepeat).</summary>
    int _pList = -1, _pInner = -1;
    bool _pPerSub;
    /// <summary>Per column: the plan's slots that may hold it (one per Case that names it; the one placed is read).</summary>
    int[][] _pSlots = Array.Empty<int[]>();
    /// <summary>Per column: the zero bytes read for a value the layout gives no bytes in this record (Mutagen's default).</summary>
    byte[][] _pZero = Array.Empty<byte[]>();
    /// <summary>Per column that is the entry's Versioning (null for any other): for each version break of the entry's
    /// object, in order, the plan's slots of the field that stands first after it, and the bytes of the value Mutagen
    /// sets when the data ended at that break. The first break whose field isn't placed gives the value; none: zero.</summary>
    (int[][] After, byte[][] Value)?[] _pBreaks = Array.Empty<(int[][], byte[][])?>();
    /// <summary>The view's list is one inside the entries of a list whose entries differ in size: its entries by where
    /// it starts and how many it has in each entry of the outer list (LayoutPlan.Placed.InStart and InCount).</summary>
    bool _pInVarying;
    uint[] _pSigs = Array.Empty<uint>();
    [ThreadStatic] static Dictionary<LayoutPlan, LayoutPlan.Placed>? t_placed;

    /// <summary>A list view whose list Mutagen's layout of a bulky subrecord lays out, with every named column one of its
    /// entry's values of a kind RawColumn reads; null otherwise.</summary>
    static RawList? MakePlanned(ViewSpec v, IReadOnlyList<string> columns, RecordSchema schema)
    {
        if (v.Lists.Count is not (1 or 2) || v.Lists.Any(l => l.Kind is not ("List" or "Array"))) return null;
        string type = v.Types[0];
        var m = schema.Model;
        string? recordSig = schema.SignatureOf(type);
        string l1 = v.Lists[0].Path;
        string? l2 = v.Lists.Count == 2 ? v.Lists[1].Path : null;
        foreach (var h in m.HandLayouts.Where(x => x.Kind == "Record" && x.Sig == recordSig || x.Kind == "AnyRecord"))
        {
            if (LayoutPlan.SubsOf(h) is not { } subs) continue;
            for (int si = 0; si < subs.Count; si++)
            {
                var (sub, _, field, repeats, _) = subs[si];
                // The plan of fixed steps where it reads the whole subrecord; where it ends early (at a list whose
                // entries differ in size), the plan that takes such lists
                var plan = LayoutPlan.Of(m, sub, out _);
                if (plan is { Partial: true }) plan = LayoutPlan.Of(m, sub, out _, varying: true);
                if (plan is not { Partial: false }) continue;
                int list = -1, inner = -1;
                string entry;
                if (repeats)
                {
                    if (field != l1) continue;
                    if (l2 == null) entry = "";
                    else
                    {
                        list = Find(plan, l2, -1);
                        if (list < 0) continue;
                        entry = l2 + "[*]";
                    }
                }
                else
                {
                    string? rel = field == null ? l1 : l1.StartsWith(field + ".", StringComparison.Ordinal) ? l1[(field.Length + 1)..] : null;
                    if (rel == null || (list = Find(plan, rel, -1)) < 0) continue;
                    if (l2 == null) entry = rel + "[*]";
                    else
                    {
                        inner = Find(plan, rel + "[*]." + l2, list);
                        if (inner < 0) continue;
                        entry = rel + "[*]." + l2 + "[*]";
                    }
                }
                // (a list inside a list is read where the outer one has entries of varying size, or at most one entry)
                if (inner >= 0 && plan.Lists[inner].Varying) continue;
                var made = Columns(v, columns, schema, type, plan, entry, repeats && l2 == null ? -1 : inner >= 0 ? inner : list);
                if (made == null) return null;
                var (slots, zero, breaks, readers) = made.Value;
                return new RawList(Shape.Planned)
                {
                    _pSubs = subs, _pSub = si, _plan = plan, _pList = list, _pInner = inner, _pPerSub = repeats,
                    _pSlots = slots, _pZero = zero, _pBreaks = breaks, _cols = readers,
                    _pInVarying = inner >= 0 && plan.Lists[list].Varying,
                    _pSigs = subs.Select(x => Sig(x.Sig)).Distinct().ToArray(),
                };
            }
        }
        return null;
    }

    /// <summary>The plan's list at <paramref name="path"/> inside list <paramref name="parent"/> (-1: none), or -1.</summary>
    static int Find(LayoutPlan plan, string path, int parent)
    {
        for (int i = 0; i < plan.Lists.Count; i++) if (plan.Lists[i].Path == path && plan.Lists[i].Parent == parent) return i;
        return -1;
    }

    /// <summary>Each named column's slots in the plan (an entry's values at <paramref name="entry"/>, of list
    /// <paramref name="list"/>, -1 for a subrecord's own values) and its reader; null when one isn't laid out so.</summary>
    static (int[][], byte[][], (int[][], byte[][])?[], RawColumn[])? Columns(ViewSpec v, IReadOnlyList<string> columns, RecordSchema schema, string type, LayoutPlan plan, string entry, int list)
    {
        var slots = new int[columns.Count][];
        var zero = new byte[columns.Count][];
        var breaks = new (int[][], byte[][])?[columns.Count];
        var readers = new RawColumn[columns.Count];
        var levels = v.Lists.SelectMany(l => l.Path.Split('.')).ToList();
        for (int i = 0; i < columns.Count; i++)
        {
            if (!v.ByName.TryGetValue(columns[i], out var c) || c.RelPath is not { } rel || c.Kind is "ObjectType" or "Array2DRow" or "Json" or "String" or "AssetLink" || c.ShapeVaries) return null;
            if (c.VariantGuards.Count > 0 || c.NullGuard != null || !c.FromBase) return null;
            string path = rel.Length == 0 ? entry : entry.Length == 0 ? rel : entry + "." + rel;
            if ((c.Row ?? c.FirstRow)?.Def is not { } def) return null;
            Type? et = FlagsRaw.IsEnumKind(c.Kind) ? ClrTypeAt(type, levels.Concat(rel.Length == 0 ? Array.Empty<string>() : rel.Split('.'))) : null;
            int[] At(string p) => Enumerable.Range(0, plan.Slots.Count).Where(k => plan.Slots[k].Path == p && plan.Slots[k].List == list && plan.Slots[k].Kind is not ("Kind" or "Null" or "Const")).ToArray();
            var found = At(path).Where(k => plan.Slots[k].Kind != "Object").ToArray();
            if (found.Length == 0)
            {
                // The entry's Versioning, a value with no bytes: the break its data ended at, by the field after each
                // break (there, the data went on past the break)
                if (def.Name != "Versioning" || def.Source == null || et == null || !FlagsRaw.IsEnumKind(c.Kind) || LinkByteWalker.AfterBreaks(schema.Model, def.Object) is not { } after) return null;
                string obj = path[..^"Versioning".Length];
                int width = System.Runtime.InteropServices.Marshal.SizeOf(Enum.GetUnderlyingType(et));
                var afterSlots = new int[after.Count][];
                var values = new byte[after.Count][];
                for (int q = 0; q < after.Count; q++)
                {
                    afterSlots[q] = At(obj + after[q]);
                    // (that break's member and every later one, as Mutagen's overlay holds it: LinkByteWalker.BreaksFrom)
                    if (afterSlots[q].Length == 0 || !Enum.TryParse(et, LinkByteWalker.BreaksFrom(q, after.Count), out object? member) || member == null) return null;
                    long n = Convert.ToInt64(member, System.Globalization.CultureInfo.InvariantCulture);
                    values[q] = new byte[width];
                    for (int b = 0; b < width; b++) values[q][b] = (byte)(n >> (8 * b));
                }
                if (RawColumn.Entry(c, def, 0, width, et) is not { } state) return null;
                slots[i] = Array.Empty<int>(); zero[i] = new byte[width]; breaks[i] = (afterSlots, values); readers[i] = state;
                continue;
            }
            var first = plan.Slots[found[0]];
            if (found.Any(k => plan.Slots[k].Kind != first.Kind || plan.Slots[k].Size != first.Size || plan.Slots[k].Encoding != first.Encoding) || first.Size <= 0) return null;
            // A field Mutagen holds null in some entries (the layout's Null: a navmesh info's second door list's Door in
            // an entry of type 0): a link's zero bytes read as that; of any other kind, Mutagen says it
            if (c.Kind != "FormLink" && plan.Slots.Any(s => s.Path == path && s.List == list && s.Kind == "Null")) return null;
            // A yes/no stored as a whole number (the layout's encoding="bool": a navmesh vertex's IsOnEdge, an int32):
            // true when it isn't zero
            bool asBool = first.Encoding == "bool" && c.Kind == "Bool" && first.Kind is "U8" or "I8" or "U16" or "I16" or "U32" or "I32";
            if (first.Encoding != null && !asBool) return null;
            RawColumn? rc = first.Kind == "FormID" ? (c.Kind == "FormLink" ? RawColumn.Entry(c, def, 0, 4, null) : null)
                : first.Kind == "Bytes" ? (c.Kind == "ByteArray" ? RawColumn.Entry(c, def, 0, first.Size, null) : null)
                : asBool || KindFits(first.Kind, c.Kind) ? RawColumn.Entry(c, def, 0, first.Size, et) : null;
            if (rc == null) return null;
            slots[i] = found; zero[i] = new byte[first.Size]; readers[i] = rc;
        }
        return (slots, zero, breaks, readers);
    }

    /// <summary>The rows of one record by the plan; false when the record goes to Mutagen.</summary>
    bool ReadPlanned(ReadOnlySpan<byte> head, ReadOnlySpan<byte> data, RawPlugin plugin, List<object?[]> rows)
    {
        // The record's subrecords at its own level (components left out), as the layout walk finds the layout's Subs
        var sigs = new List<string>();
        var where = new List<(int Start, int Length)>();
        int p = 0, depth = 0; uint big = 0; bool hasBig = false, any = false;
        while (p + 6 <= data.Length)
        {
            uint sig = BinaryPrimitives.ReadUInt32LittleEndian(data[p..]);
            int n = BinaryPrimitives.ReadUInt16LittleEndian(data[(p + 4)..]);
            p += 6;
            if (sig == XXXX && n == 4 && p + 4 <= data.Length) { big = BinaryPrimitives.ReadUInt32LittleEndian(data[p..]); hasBig = true; p += 4; continue; }
            long len = hasBig ? big : n; hasBig = false;
            if (p + len > data.Length) return false;
            if (sig == BFCB) depth++;
            else if (sig == BFCE) { if (depth > 0) depth--; }
            else if (depth == 0)
            {
                bool mine = Array.IndexOf(_pSigs, sig) >= 0;
                any |= mine;
                sigs.Add(mine ? SigText(sig) : "");
                where.Add((p, (int)len));
            }
            p += (int)len;
        }
        if (p != data.Length) return false;
        if (!any) return true;
        var at = new List<int>[_pSubs!.Count];
        for (int i = 0; i < at.Length; i++) at[i] = new List<int>();
        if (!LayoutPlan.Find(_pSubs, sigs, at)) return false;
        // A subrecord of the layout's signatures that the layout doesn't take: Mutagen decides what it is
        int taken = at.Sum(x => x.Count), held = sigs.Count(x => x.Length > 0);
        if (taken != held) return false;
        int formVersion = BinaryPrimitives.ReadUInt16LittleEndian(head[20..]);
        var placedOf = t_placed ??= new Dictionary<LayoutPlan, LayoutPlan.Placed>(ReferenceEqualityComparer.Instance);
        if (!placedOf.TryGetValue(_plan!, out var r)) placedOf[_plan!] = r = _plan!.NewPlaced();
        long outer = 0;
        foreach (int s in at[_pSub])
        {
            var c = data.Slice(where[s].Start, where[s].Length);
            if (!_plan!.Run(c, formVersion, r)) return false;
            if (_pPerSub && _pList < 0)
            {
                // Each subrecord is an entry: its values at their places
                if (!Row(c, r, -1, 0, -1, new[] { outer }, plugin, rows)) return false;
            }
            else if (_pInVarying)
            {
                // A list in the entries of a list whose entries differ in size (a navmesh's grid arrays, each with its
                // own count of cells): in each entry of the outer list, the entries it has there
                var counts = r.InCount[_pInner];
                for (int k = 0; k < r.Count[_pList]; k++)
                    for (int j = 0, n = counts == null ? 0 : counts[k]; j < n; j++)
                        if (!Row(c, r, _pInner, j, k, new[] { (long)k, j }, plugin, rows)) return false;
            }
            else if (_pInner >= 0)
            {
                // A list in the entries of a list that has at most one entry (a layout whose list reads to the end of
                // the subrecord, its entry a list that reads to the end too)
                for (int k = 0; k < r.Count[_pList]; k++)
                    for (int j = 0; j < r.Count[_pInner]; j++)
                        if (!Row(c, r, _pInner, j, -1, new[] { (long)k, j }, plugin, rows)) return false;
            }
            else
            {
                int list = _pList;
                for (int k = 0; k < r.Count[list]; k++)
                    if (!Row(c, r, list, k, -1, _pPerSub ? new[] { outer, k } : new long[] { k }, plugin, rows)) return false;
            }
            outer++;
        }
        return true;
    }

    static string SigText(uint sig) => System.Text.Encoding.ASCII.GetString(BitConverter.GetBytes(sig));

    /// <summary>One entry's row: its place, then each column read at its slot's place in entry <paramref name="k"/> of
    /// list <paramref name="list"/> (-1: the subrecord's own values); <paramref name="outer"/>: for a list inside the
    /// entries of a list whose entries differ in size, the outer list's entry (-1: any other list).</summary>
    bool Row(ReadOnlySpan<byte> c, LayoutPlan.Placed r, int list, int k, int outer, long[] place, RawPlugin plugin, List<object?[]> rows)
    {
        var row = new object?[place.Length + _cols.Length];
        for (int i = 0; i < place.Length; i++) row[i] = place[i];
        for (int i = 0; i < _cols.Length; i++)
        {
            int at = -1, size = _pZero[i].Length;
            if (_pBreaks[i] is { } breaks)
            {
                // The entry's Versioning: the first break whose next field the entry doesn't hold; none, zero
                ReadOnlySpan<byte> state = _pZero[i];
                for (int q = 0; q < breaks.After.Length; q++)
                {
                    bool there = false;
                    foreach (int s in breaks.After[q]) there |= (list < 0 ? r.At[s] : outer >= 0 ? r.AtInner(s, list, outer, k) : r.AtEntry(s, list, k)) >= 0;
                    if (!there) { state = breaks.Value[q]; break; }
                }
                if (_cols[i].Read(state, true, plugin, out row[place.Length + i]) != RawColumn.Outcome.Value) return false;
                continue;
            }
            foreach (int s in _pSlots[i])
            {
                at = list < 0 ? r.At[s] : outer >= 0 ? r.AtInner(s, list, outer, k) : r.AtEntry(s, list, k);
                if (at >= 0) break;
            }
            // No bytes in this record (a Versioning below its form version): Mutagen's default, its zero bytes
            var b = at < 0 ? _pZero[i] : c.Slice(at, size);
            if (at >= 0 && at + size > c.Length) return false;
            if (_cols[i].Read(b, true, plugin, out row[place.Length + i]) != RawColumn.Outcome.Value) return false;
        }
        rows.Add(row);
        return true;
    }
}
