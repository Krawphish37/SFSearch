// The test of GAPS S219: the load order and the slots are the running game's.
// What the game does was read from its memory (game 1.16.244, 2026-12-17, a load order of 46 plugins): the one list of
// files its data handler keeps, its three slot arrays and each file's own index.
// The order and the slots below are the ones it gave its own plugins and the two Creations of plugins.txt; the mods
// stand in for the 28 that followed, which kept the order of plugins.txt.
using SFSearch.Index;

namespace SFSearch.Index.Tests;

static class GameOrderTests
{
    public static string Run(Ctx ctx)
    {
        static void Check(bool ok, string what) => Ctx.Check(ok, what);
        const MasterStyle F = MasterStyle.Full, M = MasterStyle.Medium, S = MasterStyle.Small;
        // Data, in no order that matters
        var data = new (string Name, MasterStyle Size, bool Blueprint)[]
        {
            ("BlueprintShips-Starfield.esm", F, true), ("BlueprintShips-SFBGS050.esm", F, true), ("blueprintships-sfta03.esm", F, true),
            ("blueprintships-notloaded.esm", F, true), ("SFBGS050.esm", F, false), ("SFBGS047.esm", S, false), ("SFBGS00D.esm", F, false),
            ("sfbgs00b.esm", M, false), ("sfbgs021.esm", S, false), ("SFBGS008.esm", S, false), ("SFBGS007.esm", S, false),
            ("SFBGS006.esm", M, false), ("SFBGS004.esm", S, false), ("SFBGS003.esm", M, false), ("ShatteredSpace.esm", F, false),
            ("OldMars.esm", S, false), ("Constellation.esm", S, false), ("Starfield.esm", F, false), ("sfta03.esm", M, false),
            ("ModFull.esm", F, false), ("ModLight.esm", S, false), ("ModMedium.esm", M, false), ("ModOff.esm", F, false),
            ("notloaded.esm", F, false),
        };
        var inData = data.ToDictionary(d => d.Name, d => (d.Size, 1000L), StringComparer.OrdinalIgnoreCase);
        var blueprint = data.Where(d => d.Blueprint).Select(d => d.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // plugins.txt as a mod manager writes it: two Creations of Bethesda's first, then the mods; one is off, and the
        // blueprint plugins of sfta03.esm and notloaded.esm aren't named at all
        var txt = new[] { "# a comment", "*sfbgs00b.esm", "*sfbgs021.esm", "*sfta03.esm", "*ModLight.esm", "*ModFull.esm", "ModOff.esm", "*ModMedium.esm", "notloaded.esm" };
        var order = LoadOrder.Build(inData, txt, null, null, blueprint);
        string[] game =
        {
            "Starfield.esm 00", "Constellation.esm FE:000", "OldMars.esm FE:001", "ShatteredSpace.esm 01",
            "SFBGS00D.esm 02", "SFBGS050.esm 03", "SFBGS003.esm FD:00", "SFBGS004.esm FE:002", "SFBGS006.esm FD:01",
            "SFBGS007.esm FE:003", "SFBGS008.esm FE:004", "SFBGS047.esm FE:005", "sfbgs00b.esm FD:02", "sfbgs021.esm FE:006",
            "sfta03.esm FD:03", "ModLight.esm FE:007", "ModFull.esm 04", "ModMedium.esm FD:04",
            "BlueprintShips-Starfield.esm 05", "BlueprintShips-SFBGS050.esm 06", "blueprintships-sfta03.esm 07",
        };
        var got = order.Where(e => e.Enabled).Select(e => $"{e.Name} {e.Slot}").ToList();
        Check(got.SequenceEqual(game), $"the loaded plugins and their slots aren't the game's:\n  got  {string.Join(", ", got)}\n  game {string.Join(", ", game)}");
        var inOrder = order.Where(e => e.Position >= 0).ToList();
        Check(inOrder.Select(e => e.Position).SequenceEqual(Enumerable.Range(0, inOrder.Count)), "the positions don't count up from 0");
        var off = order.Where(e => !e.Enabled).Select(e => $"{e.Name} {e.Position}").ToList();
        Check(off.SequenceEqual(new[] { "ModOff.esm 17", "notloaded.esm 19", "blueprintships-notloaded.esm -1" }),
            $"a plugin that is off stays off and in its place, and its blueprint plugin isn't loaded: {string.Join(", ", off)}");
        // With no blueprint plugins named, nothing moves to the end and none is added
        var plain = LoadOrder.Build(inData, txt, null);
        Check(plain.Count(e => e.Enabled) == game.Length - 1 && plain[12].Name == "BlueprintShips-Starfield.esm", "without the blueprint set the order should be the lists' own: the game's plugins, then plugins.txt's");
        return $"{game.Length} loaded plugins get the place and the slot the running game gave them: its own plugins in its own order, the plugins of plugins.txt in its order, the blueprint plugins after every other, one of them named by no list";
    }
}
