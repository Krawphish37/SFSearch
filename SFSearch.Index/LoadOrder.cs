using System.IO.Hashing;

namespace SFSearch.Index;

/// <summary>One line of the load order: a plugin the game's lists name, or a plugin in Data that no list names.</summary>
public sealed class LoadOrderEntry
{
    public string Name { get; init; } = "";
    /// <summary>Place in the load order, from 0. -1 when no list names the plugin.</summary>
    public int Position { get; init; } = -1;
    /// <summary>Listed as enabled, and its file is there.</summary>
    public bool Enabled { get; internal set; }
    public bool InData { get; internal set; }
    public MasterStyle Size { get; internal set; }
    /// <summary>The runtime prefix of the plugin's own records: "0A", "FD:03", "FE:09A". Empty when it isn't loaded.</summary>
    public string Slot { get; internal set; } = "";
    public long Length { get; internal set; }
}

/// <summary>
/// The load order as the running game makes it, with no Mutagen. Each plugin once: the game's own plugins that are in
/// Data, in the game's order (<see cref="Implicit"/>); Starfield.ccc's plugins that are in Data; plugins.txt's, in its
/// order; and last the blueprint plugins (the header flag 0x800), also one no list names when Data holds it as
/// BlueprintShips-&lt;a loaded plugin&gt;. A line of plugins.txt is enabled when it starts with '*'.
/// This is the game's own list of its files, read from its memory (GAPS S219; game 1.16.244, 46 plugins, 2026-12-17:
/// the one list the data handler keeps, of which its three slot arrays, Full, Light and Medium, are each the files of
/// that size in the same order, and each file's own index says the same). Mutagen 0.55 lists the game's own plugins
/// otherwise (BlueprintShips-Starfield.esm fourth, SFBGS006 and SFBGS007 first of the SFBGS ones), which gave 7 of 9
/// checked plugins another slot than the game's.
/// </summary>
public static class LoadOrder
{
    /// <summary>The plugins Starfield loads without being told to, in the order of the running game's own list: SFBGS00D
    /// and SFBGS050 before the other SFBGS plugins, the two blueprint plugins last (<see cref="Build"/> puts every
    /// blueprint plugin after the mods). An SFBGS plugin that isn't here (sfbgs00b.esm, sfbgs021.esm) is a plugin of
    /// plugins.txt like any other.</summary>
    public static readonly IReadOnlyList<string> Implicit = new[]
    {
        "Starfield.esm", "Constellation.esm", "OldMars.esm", "ShatteredSpace.esm", "SFBGS00D.esm", "SFBGS050.esm",
        "SFBGS003.esm", "SFBGS004.esm", "SFBGS006.esm", "SFBGS007.esm", "SFBGS008.esm", "SFBGS047.esm",
        "BlueprintShips-Starfield.esm", "BlueprintShips-SFBGS050.esm",
    };

    /// <summary>What a base plugin's blueprint plugin is named: BlueprintShips-Starfield.esm for Starfield.esm.</summary>
    public const string BlueprintPrefix = "BlueprintShips-";

    /// <summary>Starfield's own plugins.txt: %LOCALAPPDATA%\Starfield\Plugins.txt.</summary>
    public static string DefaultPluginsTxt =>
        Path.Combine(Environment.GetEnvironmentVariable("LocalAppData") ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Starfield", "Plugins.txt");

    /// <summary>Starfield.ccc sits in the game folder, beside Data.</summary>
    public static string DefaultCcc(string dataFolder) =>
        Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataFolder))) ?? dataFolder, "Starfield.ccc");

    /// <summary>The names plugins.txt lists, in order, with their enabled mark. Lines that name no plugin are returned in <paramref name="badLines"/>.</summary>
    public static List<(string Name, bool Enabled)> ParsePluginsTxt(IEnumerable<string> lines, List<string>? badLines = null)
    {
        var list = new List<(string, bool)>();
        foreach (var raw in lines)
        {
            var line = TrimComment(raw).Trim();
            if (line.Length == 0) continue;
            bool enabled = line[0] == '*';
            if (enabled) line = line[1..];
            if (IsPluginFileName(line)) list.Add((line, enabled));
            else badLines?.Add(raw);
        }
        return list;
    }

    /// <summary>A '#' starts a comment, except inside the plugin's name (anything up to the last .esm, .esp or .esl).</summary>
    static string TrimComment(string s)
    {
        int from = 0;
        foreach (var ext in new[] { ".esp", ".esm", ".esl" })
        {
            int at = s.LastIndexOf(ext, StringComparison.OrdinalIgnoreCase);
            if (at >= 0) from = Math.Max(from, at + 4);
        }
        int hash = s.IndexOf('#', from);
        return hash >= 0 ? s[..hash] : s;
    }

    static bool IsPluginFileName(string s) => s.Length > 4 && Files.IsPluginName(s) && s.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    static int TypeRank(string name) => name.EndsWith(".esm", StringComparison.OrdinalIgnoreCase) ? 0 : name.EndsWith(".esl", StringComparison.OrdinalIgnoreCase) ? 1 : 2;

    /// <summary>
    /// Every plugin: first the listed ones in load order (enabled or not, in Data or not), then the plugins in Data that
    /// no list names, by name. Slots are given to the enabled plugins that are in Data, counted per size.
    /// </summary>
    /// <param name="inData">Every plugin file that is there: its name, size style and length.</param>
    /// <param name="blueprint">The plugins whose header has the Blueprint flag (<see cref="PluginHeader.BlueprintFlag"/>):
    /// the game loads them after every other plugin, in the order the lists give them among themselves.</param>
    public static List<LoadOrderEntry> Build(IReadOnlyDictionary<string, (MasterStyle Size, long Length)> inData, IEnumerable<string>? pluginsTxtLines, IEnumerable<string>? cccLines, List<string>? badLines = null,
        IReadOnlySet<string>? blueprint = null)
    {
        var plugins = pluginsTxtLines == null ? new List<(string Name, bool Enabled)>() : ParsePluginsTxt(pluginsTxtLines, badLines);
        var listed = new List<(string Name, bool Enabled)>();
        foreach (var name in Implicit) if (inData.ContainsKey(name)) listed.Add((name, true));
        if (cccLines != null)
        {
            // Creation Club plugins that are in Data: in plugins.txt's order where it names them, masters first
            var ccc = cccLines.Select(l => l.Trim()).Where(l => IsPluginFileName(l) && inData.ContainsKey(l))
                .Select((l, i) => (Name: l, Index: plugins.FindIndex(p => p.Name.Equals(l, StringComparison.OrdinalIgnoreCase)), I: i))
                .OrderBy(x => TypeRank(x.Name)).ThenBy(x => x.Index).ThenBy(x => x.I);
            foreach (var c in ccc) listed.Add((c.Name, true));
        }
        listed.AddRange(plugins);
        // A blueprint plugin no list names is loaded with the plugin it is named for (blueprintships-sfta03.esm with
        // sfta03.esm: the game's list has it after BlueprintShips-SFBGS050.esm, loaded), in that plugin's place
        // among the blueprint plugins
        if (blueprint is { Count: > 0 })
            foreach (var (name, enabled) in listed.ToList())
            {
                string ships = BlueprintPrefix + name;
                if (enabled && inData.ContainsKey(name) && blueprint.Contains(ships) && inData.ContainsKey(ships)
                    && !listed.Any(l => l.Name.Equals(ships, StringComparison.OrdinalIgnoreCase))) listed.Add((ships, true));
            }
        // The blueprint plugins after every other, each group in its own order (a stable sort)
        if (blueprint is { Count: > 0 }) listed = listed.OrderBy(l => blueprint.Contains(l.Name) ? 1 : 0).ToList();

        var result = new List<LoadOrderEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // The name as the file spells it, when the file is there
        var spelled = inData.Keys.ToDictionary(k => k, k => k, StringComparer.OrdinalIgnoreCase);
        int pos = 0;
        foreach (var (name, enabled) in listed)
        {
            if (!seen.Add(name)) continue;
            result.Add(new LoadOrderEntry { Name = spelled.GetValueOrDefault(name, name), Position = pos++, Enabled = enabled });
        }
        foreach (var name in inData.Keys.OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
            if (seen.Add(name)) result.Add(new LoadOrderEntry { Name = name, Position = -1, Enabled = false });
        int full = 0, medium = 0, small = 0;
        foreach (var e in result)
        {
            if (!inData.TryGetValue(e.Name, out var file)) { e.Enabled = false; continue; }
            e.InData = true; e.Size = file.Size; e.Length = file.Length;
            if (!e.Enabled) continue;
            e.Slot = e.Size == MasterStyle.Small ? $"FE:{small++:X3}" : e.Size == MasterStyle.Medium ? $"FD:{medium++:X2}" : $"{full++:X2}";
        }
        return result;
    }

    /// <summary>The lines of a list file, or null when it isn't there. Read with sharing, so a mod manager writing it isn't blocked.</summary>
    public static string[]? ReadLines(string? path, out ulong stamp)
    {
        stamp = 0;
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        byte[] bytes;
        using (var fs = Files.OpenShared(path)) { bytes = new byte[fs.Length]; fs.ReadExactly(bytes); }
        stamp = XxHash3.HashToUInt64(bytes) | 1;
        using var reader = new StreamReader(new MemoryStream(bytes));
        var lines = new List<string>();
        while (reader.ReadLine() is string l) lines.Add(l);
        return lines.ToArray();
    }
}
