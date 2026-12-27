using Fhm.Core;

/// <summary>Attributes above 20, goalies, and the game's own reasons for turning a team down.</summary>
static class LimitTests
{
    public static void Run(string source, string work, Action<string, bool, string> check)
    {
        var s = new SaveGame(source);
        int mine = s.ManagedTeams[0], players = s.Players.Count;
        var all = Enumerable.Range(0, players).Where(i => !s.Players.Get(i).Flag("4f")).ToList();
        int goalie = all.First(i => s.Players.Get(i).Int("38") == 0), centre = all.First(i => s.Players.Get(i).Int("38") == 4), defender = all.First(i => s.Players.Get(i).Int("38") == 1);

        // Goalies.
        int made = NewPeople.Player(s, "Uusi", "Vahti", 121, 0, new DateOnly(2005, 1, 1));
        check("goalie: a new one is a goalie with a goalie's role", s.Players.Get(made).Int("38") == 0 && s.Players.Get(made).Int("5fc") is >= 10 and <= 15, "");
        bool refused = false;
        try { NewPeople.Player(s, "Uusi", "Vahti", 121, 0, new DateOnly(2005, 1, 1), centre); } catch (ArgumentException) { refused = true; }
        check("goalie: a skater's ratings are not copied to one", refused, "");
        int moved = NewPeople.Player(s, "Uusi", "Pakki", 121, 1, new DateOnly(2005, 1, 1), centre);
        check("copy: the chosen position wins", s.Players.Get(moved).Int("38") == 1 && s.Players.Get(moved).Int("2c4") == s.Players.Get(centre).Int("2c4") && s.Players.Get(moved).Int("5fc") < 10, $"role {s.Players.Get(moved).Int("5fc")}");
        var e = new PlayerEdit(s, centre);
        int role = e.Rec.Int("5fc");
        e.SetPositionRating(0, 20);
        check("goalie: a skater who becomes one gets a goalie's role", e.Rec.Int("38") == 0 && e.Rec.Int("5fc") is >= 10 and <= 15, "");
        e.SetPositionRating(0, 0);
        check("goalie: changing back undoes that", e.Rec.Int("5fc") == role && !s.Players.IsEdited(centre), "");
        var odd = all.Where(i => s.Players.Get(i) is var r && r.Int("38") >= 0 && (r.Int("38") == 0) != (r.Int("5fc") is >= 10 and <= 15)).ToList();
        check("roles: the game's own players have the role this expects", odd.Count <= 1, $"{odd.Count} don't");

        // Attributes up to 40.
        foreach (int i in new[] { goalie, centre, defender })
        {
            var p = new PlayerEdit(s, i);
            for (int f = 0x2c0; f <= 0x2e8; f++) p.Set(f.ToString("x"), 20);
            double at20 = p.Rec.Number("670");
            for (int f = 0x2c0; f <= 0x2e8; f++) p.Set(f.ToString("x"), PlayerEdit.MaxAttribute);
            check("limits: 40 rates higher than 20 and fits the fields", p.Rec.Number("670") > at20 && p.Rec.Int("2c4") == 40 && p.Rec.Int(p.Rec.Int("38") == 0 ? "304" : "300") == 2000, $"{at20:0.0} -> {p.Rec.Number("670"):0.0}, role score {p.Rec.Int("8a4")}");
            p.Revert();
        }

        // Interest.
        int league = s.Roster.LeagueOf(mine), ceiling = s.Leagues.Get(league).Int("2a2");
        int star = all.First(i => s.Players.Get(i) is var r && r.Int("864") == -1 && r.Number("670") is > 5 and < 8 && r.Int("8a4") > ceiling && r.Int("38") > 0);
        var q = new PlayerEdit(s, star);
        double ability = q.Rec.Number("670");
        check("interest: a player above the league's level is seen as such", !s.Roster.IsInterested(q, mine), $"{q.FirstName} {q.LastName}: {s.Roster.WhyNotInterested(q, mine)}");
        s.Roster.MakeInterested(q, mine);
        check("interest: the button lowers the score to that level only", s.Roster.IsInterested(q, mine) && q.Rec.Int("8a4") == ceiling && q.Rec.Number("670") == ability, $"{ceiling}");
        new PlayerEdit(s, star).Set("2f3", 11);
        check("interest: later edits elsewhere keep it", s.Roster.IsInterested(new(s, star), mine), "");
        var again = new PlayerEdit(s, star); int shot = again.Rec.Int("2c4");
        again.Set("2c4", shot + 1); again.Set("2c4", shot);
        check("interest: changing a rating works the score out again", !s.Roster.IsInterested(again, mine), "");
        s.Roster.MakeInterested(again, mine);
        int best = all.MaxBy(i => s.Players.Get(i).Number("670"));
        double bestAbility = s.Players.Get(best).Number("670"), bestPotential = s.Players.Get(best).Number("678");
        s.Roster.MakeInterested(new(s, best), mine);
        check("interest: even for the best player in the game", s.Roster.IsInterested(new(s, best), mine) && s.Players.Get(best).Number("670") <= 8.5 && s.Players.Get(best).Number("678") == bestPotential, $"{bestAbility:0.0} shown as {s.Players.Get(best).Number("670"):0.0}");

        var why = new SortedDictionary<string, int>(); int left = 0, young = 0;
        foreach (int i in all.Where(i => s.Players.Get(i).Int("864") == -1 && !s.Players.IsEdited(i)).Where((_, k) => k % 8 == 0).ToList())
        {
            var p = new PlayerEdit(s, i);
            string before = s.Roster.WhyNotInterested(p, mine) ?? "(would talk)";
            why[before] = why.GetValueOrDefault(before) + 1;
            s.Roster.MakeInterested(p, mine);
            if (!s.Roster.IsInterested(p, mine)) { left++; if (PlayerEdit.AgeOn(PlayerEdit.Birthday(p.Rec), s.Today) < 20) young++; why["after: " + s.Roster.WhyNotInterested(p, mine)] = why.GetValueOrDefault("after: " + s.Roster.WhyNotInterested(p, mine)) + 1; }
            p.Revert();
        }
        check("interest: only teenagers from another continent still say no", why.Keys.Where(k => k.StartsWith("after")).All(k => k.Contains("overseas")) && young == left, string.Join("; ", why.Select(w => $"{w.Key}: {w.Value}")));

        // Staff money.
        var (salaries, money) = NewPeople.StaffMoney(s, mine);
        var team = s.Teams.Get(mine);
        check("staff money: budget less salaries and severance", salaries > 0 && money == team.Number("880") - team.Number("884") - salaries, $"{money:N0}");
        team.Set("884", team.Number("880")); s.Teams.Put(mine, team);
        check("staff money: severance as high as the budget leaves nothing", NewPeople.StaffMoney(s, mine).Left == -salaries, "");
        s.Teams.Revert(mine);
        var normal = Enumerable.Range(0, s.Teams.Count).Where(t => s.Roster.LeagueOf(t) == 0).ToList();
        check("staff money: the NHL teams can afford their staff", normal.All(t => NewPeople.StaffMoney(s, t).Left >= 0), $"{normal.Count(t => NewPeople.StaffMoney(s, t).Left < 0)} of {normal.Count} can't");

        string root = Path.Combine(work, "limits"); if (Directory.Exists(root)) Directory.Delete(root, true); Directory.CreateDirectory(root);
        var n = new SaveGame(s.SaveAsNewLeague("Limits", root));
        check("interest: holds in the saved league", n.Roster.IsInterested(new(n, star), mine) && n.Players.Get(star).Int("8a4") == ceiling, "");
    }
}
