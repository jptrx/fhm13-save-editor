using System.Windows;
using Fhm.Core;

namespace Fhm.Editor;

/// <summary>The league pages that are shown only when experimental features are turned on in the options.</summary>
public static class Experimental
{
    /// <summary>The seasons change when the game gets past 30 June; from then on nothing of the old season is left to mix up.</summary>
    public static bool IsSafeDay(DateOnly d) => d is { Month: 7, Day: 1 } or { Month: 6, Day: 30 };

    private static FieldGroup Caution(SaveGame save, string more) => new("⚠ Experimental", new InfoField("", () =>
        "Caution: this can break your save if it's done on any other day than 1 July, when the game changes seasons. "
        + (save.Today is { Month: 7, Day: 1 } ? "This save is on that day. " : $"This save is on {save.Today:d MMMM yyyy}. ")
        + "Save it as a new league and try that in the game first."), new InfoField("", () => more));

    /// <summary>Some changes are refused, such as playoffs that would go on into the next season.</summary>
    private static void Try(Action change)
    {
        try { change(); }
        catch (InvalidOperationException e) { MessageBox.Show(e.Message, "Not changed", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    public static IEnumerable<FieldPage> Pages(Lookup x, LeagueRow row, LeagueRules rules)
    {
        var save = x.Save;
        if (!rules.League.Flag("60c")) yield break;
        string? problem = null;
        try { _ = (save.Drafts, save.Playoffs); }
        catch (SaveFormatException e) { problem = e.Message; }
        if (problem is not null) { yield return new FieldPage("Experimental", new FieldGroup("Experimental", new InfoField("", () => problem))); yield break; }

        if (LeagueDraft.Of(save, rules.League) is { Count: > 0 } drafts) yield return new FieldPage("Drafts", () => Drafts(save, row, drafts));
        if (LeaguePlayoffs.Of(save, row.Index, rules.League) is { } playoffs) yield return new FieldPage("Playoffs", () => Playoffs(save, playoffs));
        if (rules.HasStyle) yield return new FieldPage("Schedule", () => Schedule(save, rules));
        yield return new FieldPage("Structure", () => Structure(x, row, rules));
    }

    private static string LeagueName(SaveGame save, int league) => save.Leagues.Get(league).Text("str1") ?? "";

    private static List<FieldGroup> Drafts(SaveGame save, LeagueRow row, List<LeagueDraft> drafts)
    {
        var groups = new List<FieldGroup> { Caution(save, "With more rounds every team gets its own pick in the new ones for the coming years. With fewer, the extra picks are taken away, traded ones too.") };
        foreach (var d in drafts)
        {
            var fields = new List<Field>();
            if (d.Date is { } date) fields.Add(new InfoField("", () => $"Next one on {date}."));
            if (d.Leagues.Where(l => l != row.Index).ToList() is { Count: > 0 } others) fields.Add(new InfoField("", () => $"Shared with {string.Join(" and ", others.Select(l => LeagueName(save, l)))}. Changes here change it for them too."));
            fields.AddRange(
            [
                new NumberField("Rounds", () => d.Rounds, v => d.Rounds = (int)v, 1, LeagueDraft.MostRounds),
                new NumberField("Youngest age", () => d.YoungestAge, v => d.YoungestAge = (int)v, 0, LeagueDraft.MostAge),
                new NumberField("Oldest age", () => d.OldestAge, v => d.OldestAge = (int)v, 0, LeagueDraft.MostAge),
                new ChoiceField("Picks for trade", LeagueDraft.PickTrading, () => d.TradablePicks, v => d.TradablePicks = v),
                new CheckField("Order turns around every round", () => d.Serpentine, v => d.Serpentine = v),
            ]);
            groups.Add(new(d.Name, [.. fields]));
        }
        return groups;
    }

    private static readonly string[] Lengths = ["1 game", "Best of 3", "Best of 5", "Best of 7"];

    private static List<FieldGroup> Playoffs(SaveGame save, LeaguePlayoffs p)
    {
        if (p.Started) return [Caution(save, "This season's playoffs have begun, so they can't be changed any more. You can change them again when the next season starts on 1 July.")];
        var choices = p.Choices;
        var groups = new List<FieldGroup>
        {
            Caution(save, "Only the formats that the league has enough teams for are listed. They're the same ones as in the game."),
            new("Format",
                new ChoiceField("Format", [.. choices.Select(c => c.Name)], () => choices.FindIndex(c => c.Type == p.Format), i => Try(() => p.Format = choices[i].Type)) { Hint = "rebuild" }.Full(),
                new InfoField("", () => $"They start on {p.Start:d MMMM} and go on until {p.LastDay:d MMMM} at most.")),
        };
        var rounds = p.Rounds.ToList();
        foreach (var r in rounds)
            groups.Add(new(rounds.Count(x => x.Title == r.Title) > 1 ? $"{r.Title} {rounds.IndexOf(r) + 1}" : r.Title,
                new TextField("Name", () => p.NameOf(r), v => p.SetName(r, v)) { Optional = true },
                new ChoiceField("Length", Lengths, () => p.Wins(r) - 1, i => Try(() => p.SetWins(r, i + 1))),
                new NumberField("Rest days before", () => p.Rest(r), v => Try(() => p.SetRest(r, (int)v)), 0, 14),
                new NumberField("Rest between games", () => p.Between(r), v => Try(() => p.SetBetween(r, (int)v)), 1, 5)));
        return groups;
    }

    private static List<FieldGroup> Schedule(SaveGame save, LeagueRules rules)
    {
        int year = rules.Season.Last.Year;
        var fields = new List<Field> { new NumberField("Games per team", () => rules["1bc"], v => rules["1bc"] = v % 2 == 0 ? v : v + 1, 2, 84) };
        if (new LeagueStructure(save, rules.Index, rules.League).Conferences is var c && c.Count > 1) fields.Add(new NumberField("Between conferences", () => rules["158"], v => rules["158"] = v, 0, 10));
        if (c.Sum(x => x.Divisions.Count) > c.Count) fields.Add(new NumberField("Between divisions", () => rules["15a"], v => rules["15a"] = v, 0, 10));
        (DateOnly first, DateOnly last) = (new(year, 8, 15), new(year, 12, 31));
        DateOnly Start() => rules.Setting("26f") is >= 1 and <= 12 and var m ? new(year, (int)m, (int)Math.Clamp(rules.Setting("26e"), 1, DateTime.DaysInMonth(year, (int)m))) : default;
        if (Start() >= first && Start() <= last) fields.Add(new DateField("First game", Start, d => { rules.Set("26e", d.Day); rules.Set("26f", d.Month); }, first, last));
        return
        [
            Caution(save, "These don't change the games that are already on the calendar. They are for the next schedule the game makes."),
            new("The next schedule", [.. fields]),
            new("When it's used",
                new InfoField("", () => $"The game makes the schedule of the next season when it gets past 30 June. What you set here before that is used in the season that starts in {year}. On 1 July that schedule is already there, so a change made then is for the season after it."),
                new InfoField("", () => "For many leagues the game has ready-made schedules. They're used as long as the number of games and the divisions fit them, and then the other settings here do nothing. With another number of games the game makes a schedule of its own.")),
        ];
    }

    private static List<FieldGroup> Structure(Lookup x, LeagueRow row, LeagueRules rules)
    {
        var save = x.Save;
        var s = new LeagueStructure(save, row.Index, rules.League);
        var groups = new List<FieldGroup> { Caution(save, "Teams that change divisions keep the games they have on the calendar. The next schedule is made for the new divisions.") };

        int below = s.LeagueBelow;
        if (below >= 0)
        {
            string name = LeagueName(save, below);
            groups.Add(new("Promotion and relegation", LeaguePlayoffs.QualificationSeries(save, row.Index) is { } series
                ? [new InfoField("", () => $"The places between this league and {name} are played for in a series of their own ({series}). That can't be changed here.")]
                : [new NumberField("Teams that move", () => rules["228"], v => rules["228"] = v, 0, LeagueStructure.MostMoving),
                   new InfoField("", () => $"When the season is over, this many of the last teams here change places with the best ones of {name}. 0 turns it off.")]));
        }

        if (!s.HasDivisions) { groups.Add(new("Divisions", new InfoField("", () => "This league has no conferences or divisions."))); return groups; }
        var all = s.Conferences;
        var places = all.SelectMany((c, i) => c.Divisions.Select((d, k) => (Conference: i, Division: k,
            Name: d.Name != "" ? all.Count > 1 && all.SelectMany(a => a.Divisions).Count(a => a.Name == d.Name) > 1 ? $"{c.Name}, {d.Name}" : d.Name : c.Name != "" ? c.Name : $"Division {k + 1}"))).ToList();
        var teams = Enumerable.Range(0, save.Teams.Count).Where(t => x.TeamLeague[t] == row.Index).ToDictionary(t => t, x.Team);
        for (int c = 0; c < all.Count; c++)
        {
            int conference = c;
            if (all[c].Name != "")
                groups.Add(new($"Conference {c + 1}",
                    new TextField("Name", () => s.Conferences[conference].Name, v => s.Rename(conference, -1, v)) { Hint = "rebuild" },
                    new TextField("Abbreviation", () => s.Conferences[conference].Abbreviation, v => s.Abbreviate(conference, -1, v), 10) { Optional = true }));
            for (int d = 0; d < all[c].Divisions.Count; d++)
            {
                int division = d;
                var fields = new List<Field>();
                if (all[c].Divisions[d].Name != "")
                    fields.AddRange([new TextField("Name", () => s.Conferences[conference].Divisions[division].Name, v => s.Rename(conference, division, v)) { Hint = "rebuild" },
                        new TextField("Abbreviation", () => s.Conferences[conference].Divisions[division].Abbreviation, v => s.Abbreviate(conference, division, v), 10) { Optional = true }]);
                foreach (int team in all[c].Divisions[d].Teams.Where(teams.ContainsKey).OrderBy(t => teams[t], StringComparer.CurrentCulture))
                    fields.Add(new ChoiceField(teams[team], [.. places.Select(p => p.Name)],
                        () => LeagueStructure.Find(rules.League, team) is var at ? places.FindIndex(p => (p.Conference, p.Division) == at) : -1,
                        i => Try(() => s.Move(team, places[i].Conference, places[i].Division))) { Hint = "rebuild" });
                groups.Add(new(places.First(p => p.Conference == c && p.Division == d).Name, [.. fields]));
            }
        }
        return groups;
    }
}
