using Fhm.Core;

namespace Fhm.Editor;

/// <summary>Builds the editing form for each kind of record.</summary>
public static class Pages
{
    private static readonly (string, string)[]
        Offence = [("2c0", "Screening"), ("2c1", "Getting Open"), ("2c2", "Passing"), ("2c3", "Puckhandling"), ("2c4", "Shooting Accuracy"), ("2c5", "Shooting Range"), ("2c6", "Offensive Read")],
        Defence = [("2c7", "Checking"), ("2c8", "Faceoffs"), ("2c9", "Hitting"), ("2ca", "Positioning"), ("2cb", "Shot Blocking"), ("2cc", "Stickchecking"), ("2cd", "Defensive Read")],
        Goalie = [("2ce", "Positioning"), ("2cf", "Passing"), ("2d0", "Poke Check"), ("2d1", "Blocker"), ("2d2", "Glove"), ("2d3", "Rebound Control"), ("2d4", "Recovery"), ("2d5", "Puckhandling"), ("2d6", "Low Shots"), ("2d7", "Skating"), ("2d8", "Reflexes")],
        Physical = [("2d9", "Acceleration"), ("2da", "Agility"), ("2db", "Balance"), ("2dc", "Speed"), ("2dd", "Stamina"), ("2de", "Strength"), ("2df", "Fighting")],
        Mental = [("2e0", "Aggression"), ("2e1", "Determination"), ("2e2", "Teamplayer"), ("2e3", "Leadership"), ("2e4", "Professionalism")],
        SkaterMental = [("2e5", "Bravery"), ("2e6", "Temperament")],
        GoalieMental = [("2e8", "Mental Toughness"), ("2e7", "Goalie Stamina")],
        Hidden = [("2f9", "Development Rate"), ("2ef", "Aging"), ("2e9", "Big Games"), ("2ea", "Consistency"), ("2ec", "Adaptability"), ("2ee", "Ambition"), ("2eb", "Greed"), ("2ed", "Loyalty"),
                  ("2f0", "Sportsmanship"), ("2f1", "Pass/Shoot Tendency"), ("2f2", "Coachability"), ("2f3", "Likability"), ("2f4", "Intelligence"), ("2f5", "Controversy"), ("2f6", "Handles Failure"), ("2f7", "Handles Success"), ("2f8", "Handles Critics")],
        Injury = [("572", "General"), ("57a", "Head"), ("576", "Torso"), ("578", "Arms"), ("574", "Legs")],
        StaffManage = [("216", "Patience"), ("218", "Financial Patience"), ("21a", "Negotiating"), ("21c", "Player Management"), ("21e", "Discipline"), ("220", "Self-Preservation"), ("234", "Motivation")],
        StaffCoach = [("222", "Coaching Defencemen"), ("224", "Coaching Forwards"), ("226", "Coaching Goalies"), ("228", "Coaching Prospects"), ("22a", "Offensive Skills"), ("22c", "Defensive Skills"), ("22e", "Physical Training"), ("230", "Tactics"), ("232", "In-game Tactics")],
        StaffScout = [("238", "Evaluating Abilities"), ("23a", "Evaluating Potential"), ("236", "Trainer Skill")];

    /// <summary>Skills that count for a player's position, for the "max skills" shortcut.</summary>
    public static IEnumerable<string> SkillFields(bool goalie) =>
        (goalie ? [.. Goalie, .. Mental, .. GoalieMental] : (IEnumerable<(string, string)>)[.. Offence, .. Defence, .. Physical, .. Mental, .. SkaterMental]).Select(f => f.Item1);

    // Most player attributes go to 40, everything else to 20.
    private static Field Rating(string label, Func<double> get, Action<double> set, double max = 20) =>
        new NumberField(label, get, set, 0, max) { Slider = true };

    private static FieldGroup Group(string title, (string F, string Label)[] fields, Func<string, double> get, Action<string, double> set, double max = 20) =>
        new(title, [.. fields.Select(f => Rating(f.Label, () => get(f.F), v => set(f.F, v), max))]);

    public static List<FieldPage> Player(Lookup x, PlayerEdit p)
    {
        double Get(string f) => p.Rec.Number(f);
        FieldGroup G(string t, (string F, string)[] fields) => new(t, [.. fields.Select(f => Group(t, [f], Get, p.Set, f.F == "2f1" ? 20 : PlayerEdit.MaxAttribute).Fields[0])]);
        bool goalie = p.Rec.Int("38") == 0;
        var nations = Enumerable.Range(0, x.Save.Nations.Length).OrderBy(i => x.Save.Nations[i], StringComparer.CurrentCulture).ToList();
        List<string> nationNames = [.. nations.Select(i => x.Save.Nations[i])], optional = ["(none)", .. nationNames];
        Field Nation(string label, string f, bool none) => new ChoiceField(label, none ? optional : nationNames,
            () => nations.IndexOf(p.Rec.Int(f)) + (none ? 1 : 0), i => p.Set(f, none ? (i == 0 ? 9999 : nations[i - 1]) : nations[i]));

        var potential = new FieldGroup("Potential (0-1000)",
            Rating("Offensive", () => Get("300"), v => p.Set("300", v), 1000),
            Rating("Defensive", () => Get("2fc"), v => p.Set("2fc", v), 1000),
            Rating("Goaltending", () => Get("304"), v => p.Set("304", v), 1000));
        var skills = new FieldPage("Ratings", goalie
            ? [potential, G("Goaltending", Goalie), G("Mental", [.. GoalieMental, .. Mental, .. SkaterMental]), G("Physical", Physical), G("Offence", Offence), G("Defence", Defence)]
            : [potential, G("Offence", Offence), G("Defence", Defence), G("Physical", Physical), G("Mental", [.. Mental, .. SkaterMental]), G("Goaltending", [.. Goalie, .. GoalieMental])]);

        var positions = new FieldGroup("Positions", [.. new[] { "Goalie", "Left Defence", "Right Defence", "Left Wing", "Centre", "Right Wing" }
            .Select((n, i) => Rating(n, () => p.PositionRating(i), v => p.SetPositionRating(i, (int)v)))]);
        // Built when it's opened: the family needs the big file of retired players.
        var profile = new FieldPage("Profile", () => [
            new FieldGroup("Identity",
                new TextField("First name", () => p.FirstName, v => p.SetName(true, v)),
                new TextField("Last name", () => p.LastName, v => p.SetName(false, v)),
                Details.Nickname(() => p.Nickname, v => p.Nickname = v),
                new DateField("Date of birth", () => PlayerEdit.Birthday(p.Rec), p.SetBirthday, x.Save.Today.AddYears(-60), x.Save.Today.AddYears(-13)),
                Relations.Hometown(x, () => p.Rec.Int("70"), c => p.Set("70", c), () => p.Rec.Int("68")),
                Nation("Nationality", "68", false), Nation("2nd nationality", "6a", true), Nation("3rd nationality", "6c", true)),
            Relations.FamilyOf(x, p),
            new FieldGroup("Body and equipment",
                new NumberField("Height (inches)", () => Get("52"), v => p.Set("52", v), 48, 96),
                new NumberField("Weight (lb)", () => Get("50"), v => p.Set("50", v), 90, 400),
                new ChoiceField(goalie ? "Catches" : "Shoots", ["Right", "Left"], () => p.Rec.Int("850") - 1, i => p.Set("850", i + 1)),
                new NumberField("Jersey number", () => Get("75a"), v => p.Set("75a", v), 0, 99),
                new NumberField("Preferred number", () => Get("702"), v => p.Set("702", v), 0, 99),
                Rating("Reputation (0-100)", () => Get("638"), v => p.Set("638", v), 100)),
            Details.Health(x, p), .. Details.Suspensions(x, p) is { } banned ? new[] { banned } : [],
            .. p.IsRetired ? [] : new[] { Details.NationalTeams(p) },
            positions, PlayingRole(x, p, goalie), SpecialAbilities(p), Details.Languages(p), Details.Preferences(x, p), G("Injury proneness (lower is better)", Injury), Details.Career(x, p)]);

        return [skills, profile, new FieldPage("Personality", G("Personality and development", Hidden)), Contract(x, p)];
    }

    private static FieldGroup PlayingRole(Lookup x, PlayerEdit p, bool goalie)
    {
        var roles = Enumerable.Range(0, x.Save.Roles.Length).Where(i => PlayerEdit.IsGoalieRole(i) == goalie && x.Save.Roles[i].Display != "").OrderBy(i => x.Save.Roles[i].Display, StringComparer.Ordinal).ToList();
        return new("Player template", new ChoiceField("Template", [.. roles.Select(i => x.Save.Roles[i].Display)], () => roles.IndexOf(p.Rec.Int("5fc")), i => p.Set("5fc", roles[i])).Wide(),
            new InfoField("", () => "The kind of player the game takes them for."));
    }

    private static FieldGroup SpecialAbilities(PlayerEdit p)
    {
        var order = Enumerable.Range(0, PlayerEdit.SpecialAbilities.Length).OrderBy(i => PlayerEdit.SpecialAbilities[i], StringComparer.Ordinal).ToList();
        List<string> names = ["(none)", .. order.Select(i => PlayerEdit.SpecialAbilities[i])];
        int At(int slot) => p.Abilities is var a && slot < a.Length ? a[slot] : -1;
        return new FieldGroup("Special abilities", [.. Enumerable.Range(0, PlayerEdit.MaxAbilities).Select(slot =>
            new ChoiceField($"Ability {slot + 1}", names, () => order.IndexOf(At(slot)) + 1, i =>
            {
                int[] all = [At(0), At(1), At(2)];
                all[slot] = i == 0 ? -1 : order[i - 1];
                p.SetAbilities(all);
            }))]);
    }

    private static FieldGroup TeamPicker(Lookup x, PlayerEdit p)
    {
        var roster = x.Save.Roster;
        int team = p.Rec.Int("80"), owner = p.Rec.Int("864");
        bool free = Roster.IsFreeAgent(p);
        var fields = new List<Field> { new InfoField("", () => free ? "Free agent" : team == owner ? $"Plays for {x.Team(team)}" : $"Plays for {x.Team(team)}, under contract with {x.Team(owner)}") };
        if (roster.Blocked(p) is { } why) return new FieldGroup("Team", [.. fields, new InfoField("", () => why)]);

        if (!x.PickLeagues.Contains(x.PickedLeague)) (x.PickedLeague, x.PickedTeam) = (free ? x.PickLeagues.Min() : roster.LeagueOf(owner), -1);
        var leagues = x.PickLeagues;
        List<int> teams = [.. x.PickTeams[x.PickedLeague].OrderBy(x.Team, StringComparer.CurrentCulture)];
        bool CanGo() => x.PickedTeam >= 0 && x.PickedTeam != team;
        fields.Add(new ChoiceField("League", [.. leagues.Select(x.League)], () => Array.IndexOf(leagues, x.PickedLeague), i => (x.PickedLeague, x.PickedTeam) = (leagues[i], -1)) { Hint = "rebuild" }.Wide());
        fields.Add(new ChoiceField(free ? "Sign with" : "Move to", [.. teams.Select(x.Team)], () => teams.IndexOf(x.PickedTeam), i => x.PickedTeam = teams[i]).Wide());
        TeamStatus? After() => !CanGo() ? null : TeamStatus.After(x.Save, p.Index, q => { if (free) roster.Sign(q, x.PickedTeam); else roster.Move(q, x.PickedTeam); }, x.PickedTeam);
        fields.Add(new InfoField("", () => x.PickedTeam < 0 ? "Choose a team." : x.PickedTeam == team ? "Already plays there." : free ? "Signs for one year at the league's lowest usual salary. Change the terms after signing." :
            roster.IsAssignment(p, x.PickedTeam) ? $"Stays under contract with {x.Team(owner)}." : "The contract goes along to the new team."));
        fields.Add(new InfoField("", () => After() is { } s ? $"{x.Team(x.PickedTeam)} afterwards:\n" + Describe(s) : ""));
        fields.Add(free ? new ActionField("Sign player", () => roster.Sign(p, x.PickedTeam), CanGo) { Hint = "rebuild" }
                        : new ActionField("Move player", () => roster.Move(p, x.PickedTeam), CanGo) { Hint = "rebuild" });
        return new FieldGroup("Team", [.. fields]);
    }

    private static string Describe(TeamStatus s) => string.Join("\n", s.Checks.Select(c => (c.Broken ? "⚠ " : "• ") + c.Text));

    private static FieldGroup Rules(Lookup x, int team) =>
        new("League rules", new InfoField("", () => TeamStatus.Of(x.Save, team) is { } s ? $"{x.Team(team)}:\n{Describe(s)}" : "This team's league has no rules in the save."));

    private static FieldGroup Release(Lookup x, PlayerEdit p)
    {
        var roster = x.Save.Roster;
        int[] cost = roster.BuyoutCost(p);
        string club = x.Team(p.Rec.Int("864"));
        bool May() => !Roster.IsFreeAgent(p) && roster.Blocked(p) is null;
        var fields = new List<Field> { new InfoField("", () => $"Ends the contract with {club} and makes the player a free agent.") };
        if (cost.Length > 0)
        {
            fields.Add(new InfoField("", () => $"With a buyout, {club} pays {cost[0]:N0} a year for {cost.Length} seasons, and it counts against the cap."));
            fields.Add(new ActionField("Release with buyout", () => roster.Release(p, true), May) { Hint = "rebuild" });
        }
        fields.Add(new ActionField(cost.Length > 0 ? "Release for free" : "Release player", () => roster.Release(p, false), May) { Hint = "rebuild" });
        return new FieldGroup("Release", [.. fields]);
    }

    private static FieldGroup? Interest(Lookup x, PlayerEdit p)
    {
        int mine = x.MyTeam;
        if (mine < 0 || p.Rec.Int("864") == mine || p.Rec.Flag("4f")) return null;
        bool Open() => x.Save.Roster.IsInterested(p, mine);
        return new FieldGroup("Interest in your team",
            new InfoField("", () => x.Save.Roster.WhyNotInterested(p, mine) is { } why
                ? $"May turn {x.Team(mine)} down: {why}." : $"Would talk to {x.Team(mine)}. Make your offer soon after loading the league: the game may think again when the player's skills develop."),
            new ActionField($"Make interested in {x.Team(mine)}", () => x.Save.Roster.MakeInterested(p, mine), () => !Open()));
    }

    private static FieldPage Contract(Lookup x, PlayerEdit p) => new("Team and contract", () => ContractGroups(x, p));
    private static List<FieldGroup> ContractGroups(Lookup x, PlayerEdit p)
    {
        var interest = Interest(x, p);
        var rights = Details.Rights(x, p);
        if (p.Contract is null) return [.. new[] { TeamPicker(x, p), interest, rights }.OfType<FieldGroup>()];
        Record R() => p.Rec;
        int current = R().Int(p.Contract!["6a"]);
        int Years() { int n = 0; var s = PlayerEdit.SalarySlots(p.Contract!); while (current + n < s.Length / 2 && R().Int(s[(current + n) * 2]["v1"]) != -1) n++; return n; }
        Val Slot(int year, bool minor = false) => PlayerEdit.SalarySlots(p.Contract!)[(current + year) * 2 + (minor ? 1 : 0)]["v1"];
        int max = Math.Min(8, PlayerEdit.SalarySlots(p.Contract!).Length / 2 - current), have = Math.Min(max, Years());
        void SetYears(int n)
        {
            for (int y = Math.Min(n, Years()); y < max; y++)
            {
                bool keep = y < n;
                double major = keep ? R().Number(Slot(y - 1)) : -1, minor = keep ? R().Number(Slot(y - 1, true)) : -1;
                p.Set(Slot(y), major); p.Set(Slot(y, true), minor);
            }
        }
        const double top = 200_000_000;
        var terms = new List<Field>
        {
            new ChoiceField("Years left", [.. Enumerable.Range(1, max).Select(i => i.ToString())], () => Years() - 1, i => SetYears(i + 1)) { Hint = "rebuild" },
            new NumberField("Cap hit", () => R().Number(p.Contract!["20"]), v => p.Set(p.Contract!["20"], v), 0, top) { Money = true },
            new CheckField("No-trade clause", () => R().Int(p.Contract!["1c"]) != 0, v => p.Set(p.Contract!["1c"], v ? 1 : 0)),
            new CheckField("No-movement clause", () => R().Int(p.Contract!["1d"]) != 0, v => p.Set(p.Contract!["1d"], v ? 1 : 0)),
        };
        if (p.CanBeEntryLevel) terms.Add(new CheckField("Entry-level contract", () => p.IsEntryLevel, v => p.IsEntryLevel = v));
        Field[] Salaries(bool minor) => [.. Enumerable.Range(0, have).Where(y => !minor || R().Int(Slot(y, true)) != -1).Select(y =>
            new NumberField(y == 0 ? "Current year" : $"Year {y + 1}", () => R().Number(Slot(y, minor)), v => p.Set(Slot(y, minor), v), 0, top) { Money = true })];
        var groups = new List<FieldGroup> { TeamPicker(x, p), new("Contract", [.. terms]), new("Salary (USD)", Salaries(false)) };
        if (Salaries(true) is { Length: > 0 } m) groups.Add(new("Minor-league salary (USD)", m));
        groups.Insert(1, Rules(x, p.Rec.Int("864")));
        if (p.Rec.Int("80") != p.Rec.Int("864")) groups.Insert(2, Rules(x, p.Rec.Int("80")));
        groups.Add(Release(x, p));
        if (interest is not null) groups.Add(interest);
        if (rights is not null) groups.Add(rights);
        return groups;
    }

    public static List<FieldPage> Team(Lookup x, int index)
    {
        var save = x.Save;
        var r = save.Teams.Get(index);
        void Set(string f, double v) { r.Set(f, v); save.Teams.Put(index, r); }
        Field Text(string label, string f, int max = 40) => new TextField(label, () => r.Text(f) ?? "", v => { r.SetText(f, v); save.Teams.Put(index, r); }, max);
        Field Choice(string label, string f, int first, params string[] o) => new ChoiceField(label, o, () => r.Int(f) - first, i => Set(f, i + first));
        const double top = 2_000_000_000;
        var team = new FieldPage("Team",
            new FieldGroup("Identity", Text("City / place", "str3"), Text("Nickname", "str4"), Text("Abbreviation", "str5", 4),
                new CheckField("Nickname in front of the city", () => r.Flag("820"), v => Set("820", v ? 1 : 0)), new CheckField("Always show the nickname only", () => r.Flag("482"), v => Set("482", v ? 1 : 0))),
            new FieldGroup("Market and fans",
                Choice("Market size", "870", 0, "Very Small", "Small", "Average", "Big", "Very Big", "Huge"),
                Choice("Fan loyalty", "872", 0, "Disloyal", "Normal", "Loyal", "Very Loyal", "Fanatic")),
            new FieldGroup("Media",
                Choice("Media coverage", "758", 1, "Nearly nonexistent", "Minimal", "Light", "Below-Average", "Average", "Above-Average", "Heavy", "Intense", "Intrusive"),
                Choice("Media attitude", "759", 1, "Cheerleader", "Positive", "Neutral", "Negative", "Antagonistic"),
                Choice("Relationship with GM", "75a", 1, "Open Warfare", "Harshly Critical", "Critical", "Suspicious", "Neutral", "Good", "Very Good", "Excellent", "Outstanding")),
            Rules(x, index));

        NumberField Money(string label, string f, double min = 0) => new(label, () => r.Number(f), v => Set(f, v), Math.Min(min, r.Number(f)), top) { Money = true };
        string[] level = ["Very low", "Low", "Normal", "High", "Very high"];
        var finances = new FieldPage("Finances", () =>
        {
            var booked = save.Roster.Unbooked(index);
            double payroll = TeamStatus.Of(save, index)?.Payroll ?? 0;
            double salaries = NewPeople.StaffMoney(save, index).Salaries;
            double StaffLeft() => r.Number("880") - r.Number("884") - salaries;
            var seasons = r.Root["list27"].Items;
            var buyouts = Enumerable.Range(0, Math.Min(6, seasons.Length)).Select(i => (Field)new NumberField(i == 0 ? "This season" : i == 1 ? "Next season" : $"In {i} seasons",
                () => r.Number(seasons[i]["10"]), v => { r.Set(seasons[i]["10"], v); save.Teams.Put(index, r); }, 0, top) { Money = true });
            var money = new List<Field>
            {
                Money("Salary budget", "874"), Money("Transfer budget", "688", -top),
                new InfoField("", () => $"Salaries this season: {payroll:N0}. The game works out what's left for free agents and extensions from the salary budget, this season's transfers and the salaries, so raise the salary budget to get more."),
            };
            if (booked != (0, 0, 0)) money.Add(new InfoField("", () => $"Added when you save: fees received {booked.Income:N0}, fees paid {booked.Expense:N0}, buyouts {booked.Buyouts:N0} a season."));
            return
            [
                new FieldGroup("Points to spend",
                    new NumberField("Starting points", () => r.Number("680"), v => Set("680", v), Math.Min(0, r.Number("680")), 100_000) { Money = true, Decimals = 2 },
                    new InfoField("", () => "What the finance screen calls Starting Points. You spend them there on the 1 July annual budget (arena, player development, marketing and so on) and on the monthly expenses. The game works them out again when a new season's budget starts, so set them after that and before you allocate them.")),
                new FieldGroup("Budgets (USD)", [.. money]),
                new FieldGroup("Staff (USD)", Money("Staff budget", "880"), Money("Severance paid", "884"),
                    new InfoField("", () => $"Left for hiring: {StaffLeft():N0}. This is the budget less staff salaries ({salaries:N0}) and severance."),
                    new InfoField("", () => StaffLeft() <= 0 ? "The team can't afford to hire anyone. Raise the budget or lower the severance." : "Severance is what fired staff have cost this season, so a higher number leaves less for hiring. The game sets it to 0 each season.")),
                new FieldGroup("Transfers this season (USD)", Money("Income", "878"), Money("Spending", "87c")),
                new FieldGroup("Annual budget (1 July)",
                    Choice("Wage budget", "6a4", 0, level), Choice("Transfer budget", "6a5", 0, level),
                    Choice("Player development", "6a6", 0, level),
                    Choice("Marketing", "6a7", 0, "None", "Minimal", "Normal", "Heavy", "Very heavy"),
                    Choice("Arena quality", "694", 0, "No maintenance (declines)", "May decline", "Stays the same", "Improves"),
                    Choice("Ticket prices", "695", 0, "Much lower", "Lower", "No change", "Higher", "Much higher")),
                new FieldGroup("Monthly expenses",
                    Choice("Scouting support", "68c", 0, "Level 0", "Level 1", "Level 2", "Level 3", "Level 4", "Level 5"),
                    Choice("Team morale", "68d", 0, "Level 0", "Level 1", "Level 2", "Level 3", "Level 4", "Level 5"),
                    Choice("Promotions", "68e", 0, "5% fewer fans", "No change", "3% more fans", "6% more fans", "9% more fans", "12% more fans"),
                    new InfoField("", () => "These choices cost points each month in the game. Changing them here costs nothing now.")),
                new FieldGroup("Other income (USD)", Money("Local TV deal", "4c0"),
                    new NumberField("Ticket price", () => r.Number("300"), v => Set("300", v), 0, 10_000) { Money = true, Decimals = 2 }),
                new FieldGroup("Buyouts and retained salary (USD)", [.. buyouts, new InfoField("", () => "Counts against the salary cap.")]),
            ];
        });
        return [team, Details.ColoursAndHistory(x, index, r), Details.Arena(x, index, r), finances, new FieldPage("Lines", () => Lines(x, index, r, false)), new FieldPage("Special teams", () => Lines(x, index, r, true)), new FieldPage("Tactics", () => TacticsPage(x, index, r))];
    }

    private static List<FieldGroup> Lines(Lookup x, int team, Record r, bool special)
    {
        var lines = new Lineup(x.Save, team, r);
        string Label(PlayerEdit p) => $"{p.FirstName} {p.LastName} ({(p.Rec.Int("38") is >= 0 and var k ? PlayerEdit.Positions[k] : "?")}, {p.Rec.Number("670"):0.0})";
        var groups = new List<FieldGroup>();
        var available = lines.Available();
        (List<int> Ids, List<string> Names) Options(Func<PlayerEdit, bool> suits, IEnumerable<int> now)
        {
            var ids = available.Where(suits).OrderBy(p => (p.Rec.Int("38") + 3) % 6).ThenByDescending(p => p.Rec.Number("670")).Select(p => p.Index).ToList();
            ids.AddRange(now.Where(p => p >= 0 && !ids.Contains(p)).Distinct());   // someone who can't play any more, but is still in the lines
            return ([-1, .. ids], ["(empty)", .. ids.Select(i => Label(new PlayerEdit(x.Save, i)))]);
        }
        IEnumerable<int> In(LineUnit u) => Enumerable.Range(0, u.Spots.Length).Select(i => lines[u, i]);
        FieldGroup Unit(LineUnit u, (List<int> Ids, List<string> Names) o) => new(char.ToUpper(u.Title[0]) + u.Title[1..], [.. Enumerable.Range(0, u.Spots.Length).Select(i =>
            new ChoiceField(u.Label(i), o.Names, () => o.Ids.IndexOf(lines[u, i]), n => lines.Set(u, i, o.Ids[n])).Wide())]);

        bool mine = x.Save.ManagedTeams.Contains(team);
        string note = mine ? "" : " The game builds the lines of computer-managed teams again before their games, so changes here may not last.";
        if (!special)
        {
            var goalies = Options(p => p.Rec.Int("38") == 0, Lineup.Main.Where(u => u.List == "list19").SelectMany(In));
            var skaters = Options(p => p.Rec.Int("38") > 0, Lineup.Main.Where(u => u.List != "list19").SelectMany(In));
            groups.Add(new("Lines",
                new InfoField("", () => lines.Summary() + note),
                new ActionField("Fill empty places", lines.Fill, () => true), new ActionField("Clear all lines", lines.Clear, () => lines.Dressed().Count > 0)));
            groups.AddRange(Lineup.Main.Select(u => Unit(u, u.List == "list19" ? goalies : skaters)));
            var everyone = x.Save.Roster.PlayersOf(team).Select(i => new PlayerEdit(x.Save, i)).OrderByDescending(p => p.Rec.Int("2e3")).ToList();
            var letters = everyone.Select(p => p.Index).Concat(new[] { "928", "92c", "930" }.Select(f => r.Int(f))).Where(i => i >= 0).Distinct().ToList();
            List<string> names = ["(none)", .. letters.Select(i => Label(new PlayerEdit(x.Save, i)))];
            Field Letter(string label, string f) => new ChoiceField(label, names, () => r.Int(f) < 0 ? 0 : letters.IndexOf(r.Int(f)) + 1, n =>
            {
                int player = n == 0 ? -1 : letters[n - 1];
                foreach (var other in new[] { "928", "92c", "930" }) if (other != f && player >= 0 && r.Int(other) == player) r.Set(other, r.Int(f));
                r.Set(f, player); x.Save.Teams.Put(team, r);
            }).Wide();
            groups.Insert(1, new("Captains", Letter("Captain", "928"), Letter("Alternate", "92c"), Letter("Alternate", "930")));
            return groups;
        }
        var dressed = lines.Dressed();
        if (dressed.Count == 0) return [new("Special teams", new InfoField("", () => "Set the 5-on-5 lines first. Only players in those lines can play on special teams."))];
        var dressedOptions = Options(p => p.Rec.Int("38") > 0 && dressed.Contains(p.Index), Lineup.Special.SelectMany(In));
        groups.Add(new("Special teams", new InfoField("", () => "Only players in the 5-on-5 lines can be picked." + note), new ActionField("Fill empty places", lines.Fill, () => true)));
        groups.AddRange(Lineup.Special.Select(u => Unit(u, dressedOptions)));
        return groups;
    }

    private static List<FieldGroup> TacticsPage(Lookup x, int team, Record r)
    {
        var t = new Tactics(x.Save, team, r);
        if (!t.Exists || x.Save.TacticNames.Length == 0) return [new("Tactics", new InfoField("", () => "This team has no tactics in the save."))];
        string[] speeds = ["Very fast", "Fast", "Normal", "Slow", "Very slow"], nth = ["1st", "2nd", "3rd", "4th"], strength = ["Very low", "Low", "Medium", "High", "Very high"];
        Field Speed(string label, string f, int[] values) => new ChoiceField(label, speeds, () => Array.IndexOf(values, t.Get(f)), i => t.Set(f, values[i]));
        Field Pick(Tactics.Block b, int kind)
        {
            var options = x.Save.TacticNames.Where(n => n.Kind == kind).ToList();
            return new ChoiceField(Tactics.Kinds[kind], [.. options.Select(o => o.Name)], () => options.FindIndex(o => o.Id == t.Choice(b, kind)), i => t.SetChoice(b, kind, options[i].Id));
        }
        FieldGroup Order(string title, int first, string what, string help) => new(title, [new InfoField("", () => help), .. Enumerable.Range(0, 4).Select(i =>
            new ChoiceField($"{nth[i]} line", [.. nth.Select(n => n + " " + what)], () => t.Get((first + 2 * i).ToString("x")) - 1, v => t.Set((first + 2 * i).ToString("x"), v + 1)))]);
        var all = Tactics.WholeTeam;
        var unit = Tactics.Units[x.PickedUnit];
        var own = new List<Field>
        {
            new ChoiceField("Unit", [.. Tactics.Units.Select(u => u.Title)], () => x.PickedUnit, i => x.PickedUnit = i) { Hint = "rebuild" }.Wide(),
            new CheckField("Own settings for this unit", () => t.HasOwn(unit), v => t.SetOwn(unit, v)) { Hint = "rebuild" },
        };
        if (t.HasOwn(unit))
        {
            own.AddRange(Enumerable.Range(0, 12).Where(k => unit.Group == (k < 6 ? 0 : k < 9 ? 1 : 2)).Select(k => Pick(unit, k)));
            own.AddRange(Enumerable.Range(0, 8).Select(k => new ChoiceField(Tactics.Tendencies[k], ["As the team", .. strength], () => t.UsesTendency(unit, k) ? t.Tendency(unit, k) + 1 : 0, i =>
            {
                t.SetUsesTendency(unit, k, i > 0);
                if (i > 0) t.SetTendency(unit, k, i - 1);
            })));
        }
        else own.Add(new InfoField("", () => "Plays the team's tactics."));
        return
        [
            new("Even strength", [.. Enumerable.Range(0, 6).Select(k => Pick(all, k))]),
            new("Power play", [.. Enumerable.Range(6, 3).Select(k => Pick(all, k))]),
            new("Penalty kill", [.. Enumerable.Range(9, 3).Select(k => Pick(all, k))]),
            new("Style of play (0-4)", [.. Enumerable.Range(0, 8).Select(k => Rating(Tactics.Tendencies[k], () => t.Tendency(all, k), v => t.SetTendency(all, k, (int)v), 4))]),
            new("Unit tactics", [.. own]),
            new("Goalies", Speed("Pull, down by 1", "a", Tactics.PullDownOne), Speed("Pull, down by 2", "c", Tactics.PullDownTwo), Speed("Switch goalie", "v4", Tactics.GoalieSwitch)),
            Order("Offensive zone face-offs", 0xe, "choice", "Which line goes first."),
            Order("Defensive zone face-offs", 0x16, "choice", "Which line goes first."),
            Order("Line matching", 0x1e, "line", "Which opposing line each of your lines plays against."),
        ];
    }

    public static List<FieldPage> Offer(Lookup x, OfferRow row)
    {
        string A = x.Team(row.Offer.TeamA), B = x.Team(row.Offer.TeamB);
        string Gives(bool a)
        {
            var (players, rights) = row.Offer.From(a);
            var parts = players.Select(x.PlayerName).Concat(rights.Select(i => $"rights to {x.PlayerName(i)}")).ToList();
            return $"{(a ? A : B)} gives: {(parts.Count == 0 ? "no players" : string.Join(", ", parts))}.";
        }
        bool Can() => row.Offer.Blocked() is null;
        const double top = 2_000_000_000;
        var fields = new List<Field>
        {
            new InfoField("", () => $"{A} made this offer to {B}{(row.Offer.Date is { } d ? $" on {d:d MMMM yyyy}" : "")}. {row.Offer.Status}."),
            new InfoField("", () => Gives(true)), new InfoField("", () => Gives(false)),
        };
        if (row.Offer.HasPicks) fields.Add(new InfoField("", () => "Draft picks are also part of this offer."));
        if (row.Offer.IsOpen)
        {
            fields.Add(new NumberField($"{A} pays", () => row.Offer.FeeA, v => row.Offer.FeeA = v, 0, top) { Money = true });
            if (row.Offer.IsTrade) fields.Add(new NumberField($"{B} pays", () => row.Offer.FeeB, v => row.Offer.FeeB = v, 0, top) { Money = true });
        }
        else fields.Add(new InfoField("", () => $"{A} pays {row.Offer.FeeA:N0}. {B} pays {row.Offer.FeeB:N0}."));
        var decide = new List<Field>
        {
            new InfoField("", () => row.Offer.Blocked() ?? "Accepting completes the deal at once: the players change teams and the money is paid when you save."),
            new ActionField("Accept offer", () => row.Offer.Accept(), Can) { Hint = "rebuild" },
            new ActionField("Decline offer", () => row.Offer.Decline(), () => row.Offer.IsOpen) { Hint = "rebuild" },
        };
        return [new FieldPage(row.Kind + " offer", new FieldGroup("Offer", [.. fields]), new FieldGroup("Decide", [.. decide]), Rules(x, row.Offer.TeamA), Rules(x, row.Offer.TeamB))];
    }

    public static List<FieldPage> Talk(Lookup x, TalkRow row)
    {
        var talk = row.Talk;
        if (talk.Contract is null) return [new FieldPage("Contract offer", new FieldGroup("Offer", new InfoField("", () => row.Status == "Signed" ? $"{row.Name} signed with {row.From}. Find the player on the Players tab to change the terms." : "The offer was withdrawn.")))];
        double salary = talk.Salary(), years = Math.Max(1, talk.Years);
        return [new FieldPage("Contract offer",
            new FieldGroup("Offer",
                new InfoField("", () => $"{row.From} offers {row.Name} {talk.Salary():N0} a year{(talk.Years > 1 ? $" for {talk.Years} years" : "")}. The player asks for {talk.Asked:N0}."),
                new NumberField("Salary", () => salary, v => salary = v, 0, 200_000_000) { Money = true },
                new NumberField("Years", () => years, v => years = v, 1, 8),
                new ActionField("Player accepts", () => row.Talk.Accept((int)salary, (int)years), () => row.Status == "Open") { Hint = "rebuild" },
                new ActionField("Withdraw offer", () => row.Talk.Withdraw(), () => row.Status == "Open") { Hint = "rebuild" }),
            Rules(x, talk.Team))];
    }

    public static List<FieldPage> Staff(Lookup x, int index)
    {
        var save = x.Save;
        var r = save.Staff.Get(index);
        void Set(string f, double v) { r.Set(f, v); save.Staff.Put(index, r); }
        FieldGroup G(string t, (string, string)[] f) => Group(t, [.. f.Where(q => r.Int(q.Item1) <= 100)], f => r.Number(f), Set);
        void Name(string f, string v) => Set(f, save.Names.GetOrAdd(v, r.Int(f)));
        var identity = new List<Field>
        {
            new TextField("First name", () => save.Names[r.Int("18")], v => Name("18", v)),
            new TextField("Last name", () => save.Names[r.Int("1c")], v => Name("1c", v)),
            Details.Nickname(() => save.Nickname(r), v => { save.SetNickname(r, v); save.Staff.Put(index, r); }),
            new DateField("Date of birth", () => PlayerEdit.Birthday(r), d => { r.Set("year", d.Year); r.Set("month", d.Month); Set("day", d.Day); }, save.Today.AddYears(-100), save.Today.AddYears(-18)),
        };
        identity.Add(Relations.Hometown(x, () => r.Int("70"), c => Set("70", c), () => r.Int("68")));
        identity.AddRange(Details.StaffIdentity(x, r, Set));
        if (r.Int("16a") <= 100) identity.Add(Rating("Reputation (0-100)", () => r.Number("16a"), v => Set("16a", v), 100));
        if (r.Int("2bc") > 0) identity.Add(new NumberField("Salary (USD)", () => r.Number("2bc"), v => Set("2bc", v), 0, 200_000_000) { Money = true });
        var groups = new List<FieldGroup> { new("Identity", [.. identity]), Details.Style(x, r, Set), G("Coaching", StaffCoach), G("Management", StaffManage), G("Scouting and training", StaffScout) };
        if (x.MyTeam is >= 0 and var mine && r.Int("80") != mine && !r.Flag("4f"))
        {
            bool Open() => NewPeople.StaffInterested(save, r, mine);
            groups.Insert(1, new("Interest in your team",
                new InfoField("", () => Open() ? $"Would consider {x.Team(mine)}." : $"Thinks {x.Team(mine)} is beneath them. The game decides that from reputation, so the button lowers their reputation to what the league can attract. Their skills stay."),
                new ActionField($"Make interested in {x.Team(mine)}", () => NewPeople.MakeStaffInterested(save, index, mine), () => !Open()) { Hint = "rebuild" }));
        }
        if (Details.Job(x, index, r) is { } job) groups.Insert(1, job);
        if (Details.StaffCareer(x, index, r) is { } career) groups.Add(career);
        return [new FieldPage("Staff member", [.. groups])];
    }

    public static List<FieldPage> League(Lookup x, LeagueRow row, bool experimental)
    {
        var save = x.Save;
        var r = save.Leagues.Get(row.Index);
        Field Text(string label, string f) => new TextField(label, () => r.Text(f) ?? "", v => { r.SetText(f, v); save.Leagues.Put(row.Index, r); }, 60);
        var groups = new List<FieldGroup> { new("Names", Text("League name", "str1"), Text("Abbreviation", "str2"), Text("Trophy", "str3")) };
        if (row.RulesIndex < 0) { groups.Add(new("Rules", new InfoField("", () => "The rules of this league can't be edited."))); return [new FieldPage("League", [.. groups])]; }

        var rules = new LeagueRules(save, row.Index, r);
        NumberField Number(string label, string f, int min, int max) => new(label, () => rules[f], v => rules[f] = v, min, max);
        CheckField Check(string label, string f) => new(label, () => rules.Is(f), v => rules.Turn(f, v));
        NumberField Style(string label, Func<double> get, Action<double> set, double min, double max) => new(label, () => Math.Round(get(), 2), set, min, max) { Decimals = 2 };
        FieldGroup Note(string more) => new("Good to know", new InfoField("", () => "The game itself lets you change these only on 1 July, between two seasons, and that is the safest time to do it here too. " + more));

        if (rules.HasStyle)
            groups.Add(new("Style of play and media",
                Style("Goals per game", () => rules.Goals, v => rules.Goals = v, 1, 20),
                Style("Assists per goal", () => rules.Assists, v => rules.Assists = v, 0, 99),
                Style("Penalties per game", () => rules.Penalties, v => rules.Penalties = v, 0, 20),
                Style("Fights per game", () => rules.Fights, v => rules.Fights = v, 0, 10),
                new NumberField("Trade frequency", () => rules.Setting("f4"), v => rules.Set("f4", v), 0, 100) { Slider = true },
                new NumberField("National TV deal", () => rules.Setting("2a8"), v => rules.Set("2a8", v), 0, 999_999_999) { Money = true }));
        List<Field> cap = rules.HasCap
            ? [new NumberField("Salary cap", () => rules.Cap, v => rules.Cap = v, rules.SmallestCap, 2_000_000_000) { Money = true },
               new NumberField("Salary floor", () => rules.Floor, v => rules.Floor = v, 0, 2_000_000_000) { Money = true }]
            : [new InfoField("", () => "This league has no salary cap.")];
        if (experimental && r.Flag("60c"))
        {
            cap.Insert(0, new CheckField("Salary cap in use", () => rules.HasCap, rules.TurnCap) { Hint = "rebuild" });
            cap.Add(new InfoField("", () => "⚠ Experimental: turning the cap on or off can break your save on any other day than 1 July. A new cap starts from what the most expensive team pays now."));
        }
        groups.Add(new(rules.HasCap ? "Salary cap (USD)" : "Salary cap", [.. cap]));

        var roster = new List<FieldGroup>
        {
            Note("Teams that go over a tighter limit have to get under it themselves; the editor tells you about them when you save. 99 means no limit."),
            new("Roster",
                Number("Active roster", "1fa", rules.SmallestRoster, 99), Number("Most contracts", "1fc", 35, 99), Number("Protected list", "202", 35, 999),
                new NumberField("Foreign players", () => rules.ForeignPlayers, v => rules.ForeignPlayers = (int)v, 0, 99), Number("In foreign teams", "v8", 0, 99),
                Number("Injured reserve days", "20c", 5, 14)),
            new("Age and experience",
                Number("Youngest age", "244", 0, 99), Number("Oldest age", "240", 0, 99), Number("Overage players", "c", 0, 99),
                Number("Veterans", "2c", 0, 99), Number("Veteran after games", "2e", 0, 999), Style("In leagues rated over", () => rules["30"], v => rules["30"] = v, 0, 1)),
        };
        var (first, last) = rules.Season;
        List<Field> moves = [Check("Trades", "20"), new CheckField("Trade deadline", () => rules.HasTradeDeadline, v => rules.HasTradeDeadline = v) { Hint = "rebuild" }];
        if (rules.HasTradeDeadline) moves.Add(new DateField("Last trading day", () => rules.TradeDeadline, d => rules.TradeDeadline = d, first, last));
        moves.AddRange([Check("Transfers", "22"), Check("Transfers inside the league", "21"), new CheckField("Transfer deadline", () => rules.HasTransferDeadline, v => rules.HasTransferDeadline = v) { Hint = "rebuild" }]);
        if (rules.HasTransferDeadline) moves.Add(new DateField("Last transfer day", () => rules.TransferDeadline, d => rules.TransferDeadline = d, first, last));
        if (rules.Is("1b2")) moves.AddRange([Check("Waivers", "211"), Number("Waiver days", "1a4", 0, 99)]);
        roster.Add(new("Trades and transfers", [.. moves]));
        List<Field> contracts = [Check("Free agents", "182"), Check("Restricted free agents", "183"), Check("Buyouts during the season", "38"), new CheckField("Entry-level contracts", () => rules.Is("15c"), v => rules.Turn("15c", v)) { Hint = "rebuild" }];
        if (rules.Is("15c")) contracts.Add(new NumberField("Entry-level limit", () => Math.Max(0, rules["160"]), v => rules["160"] = v, 0, 100_000_000) { Money = true });
        roster.Add(new("Contracts", [.. contracts]));
        if (LeagueRules.Compensation.Any(f => rules.Setting(f) > 0))
            roster.Add(new("RFA compensation (USD)", [.. LeagueRules.Compensation.Select((f, i) => new NumberField($"Salary step {i + 1}", () => rules.Setting(f), v => rules.Set(f, v), 0, 100_000_000) { Money = true })]));

        return
        [
            new FieldPage("League", [.. groups]),
            new FieldPage("Roster rules", [.. roster]),
            new FieldPage("Game rules",
            [
                Note("New points may not match the games that have already been played this season."),
                new("Points", Number("Win", "1c8", 1, 3), Number("Overtime win", "1cc", 1, 3), Number("Shootout win", "1d0", 1, 3),
                    Number("Overtime loss", "1d4", 0, 3), Number("Shootout loss", "1d8", 0, 3), Number("Tie", "1dc", 0, 3)),
                new("Regular season", Number("Minutes in a period", "1c6", 5, 20), Number("Skaters in overtime", "1be", 3, 5), Number("Minutes of overtime", "1c0", 0, 20),
                    Number("Shootout rounds", "1c2", 0, 5), Check("Overtime ends with a goal", "1c4"), Check("Games can end in a tie after overtime", "v6"), Number("Fights before a ban", "v9", 0, 30)),
                new("Playoffs", Number("Skaters in overtime", "1e0", 3, 5), Number("Minutes of overtime", "1e2", 5, 20)),
            ]),
            .. experimental ? Experimental.Pages(x, row, rules) : [],
        ];
    }
}
