using System.Windows;
using Fhm.Core;

namespace Fhm.Editor;

/// <summary>The groups with less common details of players, staff and teams.</summary>
public static class Details
{
    private static Window Owner => Application.Current.MainWindow;
    private static bool Sure(string title, string text) => MessageBox.Show(Owner, text, title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpper(s[0]) + s[1..];

    /// <summary>A button that opens the list of teams. The current team's name is on it.</summary>
    private static Field TeamPick(Lookup x, string label, Func<int> get, Action<int> set, string none = "(none)", int league = -1, int except = -1, bool rebuild = false) =>
        new PickField(label, () => x.Team(get()) is { Length: > 0 } n ? n : none, () =>
        {
            int near = league >= 0 ? league : get() is >= 0 and var now ? x.TeamLeague[now] : x.MyTeam >= 0 ? x.TeamLeague[x.MyTeam] : -1;
            var items = Enumerable.Range(0, x.TeamNames.Length).Where(t => t != except && (league >= 0 ? x.TeamLeague[t] == league : x.TeamLeague[t] >= 0))
                .Select(t => new PickItem(t, x.Team(t), x.TeamsLeague(t), x.TeamLeague[t] == near ? 1 : 0)).ToList();
            var d = new PickDialog(label, league >= 0 ? $"Choose a team in {x.League(league)}." : "Type a team, a city or a league.", items, "", get() >= 0 ? ["No team"] : []) { Owner = Owner };
            if (d.ShowDialog() == true) set(d.Extra == 0 ? -1 : d.Picked!.Id);
        }) { Hint = rebuild ? "rebuild" : null };

    // ---- players ----

    public static Field Nickname(Func<string> get, Action<string> set) => new TextField("Nickname", get, set, 30) { Optional = true };

    public static FieldGroup Preferences(Lookup x, PlayerEdit p)
    {
        string[] future = ["College", "Junior", "Europe"];
        return new("Preferences",
            TeamPick(x, "Favourite", () => p.Rec.Int("74"), t => p.Set("74", t)), TeamPick(x, "Dislikes", () => p.Rec.Int("7c"), t => p.Set("7c", t)),
            new ChoiceField("Junior preference", future, () => p.Rec.Int("5dc") - 1, i => p.Set("5dc", i + 1)),
            new InfoField("", () => "Where a young player wants to develop. It no longer matters for grown-up players."));
    }

    public static FieldGroup Languages(PlayerEdit p)
    {
        var known = p.Languages.OrderByDescending(l => l.Level).Select(l => l.Language).ToList();
        string Name(int l) => l < PlayerEdit.LanguageNames.Length ? PlayerEdit.LanguageNames[l] : $"Language {l}";
        int Level(int l) => p.Languages.FirstOrDefault(k => k.Language == l).Level;
        var fields = known.Select(l => (Field)new NumberField(Name(l), () => Level(l), v => p.SetLanguage(l, (int)v), 0, PlayerEdit.NativeLevel) { Slider = true }).ToList();
        var others = Enumerable.Range(0, PlayerEdit.LanguageNames.Length).Where(l => !known.Contains(l)).OrderBy(Name, StringComparer.CurrentCulture).ToList();
        fields.Add(new ChoiceField("Add", [.. others.Select(Name)], () => -1, i => p.SetLanguage(others[i], 100)) { Hint = "rebuild" });
        fields.Add(new InfoField("", () => $"{PlayerEdit.NativeLevel} is a native speaker. Set a language to 0 to remove it."));
        return new("Languages", [.. fields]);
    }

    public static FieldGroup Health(Lookup x, PlayerEdit p)
    {
        // Some injuries have the same name but aren't the same.
        var order = x.Save.Injuries.OrderBy(i => i.Value, StringComparer.CurrentCulture).ThenBy(i => i.Key).Select(i => i.Key).ToList();
        List<string> names = ["(healthy)", .. order.Select(i => Capital(x.Save.Injuries[i]))];
        var fields = new List<Field>
        {
            new ChoiceField("Injury", names, () => p.IsInjured ? order.IndexOf(p.Rec.Int("874")) + 1 is > 0 and var i ? i : -1 : 0, i =>
            {
                if (i == 0) p.Heal(); else p.Injure(order[i - 1], p.IsInjured ? p.InjuredOn : x.Save.Today, p.IsInjured ? Math.Max(1, p.Rec.Int("878")) : 14);
            }) { Hint = "rebuild" }.Wide(),
        };
        if (p.IsInjured)
        {
            fields.Add(new NumberField("Days left", () => p.Rec.Number("878"), v => p.Set("878", v), 1, PlayerEdit.MaxInjury));
            fields.Add(new DateField("Injured on", () => p.InjuredOn, d => p.Injure(p.Rec.Int("874"), d, Math.Max(1, p.Rec.Int("878"))), x.Save.Today.AddYears(-3), x.Save.Today));
            if (p.Rec.Int("86c") == 1) fields.Add(new InfoField("", () => "On injured reserve."));
        }
        fields.Add(new ActionField("Heal injury", p.Heal, () => p.IsInjured) { Hint = "rebuild" });
        return new("Health", [.. fields]);
    }

    public static FieldGroup? Suspensions(Lookup x, PlayerEdit p)
    {
        var leagues = p.Suspensions.Select(s => s.League).ToList();
        if (p.Rec.Int("80") is >= 0 and var team && x.TeamLeague[team] is >= 0 and var own && !leagues.Contains(own)) leagues.Insert(0, own);
        if (leagues.Count == 0) return null;
        return new("Suspension", [.. leagues.Distinct().Select(l => (Field)new NumberField(leagues.Count == 1 ? "Games left" : $"Games left, {x.League(l)}",
            () => p.Suspensions.Where(s => s.League == l).Select(s => s.Games).LastOrDefault(), v => p.Suspend(l, (int)v), 0, PlayerEdit.MaxSuspension)),
            new InfoField("", () => $"Games in {string.Join(" and ", leagues.Distinct().Select(x.League))} the player has to sit out.")]);
    }

    public static FieldGroup NationalTeams(PlayerEdit p) => new("National teams",
        new CheckField("National teams can pick the player", () => p.NationalTeams, v => p.NationalTeams = v) { Hint = "rebuild" },
        new InfoField("", () => p.NationalTeams ? "Untick this to keep the player out of international tournaments."
            : Roster.IsFreeAgent(p) ? "Some clubs run by the computer may overlook a free agent who has this off." : "A player who is already in a squad stays there until that tournament is over."));

    public static FieldGroup? Rights(Lookup x, PlayerEdit p)
    {
        if (p.IsRetired) return null;
        // The leagues that keep rights: those where someone has them, and the biggest one.
        var leagues = x.PickLeagues.Where(x.Save.Roster.KeepsRights).OrderBy(l => l).ToList();
        if (leagues.Count == 0) return null;
        var shown = leagues.Where(l => p.RightsIn(l) >= 0 || l == leagues[0]).ToList();
        if (x.PickedRights >= 0 && leagues.Contains(x.PickedRights) && !shown.Contains(x.PickedRights)) shown.Add(x.PickedRights);
        var fields = shown.Select(l => p.CantChangeRights(l) is null
            ? TeamPick(x, x.LeagueShort(l), () => p.RightsIn(l), t => p.SetRights(l, t), "Nobody", l)
            : new InfoField("", () => $"{x.League(l)}: {x.Team(p.Rec.Int("864"))}, by contract")).ToList();
        var others = leagues.Except(shown).OrderBy(x.League, StringComparer.CurrentCulture).ToList();
        if (others.Count > 0) fields.Add(new ChoiceField("Other league", [.. others.Select(x.League)], () => -1, i => x.PickedRights = others[i]) { Hint = "rebuild" }.Wide());
        fields.Add(new InfoField("", () => "The team that may sign the player in each league, such as the club that drafted them."));
        return new("League rights", [.. fields]);
    }

    public static FieldGroup Career(Lookup x, PlayerEdit p) => new("Career",
        new InfoField("", () => p.IsRetired ? "Retired." : "Retiring ends the contract, clears the injury and takes the player out of the league. No buyout is charged."),
        p.IsRetired ? new ActionField("Bring back as a free agent", p.Return, () => p.IsRetired) { Hint = "rebuild" }
            : new ActionField("Retire player", p.Retire, () => Roster.IsFreeAgent(p) || x.Save.Roster.Blocked(p) is null) { Hint = "rebuild" });

    // ---- staff ----

    public static List<Field> StaffIdentity(Lookup x, Record r, Action<string, double> set)
    {
        var nations = Enumerable.Range(0, x.Save.Nations.Length).OrderBy(i => x.Save.Nations[i], StringComparer.CurrentCulture).ToList();
        List<string> names = [.. nations.Select(i => x.Save.Nations[i])], optional = ["(none)", .. names];
        string Region(int number) => x.Save.Places.States.Where(s => s.Number == number).Select(s => $"{s.Name}, {x.Nation(s.Nation)}").FirstOrDefault("(none)");
        return
        [
            new ChoiceField("Nationality", names, () => nations.IndexOf(r.Int("68")), i => set("68", nations[i])),
            new ChoiceField("2nd nationality", optional, () => nations.IndexOf(r.Int("6a")) + 1, i => set("6a", i == 0 ? 9999 : nations[i - 1])),
            new PickField("Based in", () => Region(r.Int("1b0")), () =>
            {
                var items = x.Save.Places.States.Select(s => new PickItem(s.Number, s.Name, x.Nation(s.Nation), s.Nation == r.Int("68") ? 1 : 0)).ToList();
                var d = new PickDialog("Based in", "Choose a state, a province or a region.", items) { Owner = Owner };
                if (d.ShowDialog() == true) set("1b0", d.Picked!.Id);
            }),
        ];
    }

    public static FieldGroup Style(Lookup x, Record r, Action<string, double> set)
    {
        string[] offence = ["Very defensive", "Defensive", "Balanced", "Offensive", "Very offensive"], physical = ["Very physical", "Physical", "Balanced", "Non-physical", "Very non-physical"];
        Field Tactic(string label, string f, bool attack)
        {
            // Everything up to the offensive zone is offence, then the forecheck starts.
            var options = x.Save.TacticNames.Where(t => t.Kind is < 3 == attack && t.Kind < 6).ToList();
            return new ChoiceField(label, ["(none)", .. options.Select(t => $"{t.Name} ({Tactics.Kinds[t.Kind].ToLowerInvariant()})")], () => options.FindIndex(t => t.Id == r.Int(f)) + 1, i => set(f, i == 0 ? -1 : options[i - 1].Id)).Wide();
        }
        return new("Style of play",
            new ChoiceField("Tactics", offence, () => r.Int("268"), i => set("268", i)), new ChoiceField("Players", physical, () => r.Int("26a"), i => set("26a", i)),
            Tactic("Offensive 1", "290", true), Tactic("Offensive 2", "294", true), Tactic("Defensive 1", "298", false), Tactic("Defensive 2", "29c", false),
            new InfoField("", () => "What this staff member believes in, and favourite tactics."));
    }

    public static FieldGroup? Job(Lookup x, int staff, Record r)
    {
        var save = x.Save;
        if (r.Flag("2b8") || r.Flag("4f") || StaffJobs.Roles.All(j => j.Role != r.Int("88"))) return null;
        int team = r.Int("80"), role = r.Int("88"), to = team >= 0 ? team : x.MyTeam, picked = role;
        double years = Math.Max(1, r.Int("178")), salary = r.Int("2bc") > 0 ? r.Number("2bc") : to >= 0 ? NewPeople.UsualSalary(save, role, to) : 1000;
        string Now() => team < 0 ? "Out of work." : $"{StaffRow.Jobs[role]} of {x.Team(team)}, {r.Int("178")} years left.";
        string? No() => to < 0 ? "Choose a team." : StaffJobs.CantAssign(save, staff, picked, to);
        string Who() => No() ?? (StaffJobs.Holders(save, staff, picked, to) is { Length: > 0 } h ? $"{string.Join(" and ", h.Select(x.StaffName))} will be let go." : to == team && picked == role ? "Same job, new terms." : "The job is free.");
        return new("Job",
            new InfoField("", Now),
            TeamPick(x, "Team", () => to, t => to = t),
            new ChoiceField("Job", [.. StaffJobs.Roles.Select(j => j.Name)], () => Array.FindIndex(StaffJobs.Roles, j => j.Role == picked), i => picked = StaffJobs.Roles[i].Role).Wide(),
            new NumberField("Salary (USD)", () => salary, v => salary = v, 0, 50_000_000) { Money = true },
            new NumberField("Years", () => years, v => years = v, 1, 10),
            new InfoField("", Who),
            new ActionField("Give this job", () => StaffJobs.Assign(save, staff, picked, to, (int)salary, (int)years), () => No() is null) { Hint = "rebuild" },
            new ActionField("Let go", () => StaffJobs.LetGo(save, staff), () => team >= 0) { Hint = "rebuild" });
    }

    public static FieldGroup? StaffCareer(Lookup x, int staff, Record r) => r.Flag("2b8") ? null : new("Career",
        r.Flag("4f") ? new ActionField("Bring back from retirement", () => StaffJobs.Return(x.Save, staff), () => true) { Hint = "rebuild" }
            : new ActionField("Retire", () => StaffJobs.Retire(x.Save, staff), () => true) { Hint = "rebuild" });

    // ---- teams ----

    public static FieldPage Arena(Lookup x, int team, Record r)
    {
        var save = x.Save;
        var t = new TeamDetails(save, team, r);
        return new("Arena", () =>
        {
            Record? a = t.Arena >= 0 ? save.Arenas.Get(t.Arena) : null;
            var pick = new PickField("Plays in", () => a?.Text("30") ?? "(none)", () =>
            {
                var items = Enumerable.Range(0, save.Arenas.Count).Select(i => (i, Rec: save.Arenas.Get(i))).Where(n => !string.IsNullOrWhiteSpace(n.Rec.Text("30")))
                    .Select(n => new PickItem(n.i, n.Rec.Text("30")!, $"{save.Places.Name(save.Places.Find(n.Rec.Int("c")))}, {n.Rec.Int("0"):N0} seats", n.i == t.Arena ? 1 : 0)).ToList();
                var d = new PickDialog("Arena", "Type an arena or a city.", items) { Owner = Owner };
                if (d.ShowDialog() == true) t.Arena = d.Picked!.Id;
            }) { Hint = "rebuild" };
            if (a is null) return [new FieldGroup("Arena", pick, new InfoField("", () => "This team has no arena of its own."))];
            void Edit(Action<Record> change) { t.EditArena(change); a = save.Arenas.Get(t.Arena); }
            Field Seats(string label, string f, int max) => new NumberField(label, () => a.Number(f), v => Edit(q => q.Set(f, v)), 0, max) { Money = true };
            var shared = t.SharedWith.Select(x.Team).ToList();
            var arena = new List<Field>
            {
                pick,
                new TextField("Name", () => a.Text("30") ?? "", v => Edit(q => q.SetText("30", v)), 60),
                new PickField("City", () => save.Places.Name(save.Places.Find(a.Int("c"))) is { Length: > 0 } n ? n : "(unknown)", () =>
                {
                    int nation = r.Int("830") is >= 0 and var home && home < save.Places.Cities.Count ? save.Places.Cities[home].Nation : -1;
                    if (Relations.PickCity(x, nation, title: "City") is >= 0 and var c) Edit(q => q.Set("c", save.Places.Cities[c].Number));
                }),
                new ChoiceField("Ice", ["International", "NHL"], () => a.Int("10"), i => Edit(q => q.Set("10", i))),
                new NumberField("Quality (0-5)", () => a.Number("38"), v => Edit(q => q.Set("38", v)), 0, 5) { Slider = true },
            };
            if (shared.Count > 0) arena.Add(new InfoField("", () => $"Also the home of {string.Join(", ", shared.Take(6))}{(shared.Count > 6 ? $" and {shared.Count - 6} more" : "")}. Changes here are for them too."));
            return
            [
                new FieldGroup("Arena", [.. arena]),
                new FieldGroup("Places", Seats("Capacity", "0", 100_000), Seats("Standing", "6", 100_000), Seats("Premium seats", "8", 10_000), Seats("Luxury boxes", "4", 500)),
                new FieldGroup("Crowds", new NumberField("Average attendance", () => r.Number("494"), v => { r.Set("494", v); save.Teams.Put(team, r); }, 0, 30_000) { Money = true }),
            ];
        });
    }

    public static FieldPage ColoursAndHistory(Lookup x, int team, Record r)
    {
        var save = x.Save;
        var t = new TeamDetails(save, team, r);
        void Set(string f, double v) { r.Set(f, v); save.Teams.Put(team, r); }
        return new("Details", () =>
        {
            var groups = TeamDetails.Colours.Select(c => new FieldGroup(c.Title, [.. c.Colours.Select(k => new ColorField(k.Label, () => t[k.Field], v => t[k.Field] = v))])).ToList();
            groups.Add(new("Rivals", TeamPick(x, "Main rival", () => r.Int("574"), v => Set("574", v), except: team), TeamPick(x, "Potential", () => r.Int("578"), v => Set("578", v), except: team),
                new NumberField("Rivalry change (1-4)", () => r.Number("57c"), v => Set("57c", v), Math.Min(1, r.Number("57c")), 4)));
            groups.Add(Numbers(x, t));
            var farms = t.FarmTeams.Select(f => $"{x.Team(f)} ({x.TeamsLeague(f)})").ToList();
            groups.Add(new("Farm teams",
                TeamPick(x, "Farm team of", () => t.Parent, p =>
                {
                    if (p >= 0 && t.CantBeFarmOf(p) is { } why) throw new InvalidOperationException(why);
                    t.SetParent(p);
                }, except: team, rebuild: true),
                new InfoField("", () => farms.Count == 0 ? "Has no farm teams. To add one, open that team and choose this club." : $"Has {farms.Count}: {string.Join(", ", farms)}."),
                new InfoField("", () => "When this changes, players the old club has here go back to it.")));
            if (r.Int("824") is >= 0 and var league && save.Leagues.Get(league).Int("f0") == 2)
                groups.Add(new("College",
                    new NumberField("Academics (0-5)", () => r.Number("6e1"), v => Set("6e1", v), 0, 5) { Slider = true }, new NumberField("Tuition (0-5)", () => r.Number("6e2"), v => Set("6e2", v), 0, 5) { Slider = true },
                    new NumberField("Scholarships", () => r.Number("6e3"), v => Set("6e3", v), 0, 99)));
            groups.Add(new("National teams",
                new InfoField("", () => { var (yes, no) = t.NationalTeams; return $"{yes} of {yes + no} players can be picked. Players under contract at farm teams are included."; }),
                new ActionField("Keep all players out", () => t.AllowNationalTeams(false), () => true) { Hint = "rebuild" },
                new ActionField("Let all players be picked", () => t.AllowNationalTeams(true), () => true) { Hint = "rebuild" }));
            groups.Add(new("All players",
                new InfoField("", () => $"{t.Contracted} players are under contract, farm teams included. No buyouts are charged. Players in open offers are left alone. To undo it, reopen the league without saving."),
                new ActionField("Release all players…", () => { if (Sure("Release all players", $"Release all {t.Contracted} players of {x.Team(team)}?")) t.ReleaseAll(); }, () => t.Contracted > 0) { Hint = "rebuild" },
                new ActionField("Retire all players…", () => { if (Sure("Retire all players", $"End the careers of all {t.Contracted} players of {x.Team(team)}?")) t.RetireAll(); }, () => t.Contracted > 0) { Hint = "rebuild" }));
            return groups;
        });
    }

    private static FieldGroup Numbers(Lookup x, TeamDetails t)
    {
        var family = x.Save.Family;
        string Name(Kin? k) => k is { } who && family.Name(who) is { Length: > 0 } n ? n : "(unknown)";
        var fields = t.Numbers.Select((n, i) => (n, i)).OrderBy(e => e.n.Number).Select(e => (Field)new PickField($"#{e.n.Number}", () => $"{Name(e.n.Player)}, {e.n.Year}{(e.n.Honoured ? " (honoured)" : "")}", () =>
        {
            var d = new NumberDialog(Name(e.n.Player), e.n, false, x.Save.Today.Year) { Owner = Owner };
            if (d.ShowDialog() != true) return;
            if (d.Remove) t.RemoveNumber(e.i); else t.SetNumber(e.i, d.Result);
        }) { Hint = "rebuild" }).ToList();
        void Add(bool retired)
        {
            if (Relations.PickPerson(x, retired, "Retired number", retired ? "Choose from the retired players in this league." : "Choose a player.") is not { } who) return;
            var d = new NumberDialog(family.Name(who), new(family.Get(who).Int("75a") is > 0 and < 100 and var worn ? worn : 0, x.Save.Today.Year, false, who), true, x.Save.Today.Year) { Owner = Owner };
            if (d.ShowDialog() == true) t.AddNumber(d.Result);
        }
        if (fields.Count == 0) fields.Add(new InfoField("", () => "No retired numbers."));
        fields.Add(new ActionField("Add for a retired player…", () => Add(true), () => true) { Hint = "rebuild" });
        fields.Add(new ActionField("Add for a current player…", () => Add(false), () => true) { Hint = "rebuild" });
        return new("Retired numbers", [.. fields]);
    }
}
