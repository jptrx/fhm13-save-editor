using System.Diagnostics;
using Fhm.Core;

/// <summary>Moves, signings, injuries and special abilities, checked against how the game's own players look.</summary>
static class RosterTests
{
    static readonly string[] Lines = [.. Enumerable.Range(62, 17).Select(i => "list" + i)];

    public static void Run(string source, string work, Action<string, bool, string> check)
    {
        var s = new SaveGame(source);
        int nhl = 0;
        int LeagueOf(int t) => t < 0 ? -1 : s.Teams.Get(t).Int("824");
        PlayerEdit P(int i) => new(s, i);
        var free = Enumerable.Range(0, s.Players.Count).Select(i => (i, r: s.Players.Get(i))).Where(p => p.r.Int("864") == -1 && !p.r.Flag("4f") && !p.r.Flag("4e") && p.r.Number("670") > 4).Take(4).Select(p => p.i).ToArray();
        Console.WriteLine($"open offers name players: {string.Join(", ", s.Roster.Offered)}");
        check("the save is consistent before any edit", Problems(s) is { Count: 0 }, string.Join("; ", Problems(s).Take(3)));

        // Heal.
        var hurt = Enumerable.Range(0, s.Players.Count).Where(i => s.Players.Get(i).Int("874") != -1).ToList();
        var healthy = s.Players.Get(Enumerable.Range(0, s.Players.Count).First(i => s.Players.Get(i).Int("874") == -1 && s.Players.Get(i).Int("80") == 0));
        string[] health = ["874", "878", "50#2", "568", "569", "56a", "56c", "570", "86c"];
        var names = hurt.Select(i => P(i).Injury).Distinct().ToList();
        foreach (int i in hurt) P(i).Heal();
        check("heal: every injured player ends up like a healthy one", hurt.Count > 0 && hurt.All(i => !P(i).IsInjured && health.All(f => s.Players.Get(i).Number(f) == healthy.Number(f))), $"{hurt.Count} players, e.g. {string.Join(", ", names.Take(3))}");
        foreach (int i in hurt) P(i).Revert();
        check("heal: undo", !s.IsDirty, "");

        // Special abilities.
        int gifted = Enumerable.Range(0, s.Players.Count).First(i => P2(i).Length == 2);
        int[] P2(int i) { var r = s.Players.Get(i); return [.. r.Root["list25"].Items.Select(x => r.Int(x["10"]))]; }
        var e = P(gifted); int[] had = e.Abilities;
        e.SetAbilities([25, -1, 3]);
        check("abilities: set, with gaps closed", P(gifted).Abilities.SequenceEqual([25, 3]), string.Join(", ", P(gifted).Abilities.Select(a => PlayerEdit.SpecialAbilities[a])));
        e.SetAbilities([1, 1, 2]); check("abilities: no duplicates", e.Abilities.SequenceEqual([1, 2]), "");
        e.SetAbilities([]); check("abilities: remove all", e.Abilities.Length == 0, "");
        e.SetAbilities(had); check("abilities: putting them back is not an edit", !s.IsDirty, "");

        // Move a captain who is in groups and lines (the off-season save has no lines, so put him in some).
        int from = 0, to = Enumerable.Range(1, s.Teams.Count - 1).First(t => LeagueOf(t) == nhl);
        int captain = s.Teams.Get(from).Int("928"), other = s.Teams.Get(from).Int("92c");
        var team = s.Teams.Get(from);
        foreach (int id in new[] { other, captain, 77 }) { var it = Record.NewItem(team.Root["list62"]); it.Set("ffffffff", id); team.Add(team.Root["list62"], it); }
        team.Set(team.Root["list7"].Items[1]["10"], captain); team.Set(team.Root["list49"].Items[1]["v1"], 1);
        s.Teams.Put(from, team);
        var moved = P(captain);
        int number = moved.Rec.Int("75a"), salary = moved.Rec.Int(moved.Contract!["20"]);
        s.Roster.Move(moved, to);
        var r = s.Players.Get(captain);
        check("move: team, owner, contract and rights follow", r.Int("80") == to && r.Int("864") == to && r.Int("868") == to && r.Int(P(captain).Contract!["4c"]) == to && Rights(r, nhl) == to && r.Int(P(captain).Contract!["20"]) == salary, $"{Name(s, captain)}: {TeamName(s, from)} -> {TeamName(s, to)}, #{number} -> #{r.Int("75a")}");

        // Move to another league, assign to a farm team and back.
        int abroad = Enumerable.Range(0, s.Teams.Count).First(t => LeagueOf(t) == 2);
        s.Roster.Move(P(other), abroad);
        r = s.Players.Get(other);
        check("move to another league: old league no longer holds the rights", r.Int("864") == abroad && Rights(r, nhl) == -2 && (Rights(r, 2) ?? abroad) == abroad, $"{Name(s, other)} -> {TeamName(s, abroad)}");
        int farm = Enumerable.Range(0, s.Teams.Count).First(t => s.Teams.Get(t).Int("4e0") == to && LeagueOf(t) == 1);
        int sent = Enumerable.Range(0, s.Players.Count).First(i => i != captain && s.Players.Get(i).Int("80") == to);
        s.Roster.Move(P(sent), farm);
        r = s.Players.Get(sent);
        check("assignment to the farm team keeps the contract", r.Int("80") == farm && r.Int("864") == to && r.Int("868") == to && r.Int(P(sent).Contract!["4c"]) == to && Rights(r, nhl) == to, $"{Name(s, sent)} -> {TeamName(s, farm)}");
        s.Roster.Move(P(sent), to);
        check("call-up", s.Players.Get(sent).Int("80") == to, "");
        s.Roster.Move(P(sent), farm);

        // Sign free agents in different kinds of league.
        int junior = Active(s, 2), college = Active(s, 6), khl = abroad;
        var clock = Stopwatch.StartNew();
        int k = 0;
        foreach (int t in new[] { to, khl, junior, college })
        {
            int i = free[k++];
            s.Roster.Sign(P(i), t);
            var diff = Unusual(s, i, t);
            var c = P(i).Contract!; r = s.Players.Get(i);
            check($"sign with {TeamName(s, t)}: looks like the league's own contracts", r.Int("864") == t && diff.Count == 0 && (r.Int(PlayerEdit.SalarySlots(c)[1]["v1"]) == -1) == (t == to), $"{Name(s, i)}, {r.Int(PlayerEdit.SalarySlots(c)[0]["v1"]):N0} a year, type {r.Int(c["54"])}{(diff.Count > 0 ? "; differs in " + string.Join(", ", diff) : "")}");
        }
        Console.WriteLine($"signings took {clock.ElapsedMilliseconds} ms");
        check("signing twice is refused", Throws(() => s.Roster.Sign(P(free[0]), to)), "");
        if (s.Roster.Offered.FirstOrDefault(-1) is >= 0 and var offered) check("a player in an open offer can't be moved", s.Roster.Blocked(P(offered)) is not null && Throws(() => s.Roster.Move(P(offered), to)), Name(s, offered));

        // Save, reload, and look at the whole league again.
        string root = Path.Combine(work, "roster"); if (Directory.Exists(root)) Directory.Delete(root, true); Directory.CreateDirectory(root);
        int edited = s.Teams.EditedCount;
        var n = new SaveGame(s.SaveAsNewLeague("Roster", root));
        check("saving doesn't change what is shown as edited", s.Teams.EditedCount == edited && s.Teams.Get(from).Int("928") == captain, "");
        var bad = Problems(n);
        check("the whole league is consistent after reloading", bad.Count == 0, string.Join("; ", bad.Take(5)));
        team = n.Teams.Get(from);
        var ids = AllIds(team, skip: "list24").ToHashSet();
        check("the old team no longer refers to the players it lost", !ids.Contains(captain) && !ids.Contains(other) && team.Int("928") == -1 && team.Int("92c") == -1, "");
        check("lines: others move up, last place empty", team.Root["list62"].Items.Select(x => team.Int(x["ffffffff"])).SequenceEqual([77, -1, -1]), "");
        check("special roles: place emptied and unlocked", team.Int(team.Root["list7"].Items[1]["10"]) == -1 && team.Int(team.Root["list49"].Items[1]["v1"]) == 0, "");
        check("groups keep at least two members", team.Root["s872b70"].Items[0]["list1"].Items.All(g => g["list1"].Items.Length >= 2), "");

        // Undo everything.
        foreach (int i in s.Players.EditedIndexes) s.Players.Revert(i);
        s.Teams.Revert(from);
        check("undo leaves nothing behind", !s.IsDirty, "");
    }

    static bool Throws(Action a) { try { a(); return false; } catch (InvalidOperationException) { return true; } }
    static string Name(SaveGame s, int i) { var r = s.Players.Get(i); return $"{s.Names[r.Int("18")]} {s.Names[r.Int("1c")]}"; }
    static string TeamName(SaveGame s, int t) { var r = s.Teams.Get(t); return $"{r.Text("str3")} {r.Text("str4")}".Trim(); }
    static int? Rights(Record r, int league) => r.Root["list5"].Items.Where(e => r.Int(e["v1"]) == league).Select(e => (int?)r.Int(e["v2"])).FirstOrDefault();
    static Group? Contract(Record r) => r.Root["list3"].Items.Select(i => i["s324800"].Items[0]).FirstOrDefault(c => r.Int(c["52"]) == 0);
    static int Active(SaveGame s, int type) => Enumerable.Range(0, s.Players.Count).Select(i => s.Players.Get(i)).Where(r => r.Int("864") >= 0 && r.Int(Contract(r)!["54"]) == type).Select(r => r.Int("864")).GroupBy(t => t).First(g => g.Count() > 10).Key;

    /// <summary>Contract fields whose value none of the player's league mates has.</summary>
    static List<string> Unusual(SaveGame s, int player, int team)
    {
        int league = s.Teams.Get(team).Int("824");
        var teams = Enumerable.Range(0, s.Teams.Count).Where(t => s.Teams.Get(t).Int("824") == league).ToHashSet();
        var mates = new Dictionary<string, HashSet<double>>();
        for (int i = 0; i < s.Players.Count; i++)
        {
            if (s.Players.IsEdited(i)) continue;
            var r = s.Players.Get(i);
            if (!teams.Contains(r.Int("864"))) continue;
            foreach (var (f, v) in Fields(r)) (mates.TryGetValue(f, out var set) ? set : mates[f] = []).Add(v);
        }
        return [.. Fields(s.Players.Get(player)).Where(f => !mates[f.Item1].Contains(f.Item2)).Select(f => $"{f.Item1}={f.Item2}")];

        static IEnumerable<(string, double)> Fields(Record r)
        {
            foreach (var v in Contract(r)!.Values)
                if (v.Node.Kind is not (NodeKind.List or NodeKind.Str) && v.Node.Name is not ("48" or "4c" or "year" or "month" or "day" or "20" or "14" or "38")) yield return ("contract " + v.Node.Name, r.Number(v));
            yield return ("contract slots", Contract(r)!["list1"].Items.Length);
            foreach (var f in new[] { "160", "161", "162", "163", "164", "870", "17e", "628", "7f8", "7c4", "7c8", "7d0", "7f0", "86c" }) yield return (f, r.Number(f));
        }
    }

    /// <summary>Rules that hold for every player in the game's own saves.</summary>
    internal static List<string> Problems(SaveGame s)
    {
        var bad = new List<string>();
        var jerseys = new HashSet<(int, int)>();
        for (int i = 0; i < s.Players.Count; i++)
        {
            var r = s.Players.Get(i);
            var all = r.Root["list3"].Items.Select(c => c["s324800"].Items[0]).ToList();
            var active = all.Where(c => r.Int(c["52"]) == 0).ToList();
            int team = r.Int("80"), owner = r.Int("864");
            if (active.Count != (owner >= 0 ? 1 : 0)) bad.Add($"player {i}: {active.Count} active contracts, owner {owner}");
            else if (owner >= 0 && r.Int(active[0]["4c"]) != owner) bad.Add($"player {i}: contract with another team");
            if ((team < 0) != (owner < 0)) bad.Add($"player {i}: team {team}, owner {owner}");
            for (int c = 0; c < all.Count; c++) if (r.Int(all[c]["48"]) != c) bad.Add($"player {i}: contract {c} is numbered {r.Int(all[c]["48"])}");
            if (owner >= 0 && s.Teams.Get(owner).Int("824") == 0)
            {
                if (Rights(r, 0) != owner) bad.Add($"player {i}: NHL rights {Rights(r, 0)}, owner {owner}");
                if (team == owner && !jerseys.Add((team, r.Int("75a")))) bad.Add($"player {i}: jersey {r.Int("75a")} used twice");
            }
        }
        return bad;
    }

    static IEnumerable<int> AllIds(Record r, string skip)
    {
        IEnumerable<int> Walk(Val v) => v.Node.Kind == NodeKind.I32 ? [r.Int(v)] : v.Node.Kind is NodeKind.List or NodeKind.Struct or NodeKind.Fixed or NodeKind.Opt ? v.Items.SelectMany(g => g.Values).SelectMany(Walk) : [];
        // Incidents and their cool-downs are history the game keeps too.
        return r.Root.Values.Where(v => v.Node.Name != skip && v.Node.Name != "s872b70").SelectMany(Walk).Concat(r.Root["s872b70"].Items[0]["list1"].Items.SelectMany(g => g.Values).SelectMany(Walk));
    }
}
