using Fhm.Core;

/// <summary>The experimental features of 1.4.0: salary cap on and off, drafts, playoffs, schedule settings and league structure.</summary>
static class ExperimentalTests
{
    public static void Run(string source, string work, Action<string, bool, string> check)
    {
        var s = new SaveGame(source);
        var played = Enumerable.Range(0, s.Leagues.Count).Where(i => s.Leagues.Get(i) is var l && l.Flag("60c") && LeagueRules.Find(s, l) >= 0).ToList();
        LeagueStructure Structure(int league, Record? r = null) => new(s, league, r ?? s.Leagues.Get(league));
        LeaguePlayoffs? Playoffs(int league) => LeaguePlayoffs.Of(s, league, s.Leagues.Get(league));
        var league = Enumerable.Range(0, s.Teams.Count).ToDictionary(t => t, t => s.Teams.Get(t).Int("824"));
        int[] TeamsOf(int l) => [.. league.Where(t => t.Value == l).Select(t => t.Key)];
        bool Refused(Action a) { try { a(); return false; } catch (InvalidOperationException) { return true; } }
        void Undo(int l) { s.Leagues.Revert(l); s.Rules.Revert(LeagueRules.Find(s, s.Leagues.Get(l))); LeagueRules.ShareCap(s, l); LeagueStructure.UndoAll(s, l); }

        check("experimental: nothing is opened before it's needed", !s.DraftsOpen && !s.PlayoffsOpen && !LeagueStructure.IsEdited(s, 0), "");

        // ---- salary cap ----
        foreach (int i in new[] { 3, 1, 32 })
        {
            var r = new LeagueRules(s, i);
            bool had = r.HasCap;
            if (had) { r.TurnCap(false); check($"experimental: cap off in {i}", !r.HasCap && r.Floor == 0 && s.Teams.EditedIndexes.Count == 0 && LeagueStructure.IsEdited(s, i), ""); }
            else
            {
                r.TurnCap(true);
                var pay = TeamsOf(i).Select(t => TeamStatus.Of(s, t)!.Payroll).ToList();
                check($"experimental: a new cap in {i} fits every team", r.HasCap && r.Cap >= pay.Max() && r.Cap >= r.SmallestCap && r.Floor == 0 && TeamsOf(i).All(t => s.Teams.Get(t).Number("4dc") == r.Cap), $"{r.Cap} {pay.Max()}");
                r.Cap += 50_000; check($"experimental: and teams follow it in {i}", TeamsOf(i).All(t => s.Teams.Get(t).Number("4dc") == r.Cap), "");
                check($"experimental: a new cap in {i} breaks no team", TeamStatus.NewProblems(s).Count == 0, "");
            }
            r.TurnCap(had); check($"experimental: cap back in {i}", r.HasCap == had && !s.Teams.IsDirty, "");
            Undo(i); check($"experimental: cap undone in {i}", !s.IsDirty, "");
        }

        // ---- drafts ----
        var nhl = LeagueDraft.Of(s, s.Leagues.Get(0));
        check("experimental: drafts are read right", nhl is [{ Name: "NHL Entry Draft", Rounds: 7, YoungestAge: 18, OldestAge: 20 }] && played.Sum(i => LeagueDraft.Of(s, s.Leagues.Get(i)).Count) >= 8, "");
        int[] PickRounds(int t, string list) => [.. s.Teams.Get(t) is var r ? r.Root[list].Items.Select(g => r.Int(g.Values.First())) : []];
        foreach (int l in new[] { 0, 11, 13 })
            foreach (var (d, k) in LeagueDraft.Of(s, s.Leagues.Get(l)).Select((d, k) => (d, k)))
            {
                string list = k == 0 ? "list21" : "list22";
                int rounds = d.Rounds, own = TeamsOf(l)[0];
                var teams = d.Leagues.SelectMany(TeamsOf).ToList();
                var before = teams.ToDictionary(t => t, t => PickRounds(t, list).Length);
                check($"experimental: {d.Name}: picks match the rounds", (k > 0 || teams.Sum(t => PickRounds(t, list).Length) == teams.Count * rounds * 4) && teams.All(t => PickRounds(t, list).All(r => r <= rounds)), $"{teams.Sum(t => PickRounds(t, list).Length)} {teams.Count} {rounds}");
                d.Rounds = rounds + 2;
                check($"experimental: {d.Name}: more rounds", teams.All(t => PickRounds(t, list).Count(r => r > rounds) == 8) && teams.All(t => PickRounds(t, list).Max() == rounds + 2), "");
                NewPeople.RevertTeam(s, own); check($"experimental: {d.Name}: undoing a team keeps them", PickRounds(own, list).Max() == rounds + 2, "");
                d.Rounds = rounds - 1;
                check($"experimental: {d.Name}: fewer rounds", teams.All(t => PickRounds(t, list).All(r => r < rounds)) && teams.Sum(t => PickRounds(t, list).Length) < before.Values.Sum(), "");
                d.Rounds = rounds; check($"experimental: {d.Name}: the same picks are back", !s.IsDirty, "");
            }
        nhl[0].OldestAge = 17; check("experimental: ages stay in order", nhl[0].YoungestAge == 17, "");
        nhl[0].Serpentine = true; nhl[0].TradablePicks = 1; nhl[0].Rounds = 9;
        check("experimental: an edited draft marks its league", LeagueStructure.IsEdited(s, 0) && !LeagueStructure.IsEdited(s, 11), "");
        Undo(0); check("experimental: drafts undone", !s.IsDirty, "");

        // ---- playoffs ----
        foreach (int i in played)
        {
            if (Playoffs(i) is not { } p) continue;
            string name = s.Leagues.Get(i).Text("str2")!;
            check($"experimental: playoffs of {name} are read right", p.Rounds.Any() && p.LastDay <= new DateOnly(p.Start.Year, 6, 25) && p.Start.Month is >= 2 and <= 8 && p.Choices.Any(c => c.Type == p.Format), $"{p.Start} {p.LastDay} {p.Format}");
            int own = p.Format; var was = s.Playoffs.Raw(s.Rules.Get(LeagueRules.Find(s, s.Leagues.Get(i))).Int("108")).ToArray();
            foreach (var (type, title) in p.Choices.Where(c => c.Type != own))
            {
                if (Refused(() => p.Format = type)) { check($"experimental: {name}: {title} is refused only when it takes too long", p.Format == own && p.Start > new DateOnly(p.Start.Year, 4, 10), $"{p.Start}"); continue; }
                int rounds = p.Rounds.Count();
                check($"experimental: {name}: {title}", p.Format == type && rounds is >= 1 and <= 4 && p.Rounds.Last().Title == "Final" && p.Rounds.All(r => p.Wins(r) is >= 1 and <= 4) && p.FormatFits && p.Playoffs.Int("1a0") == rounds - 1, $"{rounds}");
                p.Format = own;
                if (p.IsEdited) { check($"experimental: {name}: back from {title}", false, ""); p.Undo(); }
            }
        }
        check("experimental: formats undone", !s.IsDirty, "");
        var cup = Playoffs(0)!;
        var final = LeaguePlayoffs.All[^1];
        check("experimental: cup length", cup.Wins(final) == 4 && cup.Rounds.Count() == 4 && cup.NameOf(final) == "Stanley Cup Finals", "");
        check("experimental: too long playoffs are refused", Refused(() => cup.SetBetween(final, 5)) && !s.IsDirty, $"{cup.LastDay}");
        cup.SetWins(final, 2); cup.SetName(final, "Cup Final"); cup.SetRest(final, 5);
        check("experimental: cup edited", cup.Wins(final) == 2 && cup.NameOf(final) == "Cup Final" && cup.Rest(final) == 5 && LeagueStructure.IsEdited(s, 0), "");
        Undo(0); check("experimental: playoffs undone", !s.IsDirty, "");

        // ---- structure ----
        foreach (int i in played)
        {
            var l = s.Leagues.Get(i);
            check($"experimental: {l.Text("str2")}'s teams are where the league has them", TeamsOf(i).All(t => LeagueStructure.Find(l, t) == (s.Teams.Get(t).Int("828"), s.Teams.Get(t).Int("82c"))), "");
        }
        var record = s.Leagues.Get(0);
        var big = Structure(0, record);
        var divisions = big.Conferences.SelectMany((c, i) => c.Divisions.Select((d, k) => (i, k, d.Teams))).ToList();
        check("experimental: divisions are read", big.HasDivisions && divisions.Count == 4 && divisions.Sum(d => d.Teams.Length) == 32 && !Structure(3).HasDivisions, "");
        int mover = divisions[0].Teams[2], other = divisions[3].Teams[1];
        big.Move(mover, divisions[3].i, divisions[3].k);
        check("experimental: a team moved", LeagueStructure.Find(s.Leagues.Get(0), mover) == (divisions[3].i, divisions[3].k) && s.Teams.Get(mover).Int("828") == divisions[3].i && s.Teams.Get(mover).Int("82c") == divisions[3].k, "");
        var more = divisions[0].Teams.Where(t => t != mover).TakeWhile(t => !Refused(() => big.Move(t, divisions[3].i, divisions[3].k))).ToList();
        check("experimental: not below what the playoffs need", more.Count == divisions[0].Teams.Length - 4 && big.Conferences.Select(c => c.Divisions.Sum(d => d.Teams.Length)).Sum() == 32 && big.Conferences[divisions[0].i].Divisions[divisions[0].k].Teams.Length == 3
            && big.Conferences.SelectMany(c => c.Divisions).SelectMany(d => d.Teams).Distinct().Count() == 32, $"{more.Count}");
        foreach (int t in more) big.Move(t, divisions[0].i, divisions[0].k);
        big.Move(other, divisions[0].i, divisions[0].k);
        big.Rename(0, -1, "Sunrise"); big.Rename(1, 1, "Middle"); big.Abbreviate(1, 1, "MID");
        NewPeople.RevertTeam(s, mover); check("experimental: undoing a team leaves it in its new division", s.Teams.Get(mover).Int("828") == divisions[3].i, "");
        var rules = new LeagueRules(s, 0, record) { ["1bc"] = 82, ["158"] = 1 };
        rules.Set("26e", 10);
        var del = new LeagueRules(s, 6);
        check("experimental: promotion is known", Structure(3).LeagueBelow == 59 && Structure(6).LeagueBelow == 62 && Structure(0).LeagueBelow == -1 && LeaguePlayoffs.QualificationSeries(s, 3) is { } q && q.Contains("MESTIS") && LeaguePlayoffs.QualificationSeries(s, 0) is null, "");
        del["228"] = 2;
        Playoffs(0)!.SetWins(final, 3);
        foreach (var d in LeagueDraft.Of(s, s.Leagues.Get(0))) d.Rounds = 8;
        new LeagueRules(s, 3).TurnCap(true);

        // ---- saved and read back ----
        string saved = s.SaveAsNewLeague("experimental test", work);
        try
        {
            var t = new SaveGame(saved);
            var l = t.Leagues.Get(0);
            var now = new LeagueStructure(t, 0, l).Conferences;
            check("experimental: saved", now[0].Name == "Sunrise" && now[1].Divisions[1] is { Name: "Middle", Abbreviation: "MID" } && LeagueStructure.Find(l, mover) == (divisions[3].i, divisions[3].k) && LeagueStructure.Find(l, other) == (divisions[0].i, divisions[0].k)
                && l.Int("26e") == 10 && new LeagueRules(t, 0)["1bc"] == 82 && new LeagueRules(t, 6)["228"] == 2 && new LeagueRules(t, 3).HasCap && LeaguePlayoffs.Of(t, 0, l)!.Wins(final) == 3 && LeagueDraft.Of(t, l)[0].Rounds == 8, "");
            check("experimental: teams saved", t.Teams.Get(other) is var o && o.Int("828") == divisions[0].i && o.Int("82c") == divisions[0].k && o.Root["list21"].Items.Count(g => o.Int(g.Values.First()) == 8) == 4, "");
            var before = new SaveGame(source);
            int cupAt = before.Rules.Get(LeagueRules.Find(before, before.Leagues.Get(0))).Int("108");
            check("experimental: everything else is as it was", Enumerable.Range(0, t.Playoffs.Count).All(i => i == cupAt || t.Playoffs.Raw(i).SequenceEqual(before.Playoffs.Raw(i)))
                && Enumerable.Range(0, t.Drafts.Count).All(i => i == 0 || t.Drafts.Raw(i).SequenceEqual(before.Drafts.Raw(i)))
                && Enumerable.Range(0, t.Leagues.Count).All(i => i == 0 || t.Leagues.Raw(i).SequenceEqual(before.Leagues.Raw(i)))
                && Enumerable.Range(0, t.Teams.Count).All(i => league[i] is 0 or 3 || t.Teams.Raw(i).SequenceEqual(before.Teams.Raw(i))), "");
        }
        finally { Directory.Delete(saved, true); }
        foreach (int i in new[] { 0, 3, 6 }) Undo(i);
        check("experimental: all undone", !s.IsDirty, $"{s.Teams.EditedCount} {s.Leagues.EditedCount} {s.Rules.EditedCount} {s.Playoffs.EditedCount} {s.Drafts.EditedCount}");
    }
}
