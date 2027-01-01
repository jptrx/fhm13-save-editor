using Fhm.Core;

/// <summary>Keeping players out of national teams, added in 1.5.0.</summary>
static class NationalTests
{
    public static void Run(string source, string work, Action<string, bool, string> check)
    {
        var s = new SaveGame(source);
        int mine = s.ManagedTeams[0], off = Enumerable.Range(0, s.Players.Count).Count(i => !new PlayerEdit(s, i).NationalTeams);
        check("national: nobody is kept out at first", off == 0 && !s.IsDirty, $"{off}");

        int one = s.Roster.OwnedBy(mine).First();
        var p = new PlayerEdit(s, one);
        byte[] before = s.Players.Original(one).ToArray();
        p.NationalTeams = false;
        byte[] now = s.Players.Get(one).Data;
        check("national: only one byte changes", now.Length == before.Length && now.Zip(before).Count(b => b.First != b.Second) == 1 && !new PlayerEdit(s, one).NationalTeams && s.EditedRecords == 1, "");
        p.NationalTeams = true;
        check("national: and it's put back", !s.Players.IsEdited(one), "");

        var t = new TeamDetails(s, mine, s.Teams.Get(mine));
        var squad = s.Roster.PlayersOf(mine).Union(s.Roster.OwnedBy(mine)).Where(i => !s.Players.Get(i).Flag("4f")).ToHashSet();
        t.AllowNationalTeams(false);
        var kept = Enumerable.Range(0, s.Players.Count).Where(i => !new PlayerEdit(s, i).NationalTeams).ToHashSet();
        check("national: the whole team and nobody else", kept.SetEquals(squad) && t.NationalTeams == (0, squad.Count) && s.EditedRecords == squad.Count, $"{kept.Count}");
        int free = NewPeople.Player(s, "Testi", "Maajoukkue", s.Players.Get(one).Int("68"), 4, s.Today.AddYears(-20), squad.First(i => s.Players.Get(i).Int("38") == 4));
        check("national: a new player can be picked", new PlayerEdit(s, free).NationalTeams, "");
        s.Players.RemoveLastAdded();
        new PlayerEdit(s, one).NationalTeams = true;
        check("national: one is let back in", t.NationalTeams == (1, squad.Count - 1), "");

        var back = new SaveGame(s.SaveAsNewLeague("National", Path.Combine(work, "national")));
        check("national: saved and read back", Enumerable.Range(0, back.Players.Count).Where(i => !new PlayerEdit(back, i).NationalTeams).ToHashSet().SetEquals(squad.Except([one])) && back.Players.Count == s.Players.Count, "");
        new TeamDetails(back, mine, back.Teams.Get(mine)).AllowNationalTeams(true);
        check("national: all let back in gives the old file", Enumerable.Range(0, back.Players.Count).All(i => back.Players.Get(i).Data.AsSpan().SequenceEqual(s.Players.Original(i))), "");
    }
}
