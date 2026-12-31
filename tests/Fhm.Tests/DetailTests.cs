using Fhm.Core;

/// <summary>The details added in 1.2.0: health, suspensions, languages, rights, retirement, staff jobs, colours, retired numbers, arenas and farm teams.</summary>
static class DetailTests
{
    public static void Run(string source, string work, Action<string, bool, string> check)
    {
        var s = new SaveGame(source);
        int players = s.Players.Count, mine = s.ManagedTeams[0];
        string? Refused(Action a) { try { a(); return null; } catch (Exception e) when (e is InvalidOperationException or ArgumentException) { return e.Message; } }
        string Full(Record r) => $"{s.Names[r.Int("18")]} {s.Names[r.Int("1c")]}";
        int Find(string name, int year) => Enumerable.Range(0, players).First(i => s.Players.Get(i) is var r && r.Int("year") == year && Full(r) == name);
        var all = Enumerable.Range(0, players).Select(i => s.Players.Get(i)).ToList();
        var staff = Enumerable.Range(0, s.Staff.Count).Select(i => s.Staff.Get(i)).ToList();
        var teams = Enumerable.Range(0, s.Teams.Count).Select(i => s.Teams.Get(i)).ToList();
        TeamDetails Team(int i) => new(s, i, s.Teams.Get(i));

        // ---- what the game stored ----
        var crosby = new PlayerEdit(s, Find("Sidney Crosby", 1987));
        var barkov = new PlayerEdit(s, Find("Aleksander Barkov", 1995));
        check("details: nicknames read right", crosby.Nickname == "Sid the Kid", crosby.Nickname);
        check("details: languages read right", barkov.Languages.Select(l => PlayerEdit.LanguageNames[l.Language]).ToHashSet().IsSupersetOf(["Finnish", "Russian"]), string.Join(", ", barkov.Languages.Select(l => $"{PlayerEdit.LanguageNames[l.Language]} {l.Level}")));
        check("details: everyone speaks a known language", all.All(r => r.Root["list20"].Items.All(l => r.Int(l["v1"]) < PlayerEdit.LanguageNames.Length)), "");
        check("details: everyone shoots left or right", all.All(r => r.Int("850") is 1 or 2), "");
        int based = staff.Count(r => r.Int("70") >= 0), home = staff.Count(r => r.Int("70") >= 0 && s.Places.Cities[r.Int("70")].StateNumber == r.Int("1b0"));
        check("details: staff are based where they are from", home > based * 0.9, $"{home} of {based}");
        int homes = teams.Count(t => t.Int("888") >= 0 && t.Int("830") >= 0), right = teams.Count(t => t.Int("888") >= 0 && t.Int("830") >= 0 && s.Places.Find(s.Arenas.Get(t.Int("888")).Int("c")) == t.Int("830"));
        check("details: arenas are in the team's city", right > homes * 0.85, $"{right} of {homes}");
        var numbers = Team(0).Numbers;
        check("details: Montreal's retired numbers", new[] { (4, "Jean Beliveau"), (99, "Wayne Gretzky"), (29, "Ken Dryden") }.All(n => numbers.Any(m => m.Number == n.Item1 && m.Player is { } k && s.Family.Name(k) == n.Item2)), $"{numbers.Count}");
        check("details: colours read right", Team(0)["128"] == (0xC6, 0, 0) && Team(mine) is var me && TeamDetails.Colours.SelectMany(c => c.Colours).All(c => { var v = me[c.Field]; me[c.Field] = v; return !s.IsDirty; }), "");
        check("details: reading changes nothing", !s.IsDirty, "");

        // ---- players ----
        var p = new PlayerEdit(s, s.Roster.OwnedBy(mine).First(i => new PlayerEdit(s, i) is var q && !q.IsInjured && q.Rec.Int("80") == mine && s.Roster.Blocked(q) is null));
        p.Nickname = "Testi"; bool named = p.Nickname == "Testi";
        p.Nickname = " "; check("details: a nickname is set and taken away", named && p.Nickname == "" && p.Rec.Int("20") == -1, "");
        s.Players.Revert(p.Index); p = new PlayerEdit(s, p.Index);
        var day = s.Today.AddDays(-5);
        int injury = s.Injuries.Keys.ElementAt(100);
        p.Injure(injury, day, 20);
        check("details: an injury with its date and length", p.IsInjured && p.InjuredOn == day && p.Rec.Int("878") == 20 && p.Injury == s.Injuries[injury], p.Injury ?? "");
        p.Heal(); check("details: and healed again", !p.IsInjured && !s.Players.IsEdited(p.Index), "");
        int league = s.Roster.LeagueOf(mine), before = p.Rec.Root["list22"].Items.Length;
        p.Suspend(league, 4); p.Suspend(league, 2); p.Suspend(0, 1);
        check("details: suspensions per league", p.Suspensions.ToHashSet().SetEquals([new(league, 2), new(0, 1)]) && p.Rec.Root["list22"].Items.Length == before + 2, "");
        p.Suspend(0, 0); check("details: a suspension ends", p.Suspensions.Single() == new Suspension(league, 2), "");
        p.SetLanguage(51, 80); p.SetLanguage(51, 90); bool speaks = p.Languages.Contains((51, 90));
        p.SetLanguage(51, 0); check("details: languages are learned and forgotten", speaks && p.Languages.All(l => l.Language != 51), "");
        check("details: the rights of a player under contract stay with the club", s.Roster.KeepsRights(0) && Refused(() => crosby.SetRights(0, 1)) is not null || Roster.IsFreeAgent(crosby), Refused(() => crosby.SetRights(0, 1)) ?? "");
        int nhl = Enumerable.Range(0, teams.Count).First(t => teams[t].Int("824") == 0);
        p.SetRights(0, nhl); bool held = p.RightsIn(0) == nhl;
        p.SetRights(0, -1); check("details: league rights", held && p.RightsIn(0) == -1 && Refused(() => p.SetRights(0, mine)) is not null, "");
        p.SetRights(0, nhl);
        check("details: favourite and disliked teams read right", teams[crosby.Rec.Int("74")].Text("str4") == "Penguins" && teams[crosby.Rec.Int("7c")].Text("str4") == "Flyers", "");

        var rookie = Enumerable.Range(0, players).Select(i => new PlayerEdit(s, i)).First(q => q.CanBeEntryLevel && q.IsEntryLevel);
        rookie.IsEntryLevel = false; bool standard = !rookie.IsEntryLevel; rookie.IsEntryLevel = true;
        check("details: entry-level contracts", standard && rookie.IsEntryLevel, Full(rookie.Rec));
        s.Players.Revert(rookie.Index);

        // Someone who retires here should have everything that all of the game's own retired players have in common.
        var gone = new PlayerEdit(s, s.Roster.OwnedBy(mine).First(i => i != p.Index && new PlayerEdit(s, i) is var q && s.Roster.Blocked(q) is null));
        gone.Injure(injury, day, 20);
        gone.Retire();
        var old = all.Where(r => r.Flag("4f")).ToList();
        var odd = s.Players.Schema.Fields.Where(f => f.Kind is NodeKind.I32 or NodeKind.U16 or NodeKind.I16 or NodeKind.U8 or NodeKind.I8 or NodeKind.Bool)
            .Where(f => old.GroupBy(r => r.Number(f.Name)).MaxBy(g => g.Count()) is { } usual && usual.Count() == old.Count && gone.Rec.Number(f.Name) != usual.Key).Select(f => $"{f.Name}={gone.Rec.Number(f.Name)}").ToList();
        check("details: a player who retires looks like the game's own retired players", odd.Count == 0 && gone.Rec.Root["list5"].Items.Length == 0 && gone.Contract is null && !gone.IsInjured, $"{old.Count} to compare with {string.Join(", ", odd)}");
        check("details: retired players can't be signed", s.Roster.Blocked(gone) is not null, "");
        var back = new PlayerEdit(s, gone.Index); back.Return();
        s.Roster.Sign(back, mine);
        check("details: someone who comes back can be signed", back.Rec.Int("864") == mine && back.Contract is not null && !back.IsRetired, "");
        back.Retire();

        // ---- staff ----
        int coach = s.Teams.Get(mine).Int("68"), rival = Enumerable.Range(0, teams.Count).First(t => t != mine && teams[t].Int("824") == league && teams[t].Int("68") >= 0 && teams[t].Int("6c") >= 0 && teams[t].Int("68") != teams[t].Int("6c"));
        int theirs = teams[rival].Int("68"), manager = teams[rival].Int("6c");
        check("details: a person's own manager is left alone", coach < 0 || !s.Staff.Get(coach).Flag("2b8") || (StaffJobs.CantAssign(s, theirs, 2, mine) is not null && StaffJobs.CantAssign(s, coach, 2, rival) is not null), "");
        int other = Enumerable.Range(0, teams.Count).First(t => t != mine && t != rival && teams[t].Int("824") == league && teams[t].Int("68") >= 0 && !s.Staff.Get(teams[t].Int("68")).Flag("2b8")), hired = teams[other].Int("68");
        StaffJobs.Assign(s, hired, 2, rival, 77_000, 3);
        Record now = s.Staff.Get(hired), let = s.Staff.Get(theirs);
        check("details: a coach changes teams", now.Int("80") == rival && now.Int("178") == 3 && now.Int("2bc") == 77_000 && s.Teams.Get(rival).Int("68") == hired && s.Teams.Get(other).Int("68") != hired && now.Root["list3"].Items.Length == 8 * now.Int("19a"), "");
        check("details: and the old one is let go", let.Int("80") == -1 && let.Int("2bc") == 0 && let.Int("178") == 0 && let.Root["list3"].Items.Length == 8 * let.Int("19a"), "");
        NewPeople.RevertTeam(s, rival);
        check("details: undoing the team's changes puts both back", s.Staff.Get(hired).Int("80") == other && s.Teams.Get(other).Int("68") == hired && s.Staff.Get(theirs).Int("80") == rival && s.Teams.Get(rival).Int("68") == theirs, "");
        check("details: and nothing is left over", !s.Staff.IsDirty && !s.Teams.IsEdited(rival) && !s.Teams.IsEdited(other), $"{s.Staff.EditedCount} {s.Teams.IsEdited(rival)} {s.Teams.IsEdited(other)}");
        StaffJobs.Assign(s, hired, 2, rival, 77_000, 3);
        NewPeople.RevertStaff(s, hired);
        check("details: undoing the new coach puts the old one back", s.Staff.Get(theirs).Int("80") == rival && s.Teams.Get(rival).Int("68") == theirs && !s.Staff.IsDirty && !s.Teams.IsEdited(rival) && !s.Teams.IsEdited(other), $"{s.Staff.EditedCount}");
        StaffJobs.LetGo(s, theirs); StaffJobs.Assign(s, hired, 2, rival, 77_000, 3); NewPeople.RevertStaff(s, hired);
        check("details: but not one who had been let go already", s.Staff.Get(theirs).Int("80") == -1 && s.Teams.Get(rival).Int("68") == -1, "");
        NewPeople.RevertStaff(s, theirs);
        StaffJobs.Assign(s, manager, 0, rival, 50_000, 2);
        check("details: one person can do both jobs", s.Teams.Get(rival).Int("68") == manager && s.Teams.Get(rival).Int("6c") == manager && s.Staff.Get(theirs).Int("80") == -1, "");
        StaffJobs.Retire(s, theirs);
        check("details: staff retire", s.Staff.Get(theirs).Flag("4f") && StaffJobs.CantAssign(s, theirs, 2, rival) is not null, "");

        // ---- teams ----
        var t = Team(mine);
        t["128"] = (1, 2, 3); t["58"] = (250, 0, 9);
        var dryden = numbers.First(n => n.Number == 29).Player!.Value;
        int had = t.Numbers.Count;
        t.AddNumber(new(29, 2020, false, dryden)); t.AddNumber(new(87, 2021, true, new Kin(false, crosby.Index)));
        t.SetNumber(had, new(30, 2019, true, dryden));
        check("details: numbers are retired and changed", t.Numbers.Count == had + 2 && t.Numbers[had] == new RetiredNumber(30, 2019, true, dryden) && t.Numbers[had + 1].Player == new Kin(false, crosby.Index), "");
        t.AddNumber(new(5, 2000, false, dryden)); t.RemoveNumber(had + 2);
        int pori = Enumerable.Range(0, s.Places.Cities.Count).First(i => s.Places.Name(i) == "Pori, Satakunta, Finland");
        t.EditArena(a => { a.SetText("30", "Testihalli"); a.Set("0", 12345); a.Set("6", 11); a.Set("8", 12); a.Set("4", 13); a.Set("38", 2); a.Set("10", 1); a.Set("c", s.Places.Cities[pori].Number); });
        check("details: only one arena changed", s.Arenas.EditedCount == 1, "");
        Team(rival).EditArena(a => a.Set("0", 1)); bool both = s.Arenas.EditedCount == 2;
        NewPeople.RevertTeam(s, rival); check("details: undoing a team's changes undoes its arena", both && s.Arenas.EditedCount == 1, "");

        StaffJobs.Assign(s, manager, 0, rival, 50_000, 2);
        var m = s.Staff.Get(manager); s.SetNickname(m, "Pomo"); m.Set("1b0", 1141); m.Set("268", 4); m.Set("290", 11); s.Staff.Put(manager, m);

        int farm = Enumerable.Range(0, teams.Count).First(i => teams[i].Int("4e0") >= 0 && teams[i].Int("4e0") != mine && s.Roster.PlayersOf(i).Any(q => s.Players.Get(q).Int("864") == teams[i].Int("4e0"))), parent = teams[farm].Int("4e0");
        var sent = s.Roster.PlayersOf(farm).Where(q => s.Players.Get(q).Int("864") == parent).ToList();
        int newParent = Enumerable.Range(0, teams.Count).First(i => i != parent && teams[i].Int("824") == teams[parent].Int("824"));
        check("details: farm teams can't go in circles", Refused(() => Team(parent).SetParent(farm)) is not null && Refused(() => Team(farm).SetParent(farm)) is not null, "");
        int went = Team(farm).SetParent(newParent);
        check("details: a farm team changes clubs", Team(farm).Parent == newParent && Team(newParent).FarmTeams.Contains(farm) && went == sent.Count && sent.All(q => s.Players.Get(q).Int("80") == parent && s.Players.Get(q).Int("864") == parent), $"{went} players went back");

        int emptied = Enumerable.Range(0, teams.Count).Last(i => teams[i].Int("824") == league && i != mine && i != rival && i != other), many = Team(emptied).Contracted;
        int released = Team(emptied).ReleaseAll();
        check("details: everybody is released", released > 10 && Team(emptied).Contracted == many - released, $"{released} of {many}");

        // ---- saved ----
        string root = Path.Combine(work, "details");
        if (Directory.Exists(root)) Directory.Delete(root, true);
        Directory.CreateDirectory(root);
        var expected = (Team: s.Teams.Get(mine).Data, Player: s.Players.Get(p.Index).Data, Gone: s.Players.Get(gone.Index).Data, Staff: s.Staff.Get(manager).Data);
        int retiredFile = s.Retired.EditedCount;
        var f = new SaveGame(s.SaveAsNewLeague("Details", root));
        var ft = new TeamDetails(f, mine, f.Teams.Get(mine));
        check("saved: colours and numbers", ft["128"] == (1, 2, 3) && ft["58"] == (250, 0, 9) && ft.Numbers.Count == had + 2 && f.Teams.Get(mine).Root["list45"].Items.Length == had + 2, "");
        var hall = f.Arenas.Get(ft.Arena); var line = hall.Root["list1"].Items is [.., var l] ? l : null;
        check("saved: the arena, and its history", hall.Text("30") == "Testihalli" && hall.Int("0") == 12345 && f.Places.Name(f.Places.Find(hall.Int("c"))) == "Pori, Satakunta, Finland" && (line is null || hall.Int(line["14"]) == 12345 && hall.Int(line["2"]) == 11 && hall.Int(line["4"]) == 12 && hall.Int(line["6"]) == 13 && hall.Int(line["18"]) == 2 && hall.Int(line["19"]) == 1), "");
        check("saved: the other arenas are as they were", Enumerable.Range(0, s.Arenas.Count).All(i => i == ft.Arena || f.Arenas.Raw(i).SequenceEqual(s.Arenas.Original(i))) && f.Arenas.Count == s.Arenas.Count, "");
        check("saved: the players", f.Players.Get(p.Index).Data.AsSpan().SequenceEqual(expected.Player) && f.Players.Get(gone.Index).Flag("4f") && f.Players.Get(gone.Index).Data.AsSpan().SequenceEqual(expected.Gone), "");
        check("saved: the staff", f.Staff.Get(manager).Data.AsSpan().SequenceEqual(expected.Staff) && f.Nickname(f.Staff.Get(manager)) == "Pomo", "");
        check("saved: the farm team", f.Teams.Get(farm).Int("4e0") == newParent, "");
        check("saved: the released players aren't in the lines", f.Teams.Get(emptied) is var e && Lineup.Main.All(u => e.Root[u.List].Items.All(i => e.Int(i["10"]) is var q && (q < 0 || f.Players.Get(q).Int("80") == emptied))), "");
        check("saved: retired players' file is untouched", retiredFile == 0 && f.Retired.Count == s.Retired.Count, "");
        Directory.Delete(root, true);
    }
}
