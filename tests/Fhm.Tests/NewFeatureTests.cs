using System.Buffers.Binary;
using Fhm.Core;

/// <summary>League rules, lines, tactics, offers, and creating people.</summary>
static class NewFeatureTests
{
    public static void Run(string source, string work, Action<string, bool, string> check)
    {
        var s = new SaveGame(source);
        int mine = s.ManagedTeams[0];
        string TeamName(int t) { var r = s.Teams.Get(t); return $"{r.Text("str3")} {r.Text("str4")}".Trim(); }
        List<int> League(int l) => [.. Enumerable.Range(0, s.Teams.Count).Where(t => s.Teams.Get(t).Int("824") == l && s.Teams.Get(t).Flag("808"))];

        // Rules: the untouched league should be (nearly) legal, or we misread a rule.
        var active = s.Roster.ActiveTeams().SelectMany(g => g).ToList();
        var status = active.Select(t => (Team: t, Status: TeamStatus.Of(s, t))).Where(x => x.Status is not null).ToList();
        foreach (var rule in status.SelectMany(x => x.Status!.Checks).GroupBy(c => c.Rule))
            Console.WriteLine($"      {rule.Key}: {rule.Count()} teams, {rule.Count(c => c.Broken)} broken, {rule.Count(c => c.Over > 0)} over if it applied now");
        foreach (int t in new[] { 0, 1, 2, mine }) Console.WriteLine($"      {TeamName(t)}: {string.Join("; ", TeamStatus.Of(s, t)?.Checks.Select(c => c.Text) ?? ["no rules"])}");
        foreach (var g in status.SelectMany(x => x.Status!.Checks.Where(c => c.Broken).Select(c => (c.Rule, League: s.Teams.Get(x.Team).Int("824"), c.Text))).GroupBy(x => (x.Rule, x.League)).OrderByDescending(g => g.Count()).Take(14))
            Console.WriteLine($"      broken {g.Key.Rule} x{g.Count()} in {s.Leagues.Get(g.Key.League).Text("str1")}: {g.First().Text}");
        int broken = status.Count(x => x.Status!.Checks.Any(c => c.Broken));
        check("rules: the game's own teams follow them", broken < status.Count * 0.03, $"{broken} of {status.Count} teams break one; {string.Join(", ", status.Where(x => x.Status!.Checks.Any(c => c.Broken)).Take(4).Select(x => TeamName(x.Team) + ": " + x.Status!.Checks.First(c => c.Broken).Text))}");
        check("rules: nothing to report without edits", TeamStatus.NewProblems(s).Count == 0, "");
        var nhl = League(0);
        int stars = nhl[0], donor = nhl[1];
        foreach (int i in s.Roster.PlayersOf(donor).Where(i => s.Players.Get(i).Int("864") == donor && s.Roster.Blocked(new(s, i)) is null).OrderByDescending(i => s.Players.Get(i).Number("670")).Take(12).ToList())
        {
            var preview = TeamStatus.After(s, i, p => s.Roster.Move(p, stars), stars)!;
            check("rules: preview keeps nothing", s.Players.Get(i).Int("80") == donor, $"{preview.Payroll:N0}");
            s.Roster.Move(new(s, i), stars);
            if (preview.Payroll != TeamStatus.Of(s, stars)!.Payroll) check("rules: preview equals the result", false, "");
        }
        var problems = TeamStatus.NewProblems(s);
        check("rules: twelve extra stars break the cap", problems.Any(p => p.Team == stars && p.Check.Rule == "Salary cap"), string.Join("; ", problems.Select(p => TeamName(p.Team) + ": " + p.Check.Text)));
        foreach (int i in s.Players.EditedIndexes) s.Players.Revert(i);

        // Lines.
        foreach (int t in new[] { stars, mine })
        {
            var rec = s.Teams.Get(t);
            var lines = new Lineup(s, t, rec);
            lines.Fill();
            var dressed = lines.Dressed();
            var flagged = s.Roster.PlayersOf(t).Where(i => s.Players.Get(i).Flag("870")).ToHashSet();
            var special = Lineup.Special.SelectMany(u => Enumerable.Range(0, u.Spots.Length).Select(i => lines[u, i])).ToList();
            var once = Lineup.Main.SelectMany(u => Enumerable.Range(0, u.Spots.Length).Select(i => lines[u, i])).Where(p => p >= 0).ToList();
            bool units = Lineup.Special.All(u => Enumerable.Range(0, u.Spots.Length).Select(i => lines[u, i]).Where(p => p >= 0).ToList() is var x && x.Distinct().Count() == x.Count);
            check($"lines: {TeamName(t)} filled", flagged.SetEquals(dressed) && once.Distinct().Count() == once.Count && special.All(p => p < 0 || dressed.Contains(p)) && units && dressed.Count <= 20 && (t != stars || (dressed.Count == 20 && special.All(p => p >= 0))), $"{lines.Summary()} {special.Count(p => p < 0)} special places empty");
        }
        {
            var rec = s.Teams.Get(stars); var lines = new Lineup(s, stars, rec);
            var u1 = Lineup.Main[0]; var u2 = Lineup.Main[1];
            int a = lines[u1, 1], b = lines[u2, 1];
            lines.Set(u1, 1, b);
            check("lines: picking someone from another line swaps them", lines[u1, 1] == b && lines[u2, 1] == a && rec.Int(rec.Root["list49"].Items[1]["v1"]) == 1, "");
            var pp = Lineup.Special.First(u => Enumerable.Range(0, u.Spots.Length).Any(i => lines[u, i] == b));
            lines.Set(u1, 1, -1);
            check("lines: leaving the line-up also leaves the special teams", Lineup.Special.All(u => Enumerable.Range(0, u.Spots.Length).All(i => lines[u, i] != b)) && !s.Players.Get(b).Flag("870"), pp.Title);
            lines.Clear();
            check("lines: clear", lines.Dressed().Count == 0 && s.Roster.PlayersOf(stars).All(i => !s.Players.Get(i).Flag("870")), "");
            lines.Fill();
        }
        NewPeople.RevertTeam(s, stars);
        check("lines: undo", !s.Teams.IsEdited(stars) && s.Roster.PlayersOf(stars).All(i => !s.Players.IsEdited(i)), "");
        check("lines and dressing don't count as roster changes", TeamStatus.NewProblems(s).Count == 0, "");

        // Tactics.
        {
            var rec = s.Teams.Get(mine); var t = new Tactics(s, mine, rec);
            bool match = Enumerable.Range(0, 12).All(k => s.TacticNames.Any(n => n.Kind == k && n.Id == t.Choice(Tactics.WholeTeam, k))) && Tactics.Units.All(u => Enumerable.Range(0, 12).All(k => s.TacticNames.Any(n => n.Kind == k && n.Id == t.Choice(u, k))));
            check("tactics: every stored choice is one of its kind", match, string.Join(", ", Enumerable.Range(0, 12).Select(k => s.TacticNames.First(n => n.Id == t.Choice(Tactics.WholeTeam, k)).Name)));
            check("tactics: tendencies are 0-4 everywhere", Tactics.Units.Append(Tactics.WholeTeam).All(u => Enumerable.Range(0, 8).All(k => t.Tendency(u, k) is >= 0 and <= 4)), "");
            t.SetChoice(Tactics.WholeTeam, 0, 3); t.SetOwn(Tactics.Units[0], true); t.SetTendency(Tactics.Units[0], 2, 4); t.SetUsesTendency(Tactics.Units[0], 2, true);
            check("tactics: a unit's own settings start from the team's", t.Choice(Tactics.Units[0], 0) == 3 && t.HasOwn(Tactics.Units[0]) && rec.Int(rec.Root["opt46"].Items[0]["124"]) == 1 && rec.Int(rec.Root["opt46"].Items[0]["130"]) == 4, "");
            rec.Set("680", 250.5); s.Teams.Put(mine, rec);
        }

        // Create players and staff.
        int players = s.Players.Count, staff = s.Staff.Count, nextPlayer = Next(source, player: true), nextStaff = Next(source, player: false);
        var star = Enumerable.Range(0, players).Where(i => s.Players.Get(i) is var r && !r.Flag("4f")).MaxBy(i => s.Players.Get(i).Number("670"));
        int starPosition = s.Players.Get(star).Int("38");
        var made = new List<int>();
        for (int pos = 0; pos < 6; pos++) made.Add(NewPeople.Player(s, "Testi", "Pelaaja" + pos, 60, pos, new DateOnly(2006 - pos * 3, 3, 4)));
        made.Add(NewPeople.Player(s, "Copy", "Star", 60, starPosition, new DateOnly(2004, 2, 29), star));
        var clone = new PlayerEdit(s, made[^1]);
        check("create: a copy is as good as the original", Math.Abs(clone.Rec.Number("670") - s.Players.Get(star).Number("670")) < 0.02, $"{clone.Rec.Number("670"):0.00}, potential {clone.Rec.Number("678"):0.00}");
        check("create: positions and names are as asked", Enumerable.Range(0, 6).All(k => s.Players.Get(made[k]).Int("38") == k && new PlayerEdit(s, made[k]).LastName == "Pelaaja" + k && PlayerEdit.Birthday(s.Players.Get(made[k])).Year == 2006 - k * 3), string.Join(", ", made.Select(m => $"{s.Players.Get(m).Number("670"):0.0}/{s.Players.Get(m).Number("678"):0.0}")));
        clone.Set("2c4", 12); clone.Revert();
        check("create: undo goes back to the player as created", s.Players.Get(made[^1]).Int("2c4") == s.Players.Get(star).Int("2c4"), "");
        s.Players.RemoveLastAdded();
        made[^1] = NewPeople.Player(s, "Copy", "Again", 60, starPosition, new DateOnly(2004, 2, 29), star);
        s.Roster.Sign(new(s, made[^1]), mine, 2);
        s.Roster.Sign(new(s, made[1]), stars);
        var people = NewPeople.StaffRoles.Select(r => (r.Role, Index: NewPeople.StaffMember(s, "Uusi", "Valmentaja", 60, r.Role, new DateOnly(1975, 5, 5)))).ToList();
        int coachDesk = s.Teams.Get(mine).Int("6c");
        foreach (var p in people)
            if (NewPeople.CantHire(s, p.Index, mine) is null) NewPeople.Hire(s, p.Index, mine, NewPeople.UsualSalary(s, p.Role, mine));
        check("staff: hired where there is room", people.Count(p => s.Staff.Get(p.Index).Int("80") == mine) == 3 && s.Teams.Get(mine).Int("6c") == coachDesk, string.Join(", ", people.Select(p => $"{p.Role}:{s.Staff.Get(p.Index).Int("2bc")}")));
        int famous = Enumerable.Range(0, staff).First(i => s.Staff.Get(i) is var r && r.Int("80") == -1 && !r.Flag("4f") && r.Int("16a") is > 60 and <= 100);
        bool was = NewPeople.StaffInterested(s, s.Staff.Get(famous), mine);
        NewPeople.MakeStaffInterested(s, famous, mine);
        check("staff: made interested", !was && NewPeople.StaffInterested(s, s.Staff.Get(famous), mine), $"reputation now {s.Staff.Get(famous).Int("16a")}");

        // Offers.
        Console.WriteLine("      offers: " + string.Join("; ", Offer.All(s).Select(o => $"{o.Status} {(o.IsTrade ? "trade" : "transfer")} {o.TeamA}/{o.TeamB} fee {o.FeeA:N0} {o.Blocked()}")));
        var offer = new Offer(s, 0);
        int target = s.Roster.PlayersOf(offer.TeamB).First(i => s.Players.Get(i).Int("864") == offer.TeamB), back = s.Roster.OwnedBy(offer.TeamA).First(i => i < players && s.Players.Get(i).Int("80") == offer.TeamA);
        Put(offer, "b0", target); Put(offer, "a8", back);
        offer = new Offer(s, 0) { FeeA = 5000 };
        check("offers: a player in one can't be moved", s.Roster.Blocked(new(s, target)) is not null, "");
        offer.Accept();
        check("offers: accepted trade swaps the players", s.Players.Get(target).Int("864") == offer.TeamA && s.Players.Get(back).Int("864") == offer.TeamB && new Offer(s, 0).Status == "Accepted", "");
        offer = new Offer(s, 0); offer.Undo();
        check("offers: undo", s.Players.Get(target).Int("864") == offer.TeamB && new Offer(s, 0).IsOpen && s.Roster.Unbooked(offer.TeamA) == (0, 0, 0), "");
        offer = new Offer(s, 0); Put(offer, "b0", target); Put(offer, "a8", back);
        offer = new Offer(s, 0) { FeeA = 5000 }; offer.Accept();
        double budget = s.Teams.Get(offer.TeamA).Number("688"), sellerBudget = s.Teams.Get(offer.TeamB).Number("688");

        var talks = ContractTalk.All(s, mine);
        if (talks.Count > 0)
        {
            var talk = new ContractTalk(s, talks[0], mine);
            int offered = talk.Salary();
            talk.Accept(offered, 2);
            check("talks: the player signs on the offered terms", talk.Player.Rec.Int("864") == mine && talk.Contract is null && talk.Player.Rec.Int(PlayerEdit.SalarySlots(talk.Player.Contract!)[2]["v1"]) == offered, $"{talk.Player.FirstName} {talk.Player.LastName} for {offered:N0}");
        }
        else Console.WriteLine("      no contract talks in this save");

        // Save it all and look again.
        string root = Path.Combine(work, "people"); if (Directory.Exists(root)) Directory.Delete(root, true); Directory.CreateDirectory(root);
        string folder = s.SaveAsNewLeague("People", root);
        var n = new SaveGame(folder);
        check("create: everyone is there after reloading", n.Players.Count == players + 7 && n.Staff.Count == staff + 5 && new PlayerEdit(n, made[0]).LastName == "Pelaaja0" && Enumerable.Range(0, n.Players.Count).All(i => n.Players.Get(i).Int("5c") == i), "");
        check("create: ids are unique and the counters moved on", Enumerable.Range(0, n.Players.Count).Select(i => n.Players.Get(i).Int("90")).Max() == nextPlayer + 6 && Next(folder, true) == nextPlayer + 7 && Next(folder, false) == nextStaff + 5 && n.Staff.Get(n.Staff.Count - 1).Int("2a4") == nextStaff + 4, "");
        check("create: side files have grown along", Count(folder, "scouting.dat") == players + 7 && Count(folder, "line_chemistry.dat") == players + 7 && new FileInfo(Path.Combine(folder, "line_chemistry.dat")).Length == new FileInfo(Path.Combine(source, "line_chemistry.dat")).Length + 7 * 64 && new FileInfo(Path.Combine(folder, "scouting.dat")).Length == new FileInfo(Path.Combine(source, "scouting.dat")).Length + 7 * 4, "");
        check("offers: fees are booked on saving", n.Teams.Get(offer.TeamA).Number("688") == budget - 5000 && n.Teams.Get(offer.TeamB).Number("688") == sellerBudget + 5000 && n.Trades.Get(0).Int("c8") == 2, $"{budget:N0} -> {n.Teams.Get(offer.TeamA).Number("688"):N0}");
        check("season points survive", n.Teams.Get(mine).Number("680") == 250.5, "");
        check("the whole league is consistent after reloading", RosterTests.Problems(n) is { Count: 0 } bad, string.Join("; ", RosterTests.Problems(n).Take(4)));
        var again = new SaveGame(folder); NewPeople.Player(again, "Second", "Round", 60, 4, new DateOnly(2007, 1, 1));
        string twice = again.Save(Path.Combine(work, "backups"));
        check("create: works again on a league with created players", new SaveGame(folder).Players.Count == players + 8 && File.Exists(Path.Combine(twice, "world.dat")), "");

        void Put(Offer o, string list, int player) { var i = Record.NewItem(o.Rec.Root[list]); i.Set("10", player); o.Rec.Add(o.Rec.Root[list], i); s.Trades.Put(o.Index, o.Rec); }
    }

    private static int Count(string folder, string file) => BinaryPrimitives.ReadInt32BigEndian(File.ReadAllBytes(Path.Combine(folder, file)).AsSpan(4));
    private static int Next(string folder, bool player)
    {
        var d = File.ReadAllBytes(Path.Combine(folder, "world.dat"));
        if (!player) return BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(d.Length - 4));
        var s = new SaveGame(folder);
        int highest = Enumerable.Range(0, s.Players.Count).Max(i => s.Players.Get(i).Int("90"));
        return Enumerable.Range(8, d.Length - 12).Select(o => BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(o))).First(v => v == highest + 1);
    }
}
