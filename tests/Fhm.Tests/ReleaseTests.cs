using Fhm.Core;

/// <summary>Releasing players, buyouts and interest.</summary>
static class ReleaseTests
{
    public static void Run(string source, string work, Action<string, bool, string> check)
    {
        var s = new SaveGame(source);
        check("the managed team is found", s.ManagedTeams.Length > 0, $"team {s.ManagedTeams[0]}");
        check("tactic names are read", s.TacticNames.Length > 0, $"{s.TacticNames.Length}");
        int club = 0, i = s.Roster.OwnedBy(club).First(p => !s.Roster.Offered.Contains(p) && new PlayerEdit(s, p) is { Contract: not null } e && s.Roster.BuyoutCost(e).Length > 0);
        var p = new PlayerEdit(s, i);
        int[] cost = s.Roster.BuyoutCost(p);
        double before = s.Teams.Get(club).Number(s.Teams.Get(club).Root["list27"].Items[0]["10"]);
        s.Roster.Release(p, buyout: true);
        var r = s.Players.Get(i);
        check("release: free agent without a running contract", r.Int("80") == -1 && r.Int("864") == -1 && r.Int("868") == -1 && new PlayerEdit(s, i).Contract is null, $"player {i}, {cost.Length} seasons of {cost[0]:N0}");
        p.Revert();
        check("release: undo also takes back the buyout", s.Roster.Unbooked(club).Buyouts == 0 && !s.IsDirty, "");
        s.Roster.Release(new PlayerEdit(s, i), buyout: true);
        var q = new PlayerEdit(s, s.Roster.PlayersOf(club).First());
        s.Roster.MakeInterested(q, s.ManagedTeams[0]);
        check("interest: nothing stands in the way", s.Roster.IsInterested(q, s.ManagedTeams[0]), "");
        string root = Path.Combine(work, "release"); if (Directory.Exists(root)) Directory.Delete(root, true); Directory.CreateDirectory(root);
        var n = new SaveGame(s.SaveAsNewLeague("Release", root));
        var t = n.Teams.Get(club);
        check("release: buyout is booked on saving", t.Number(t.Root["list27"].Items[0]["10"]) == before + cost[0], "");
        check("saving leaves the open league's teams as they were", s.Teams.EditedCount == 0, "");
    }
}
