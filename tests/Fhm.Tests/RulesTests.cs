using Fhm.Core;

/// <summary>The league rules added in 1.3.0.</summary>
static class RulesTests
{
    public static void Run(string source, string work, Action<string, bool, string> check)
    {
        var s = new SaveGame(source);
        LeagueRules Of(int league) => new(s, league);
        bool Near(double a, double b) => Math.Abs(a - b) < 1e-9;
        var played = Enumerable.Range(0, s.Leagues.Count).Where(i => s.Leagues.Get(i) is var l && l.Flag("60c") && LeagueRules.Find(s, l) >= 0).ToList();
        var calendar = Load(source);
        (int At, Record? Entry) Entry(DatFile f, int league, int kind)
        {
            int at = Enumerable.Range(0, f.Count).FirstOrDefault(k => f.Get(k).Int("league") == league && f.Get(k).Int("kind") == kind, -1);
            return (at, at < 0 ? null : f.Get(at));
        }
        DateOnly Day(Record e) => new(e.Int("year"), e.Int("month"), e.Int("day"));

        // ---- what the game stored ----
        LeagueRules nhl = Of(0), liiga = Of(3);
        check("rules: read right", nhl["1c8"] == 2 && liiga["1c8"] == 3 && nhl["1fa"] == 23 && nhl["1fc"] == 50 && nhl.HasCap && !liiga.HasCap, "");
        check("rules: deadlines match the game's calendar", played.All(i => Of(i) is var r
            && (!r.HasTradeDeadline || !r.Is("20") || Entry(calendar, i, 5).Entry is { } a && Day(a) == r.TradeDeadline)
            && (!r.HasTransferDeadline || Entry(calendar, i, 6).Entry is { } b && (Day(b).Month, Day(b).Day) == (r.TransferDeadline.Month, r.TransferDeadline.Day))), "");   // a few leagues have the year of the game's first season here
        check("rules: goals per game match", played.All(i => Math.Abs(Of(i).Goals - Of(i)["b0"]) < 0.01), "");

        // ---- rules that depend on each other ----
        nhl["1fa"] = 60;
        check("rules: more contracts for a bigger roster", nhl["1fc"] == 60 && nhl["202"] == 90, $"{nhl["1fc"]} {nhl["202"]}");
        nhl["1fc"] = 40; check("rules: contracts can't go under the roster", nhl["1fc"] == 60, "");
        nhl["1fc"] = 99; check("rules: the protected list grows along", nhl["202"] == 99, "");
        nhl["240"] = 30; nhl["244"] = 35; check("rules: the youngest age stays under the oldest", nhl["244"] == 30, "");
        nhl["160"] = 1; check("rules: entry-level salaries reach the lowest salary", nhl["160"] == nhl["14"], "");
        nhl["160"] = 0; check("rules: or have no limit", nhl["160"] == 0, "");
        double cap = nhl.Cap;
        var capped = Enumerable.Range(0, s.Teams.Count).Where(i => s.Teams.Get(i).Int("824") == 0).ToDictionary(i => i, i => s.Teams.Get(i).Number("4dc"));
        check("rules: teams' own caps are the league's, or more with saved space", capped.Count == 32 && capped.Values.All(v => v >= cap), "");
        nhl.Cap = nhl.Floor - 1;
        bool Moved() => capped.All(t => s.Teams.Get(t.Key).Number("4dc") == t.Value + nhl.Cap - cap);
        check("rules: teams' caps move with the league's, and the floor stays under it", Moved() && nhl.Floor == nhl.Cap, "");
        check("rules: only the league's own teams", s.Teams.EditedIndexes.All(capped.ContainsKey), "");
        NewPeople.RevertTeam(s, capped.Keys.First()); check("rules: undoing a team keeps the new cap", Moved(), "");
        nhl.Cap = cap + 6_000_000; check("rules: and a second change starts from the first cap", Moved(), "");
        double foreign = liiga["v8"]; liiga.ForeignPlayers = 5;
        check("rules: foreign players", liiga["v4"] == 5 && liiga["v7"] == 5 && liiga["v8"] == foreign, "");

        double goals = liiga.Goals, ratio = liiga.Setting("138") / liiga.Setting("140"), total = liiga.Setting("138") + liiga.Setting("120");
        liiga.Goals = 6.5;
        check("rules: goals per game", Near(liiga.Goals, 6.5) && liiga["b0"] == 6.5 && Near(ratio, liiga.Setting("138") / liiga.Setting("140")) && Near(total, liiga.Setting("138") + liiga.Setting("120")), "");
        liiga.Goals = goals; check("rules: and back", Near(liiga.Goals, goals) && Near(total, liiga.Setting("138") + liiga.Setting("120")), "");
        liiga.Fights = 1; liiga.Penalties = 8; liiga.Assists = 1.5;
        check("rules: fights, penalties and assists are in both places", liiga["100"] == 1 && liiga["b8"] == 8 && liiga["c0"] == 1.5, "");

        // ---- the cap check ----
        foreach (int i in played.Where(i => Of(i).HasCap))
        {
            // Teams that spend less have saved up more cap space by now, so the payrolls counted here have to go down as the teams' own caps go up.
            var of = Enumerable.Range(0, s.Teams.Count).Where(t => s.Teams.Get(t).Int("824") == i).Select(t => (Pay: TeamStatus.Of(s, t, original: true)!.Payroll, Cap: new Record(s.Teams.Original(t).ToArray(), s.Teams.Schema).Number("4dc"))).ToList();
            check($"rules: payrolls are counted in {s.Leagues.Get(i).Text("str2")}", of.Count(t => t.Pay > 0) > of.Count / 2, $"{of.Average(t => t.Pay):N0}");
            double pay = of.Average(t => t.Pay), room = of.Average(t => t.Cap);
            if (of.Any(t => t.Cap != of[0].Cap)) check($"rules: and fit the saved cap space in {s.Leagues.Get(i).Text("str2")}", of.Sum(t => (t.Pay - pay) * (t.Cap - room)) < 0, "");
        }

        // ---- undo ----
        foreach (int i in new[] { 0, 3 }) { s.Rules.Revert(LeagueRules.Find(s, s.Leagues.Get(i))); s.Leagues.Revert(i); }
        LeagueRules.ShareCap(s, 0);
        check("rules: undone", !s.IsDirty, "");

        // ---- deadlines, saved and read back ----
        (nhl, liiga) = (Of(0), Of(3));
        var (first, last) = nhl.Season;
        check("rules: today is in the season", s.Today >= first && s.Today <= last, $"{first} - {last}");
        nhl.TradeDeadline = last.AddDays(-100);
        liiga.HasTransferDeadline = false;
        liiga.Turn("20", true); liiga.HasTradeDeadline = true;
        var tradeDay = liiga.TradeDeadline;
        check("rules: a new deadline is in this season", tradeDay >= first && tradeDay <= last, $"{tradeDay}");
        liiga["1c8"] = 2; liiga.Goals = 6;
        int idle = Enumerable.Range(0, s.Leagues.Count).First(i => !s.Leagues.Get(i).Flag("60c") && LeagueRules.Find(s, s.Leagues.Get(i)) >= 0 && Of(i).HasTradeDeadline);
        Of(idle).TradeDeadline = last;
        string saved = s.SaveAsNewLeague("rules test", work);
        try
        {
            var t = new SaveGame(saved);
            LeagueRules a = new(t, 0), b = new(t, 3);
            check("rules: saved", a.TradeDeadline == last.AddDays(-100) && !b.HasTransferDeadline && b.HasTradeDeadline && b["1c8"] == 2 && Near(b.Goals, 6), "");
            var after = Load(saved);
            var changed = new[] { Entry(calendar, 0, 5).At, Entry(calendar, 3, 6).At };
            check("rules: the calendar has the new trade deadline", Day(Entry(after, 0, 5).Entry!) == last.AddDays(-100) && Entry(after, 0, 5).Entry!.Int("free") == 0, "");
            check("rules: a deadline that's gone is marked as free", Entry(after, 3, 6).Entry!.Int("free") == 1, "");
            check("rules: a new deadline is added", after.Count == calendar.Count + 1 && Day(Entry(after, 3, 5).Entry!) == tradeDay && Entry(after, 3, 5).Entry!.Text("name") == Entry(calendar, 0, 5).Entry!.Text("name"), "");
            check("rules: leagues that aren't played stay out of it", Entry(after, idle, 5).At < 0, "");
            check("rules: other entries are as they were", Enumerable.Range(0, calendar.Count).Where(i => !changed.Contains(i)).All(i => after.Raw(i).SequenceEqual(calendar.Raw(i))), "");
            var edited = new[] { 0, 3, idle }.Select(i => LeagueRules.Find(s, s.Leagues.Get(i))).ToHashSet();
            var before = new SaveGame(source);
            check("rules: other leagues are as they were", Enumerable.Range(0, t.Rules.Count).All(i => edited.Contains(i) || t.Rules.Raw(i).SequenceEqual(before.Rules.Raw(i)))
                && Enumerable.Range(0, t.Leagues.Count).All(i => i == 3 || t.Leagues.Raw(i).SequenceEqual(before.Leagues.Raw(i))), "");
            check("rules: only the edited files changed", Directory.EnumerateFiles(source).Select(f => Path.GetFileName(f)!).Where(f => new FileInfo(Path.Combine(source, f)) is var x && (x.Length != new FileInfo(Path.Combine(saved, f)).Length || x.Length < 20_000_000 && !File.ReadAllBytes(x.FullName).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(saved, f))))).ToHashSet().IsSubsetOf(["rules.dat", "leagues.dat", "league_event.dat"]), "");
        }
        finally { Directory.Delete(saved, true); }

        // ---- a change that has nothing to do with dates leaves the calendar alone ----
        s = new SaveGame(source);
        Of(0)["1c8"] = 3;
        saved = s.SaveAsNewLeague("rules test 2", work);
        try { check("rules: the calendar is left alone otherwise", File.ReadAllBytes(Path.Combine(saved, "league_event.dat")).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(source, "league_event.dat"))), ""); }
        finally { Directory.Delete(saved, true); }
    }

    private static DatFile Load(string league) => DatFile.Load(Path.Combine(league, "league_event.dat"), FileSchema.For("league_event"));
}
