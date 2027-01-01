namespace Fhm.Core;

/// <summary>
/// Creates players and staff. A new record starts as a copy of someone similar who has no team and no history, because that is the only way to be sure
/// that everything the game expects is there; then everything personal is replaced.
/// </summary>
public static class NewPeople
{
    private const int None = 9999;

    public static readonly (int Role, string Name)[] StaffRoles = [(2, "Head Coach"), (5, "Assistant Coach"), (1, "General Manager"), (4, "Scout"), (7, "Trainer")];
    private static readonly string[] CopiedStaffFields =
        ["16a", "216", "218", "21a", "21c", "21e", "220", "222", "224", "226", "228", "22a", "22c", "22e", "230", "232", "234", "236", "238", "23a", "23c", "23e", "240", "242", "244", "24e", "250", "252", "254", "256"];

    /// <param name="position">0-5, as in <see cref="PlayerEdit.Positions"/>.</param>
    /// <param name="like">A player whose ratings, potential, size and abilities to copy, or -1. A goalie can't be copied to a skater or the other way round.</param>
    /// <returns>The new player's index. The player is a free agent.</returns>
    public static int Player(SaveGame save, string first, string last, int nation, int position, DateOnly born, int like = -1)
    {
        var model = like >= 0 ? save.Players.Get(like) : null;
        if (model is not null && !CanCopy(model, position)) throw new ArgumentException("A goalie can't have the ratings of a skater, or a skater those of a goalie.");
        int start = Template(save.Players, r => r.Int("864") == -1 && r.Int("80") == -1 && r.Int("38") == position && r.Int("874") == -1 && r.Root["list3"].Items.Length == 0,
            born.Year, nation);
        if (start < 0) throw new InvalidOperationException("Can't create this person: no unattached player without a history was found to start from.");
        var r = save.Players.Get(start);

        r.Set("5c", save.Players.Count);
        r.Set("90", save.Side.NextPlayerId + save.Players.AddedCount);
        r.Set("862", 1);           // national teams may pick them
        r.Set("6a8", -1);          // no photo
        r.SetText("str1", "");     // not a player from the game's own database
        Identity(save, r, save.Players, first, last, nation, born);
        r.Set("6a", None); r.Set("6c", None);
        if (model is not null)
        {
            for (int f = 0x2c0; f <= 0x2f9; f++) r.Set(f.ToString("x"), model.Int(f.ToString("x")));
            foreach (var f in new[] { "2fc", "300", "304", "50", "52", "572", "574", "576", "578", "57a" }) r.Set(f, model.Number(f));
            if (model.Int("38") == position) r.Set("5fc", model.Int("5fc"));
            Group[] to = r.Root["list1"].Items, from = model.Root["list1"].Items;
            if (model.Int("38") == position) for (int i = 0; i < Math.Min(to.Length, from.Length); i++) r.Set(to[i]["v1"], model.Int(from[i]["v1"]));
        }
        int index = save.Players.Add(r);
        var (ability, potential) = PlayerEdit.Calculate(save, index);
        r.Set("670", ability); r.Set("678", Math.Max(ability, potential));
        if (model is not null) { r.Set("8a4", model.Number("8a4")); r.Set("8a6", model.Number("8a6")); }
        save.Players.RemoveLastAdded();
        save.Players.Add(r);
        if (model is not null) new PlayerEdit(save, index).SetAbilities(model.Root["list25"].Items.Select(a => model.Int(a["10"])));
        return index;
    }

    public static bool CanCopy(Record model, int position) => (model.Int("38") == 0) == (position == 0);

    /// <returns>The new staff member's index. They have no team.</returns>
    public static int StaffMember(SaveGame save, string first, string last, int nation, int role, DateOnly born, int like = -1)
    {
        // During the season a league can be without a single unemployed scout. Then it's someone with a job, who leaves the job behind.
        bool Suits(Record r) => r.Int("88") == role && !r.Flag("2b8");
        int from = Template(save.Staff, r => Suits(r) && r.Int("80") == -1, born.Year, nation);
        if (from < 0) from = Template(save.Staff, r => Suits(r) && r.Int("26c") == 0, born.Year, nation);
        if (from < 0) throw new InvalidOperationException("Can't create this person: no staff member with this job was found to start from.");
        var r = save.Staff.Get(from);
        r.Set("80", -1);
        foreach (var f in new[] { "178", "2bc", "18e", "190", "26c" }) r.Set(f, 0);   // contract and salary
        r.Set("5c", save.Staff.Count);
        r.Set("2a4", save.Side.NextStaffId + save.Staff.AddedCount);
        r.Set("204", -1); r.Set("2b0", -1);   // not a former player, no photo
        r.Set("1a8", -1); r.Set("1ac", -1); r.Set("1b4", 0);   // no country or region to scout
        while (r.Root["list6"].Items.Length > 0) r.Remove(r.Root["list6"], 0);   // career
        Identity(save, r, save.Staff, first, last, nation, born);
        r.Set("6a", None);
        r.Set("1b0", r.Int("70") is >= 0 and var city && city < save.Places.Cities.Count ? save.Places.Cities[city].StateNumber : -1);   // based at home
        if (like >= 0) { var model = save.Staff.Get(like); foreach (var f in CopiedStaffFields) r.Set(f, model.Number(f)); }
        return save.Staff.Add(r);
    }

    private static void Identity(SaveGame save, Record r, DatFile file, string first, string last, int nation, DateOnly born)
    {
        if (string.IsNullOrWhiteSpace(first) || string.IsNullOrWhiteSpace(last)) throw new ArgumentException("Enter a first and a last name.");
        r.Set("18", save.Names.GetOrAdd(first.Trim(), r.Int("18")));
        r.Set("1c", save.Names.GetOrAdd(last.Trim(), r.Int("1c")));
        r.Set("20", -1);   // no nickname
        r.Set("year", born.Year); r.Set("month", born.Month); r.Set("day", born.Day);
        r.Set("74", -1);   // a tie to a team
        if (r.Int("68") == nation) return;
        // Give them the birthplace of a compatriot.
        for (int i = 0; i < file.SavedCount; i++)
            if (file.Get(i) is var c && c.Int("68") == nation && c.Int("70") > 0) { r.Set("70", c.Int("70")); break; }
        r.Set("68", nation);
    }

    /// <summary>The best record to start from: hardly any history, then the closest age, then the same nation. -1 if there is none.</summary>
    private static int Template(DatFile file, Func<Record, bool> suits, int year, int nation)
    {
        var found = Enumerable.Range(0, file.SavedCount).AsParallel().Where(i => file.Original(i).Length < 6000).Select(i => (Index: i, Rec: new Record(file.Original(i).ToArray(), file.Schema)))
            .Where(c => !c.Rec.Flag("4f") && suits(c.Rec)).Select(c => (c.Index, Size: c.Rec.Data.Length, Years: Math.Abs(c.Rec.Int("year") - year), Same: c.Rec.Int("68") == nation)).ToList();
        if (found.Count == 0) return -1;
        int small = found.Min(c => c.Size) + 100;
        return found.Where(c => c.Size <= small).OrderBy(c => c.Years).ThenBy(c => !c.Same).ThenBy(c => c.Index).First().Index;
    }

    // ---- staff jobs ----

    /// <summary>Why someone can't be hired, or null.</summary>
    public static string? CantHire(SaveGame save, int staff, int team)
    {
        var r = save.Staff.Get(staff);
        if (r.Int("80") >= 0) return "This staff member already has a job.";
        if (StaffJobs.CantAssign(save, staff, r.Int("88"), team) is { } why) return why;
        return StaffJobs.Holders(save, staff, r.Int("88"), team).Length > 0 ? "The team already has someone in this job." : null;
    }

    public static void Hire(SaveGame save, int staff, int team, int salary, int years = 2)
    {
        if (CantHire(save, staff, team) is { } why) throw new InvalidOperationException(why);
        StaffJobs.Assign(save, staff, save.Staff.Get(staff).Int("88"), team, salary, years);
    }

    /// <summary>What staff in this job usually earn in a team's league.</summary>
    public static int UsualSalary(SaveGame save, int role, int team)
    {
        int league = save.Roster.LeagueOf(team);
        var teams = Enumerable.Range(0, save.Teams.Count).Where(t => save.Roster.LeagueOf(t) == league).ToHashSet();
        var paid = Enumerable.Range(0, save.Staff.Count).Select(i => save.Staff.Get(i)).Where(r => r.Int("88") == role && teams.Contains(r.Int("80")) && r.Int("2bc") > 0).Select(r => r.Int("2bc")).Order().ToList();
        return paid.Count == 0 ? 1000 : paid[paid.Count / 2];
    }

    /// <summary>What a team pays its staff, and what the game lets it offer someone new: the budget less those salaries and this season's severance pay.</summary>
    public static (double Salaries, double Left) StaffMoney(SaveGame save, int team)
    {
        var t = save.Teams.Get(team);
        double salaries = Enumerable.Range(0, save.Staff.Count).Select(i => save.Staff.Get(i)).Where(r => r.Int("80") == team && !r.Flag("4f")).Sum(r => r.Number("2bc"));
        return (salaries, t.Number("880") - t.Number("884") - salaries);
    }

    // ---- taking it back ----

    private static readonly string[] Letters = ["928", "92c", "930"];

    /// <summary>Puts a staff member back as they were on disk, or as they were created, and frees the job they were given in the editor.</summary>
    public static void RevertStaff(SaveGame save, int staff)
    {
        int hired = save.Staff.Get(staff).Int("80");
        save.Staff.Revert(staff);
        if (hired >= 0)
        {
            var t = save.Teams.Get(hired);
            foreach (var d in StaffJobs.AllDesks) if (t.Int(d) == staff) t.Set(d, -1);
            save.Teams.Put(hired, t);
        }
        StaffJobs.RestoreDesks(save, staff);
        StaffJobs.GiveBackJobs(save, staff);
    }

    /// <summary>Puts a team back as it was on disk, together with who was dressed for its lines and who was hired.</summary>
    public static void RevertTeam(SaveGame save, int team)
    {
        foreach (int s in save.Staff.EditedIndexes.ToList())
        {
            // Whoever came to the team here goes back, and so does whoever left it or changed jobs in it.
            Record now = save.Staff.Get(s), was = new(save.Staff.Original(s).ToArray(), save.Staff.Schema);
            if ((now.Int("80") == team || was.Int("80") == team) && (now.Int("80") != was.Int("80") || now.Int("88") != was.Int("88"))) RevertStaff(save, s);
        }
        // The arena belongs to the team's page. If the team was moved to another one, both are put back.
        foreach (int a in new[] { save.Teams.Get(team).Int("888"), new Record(save.Teams.Original(team).ToArray(), save.Teams.Schema).Int("888") })
            if (a >= 0 && a < save.Arenas.Count) save.Arenas.Revert(a);
        save.Teams.Revert(team);
        if (save.Teams.Get(team).Int("824") is >= 0 and var league)
        {
            // What was changed in its league still counts for the team.
            LeagueRules.ShareCap(save, league, team);
            LeagueStructure.Place(save, league, team);
            LeagueDraft.SharePicks(save, league, team);
        }
        foreach (int p in save.Roster.PlayersOf(team).ToList())
        {
            if (!save.Players.IsEdited(p)) continue;
            var (r, was) = (save.Players.Get(p), new Record(save.Players.Original(p).ToArray(), save.Players.Schema));
            bool dressed = was.Int("80") == team && was.Flag("870");
            if (r.Flag("870") == dressed) continue;
            r.Set("870", dressed ? 1 : 0);
            save.Players.Put(p, r);
        }
    }

    /// <summary>Only the person created last can be removed, since the others are numbered after their place in the file.</summary>
    public static bool CanRemove(DatFile file, int index) => index >= file.SavedCount && index == file.Count - 1;

    public static void RemoveStaff(SaveGame save) { RevertStaff(save, save.Staff.Count - 1); save.Staff.RemoveLastAdded(); }

    public static void RemovePlayer(SaveGame save)
    {
        int player = save.Players.Count - 1;
        foreach (int i in save.Teams.EditedIndexes.ToList())
        {
            var t = save.Teams.Get(i);
            bool found = false;
            foreach (var f in Letters) if (t.Int(f) == player) { t.Set(f, -1); found = true; }
            foreach (var u in Lineup.Main.Concat(Lineup.Special).Select(u => u.List).Distinct())
                foreach (var place in t.Root[u].Items) if (t.Int(place["10"]) == player) { t.Set(place["10"], -1); found = true; }
            if (found) save.Teams.Put(i, t);
        }
        save.Players.RemoveLastAdded();
    }

    // ---- staff interest ----

    /// <summary>Staff whose reputation is this high or higher aren't interested in a team in this league.</summary>
    private static int TooGood(SaveGame save, int team) => save.Roster.LeagueOf(team) is >= 0 and var l ? save.Leagues.Get(l).Number("640") switch
    { > 0.9 => int.MaxValue, > 0.75 => 75, > 0.6 => 50, > 0.5 => 40, > 0.4 => 35, _ => 20 } : int.MaxValue;

    private static int Reputation(Record r) => (short)r.Int("16a");   // a few are slightly below zero
    public static bool StaffInterested(SaveGame save, Record r, int team) => Reputation(r) < TooGood(save, team) && !(r.Int("188") > 0 && r.Int("18e") == 0);

    /// <summary>Lowers the reputation to what the team's league can attract, and forgets earlier talks.</summary>
    public static void MakeStaffInterested(SaveGame save, int staff, int team)
    {
        var r = save.Staff.Get(staff);
        if (Reputation(r) >= TooGood(save, team)) r.Set("16a", TooGood(save, team) - 1);
        foreach (var f in new[] { "18e", "190", "188", "18c" }) r.Set(f, 0);
        save.Staff.Put(staff, r);
    }
}
