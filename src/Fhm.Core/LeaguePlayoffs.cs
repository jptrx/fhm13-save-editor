namespace Fhm.Core;

/// <summary>Experimental: how a league plays its playoffs.</summary>
public sealed class LeaguePlayoffs
{
    /// <summary>One round: its fields for wins needed, name, days of rest before it and days from one game to the next.</summary>
    public sealed record Round(string Title, string Wins, string Name, string Rest, string Between);
    public static readonly Round[] All =
    [
        new("Preliminary round", "1bf", "stra0", "1f0", "1cc"), new("Preliminary round", "1c0", "stra8", "1ec", "1cd"),
        new("Preliminary round", "1c1", "strb0", "1e8", "1ce"), new("Preliminary round", "1c2", "strb8", "1e4", "1cf"),
        new("Round of 32", "1ba", "str78", "1e0", "1c7"), new("Round of 16", "1bb", "str80", "1dc", "1c8"),
        new("Quarterfinals", "1bc", "str88", "1d8", "1c9"), new("Semifinals", "1bd", "str90", "1d4", "1ca"), new("Final", "1be", "str98", "1d0", "1cb"),
    ];
    private static readonly Round[] Main = All[4..];

    /// <summary>The formats the game offers. Several numbers mean the same format; the first is the one the game gives to a league that didn't have it.</summary>
    private static readonly (int[] Types, string Name, int Rounds, Func<Shape, bool> Fits)[] Formats =
    [
        ([0x4c, 0x47], "2 teams (NHL 1919)", 1, s => s.Teams >= 2),
        ([0x4d, 0x4b], "3 teams, bye for 1 (NHL 1925)", 2, s => s.Teams >= 3),
        ([0x17, 8, 9, 0xb, 0xd, 0xe], "4 teams, 1 vs 4, 2 vs 3", 2, s => s.Teams >= 4),
        ([0x48, 0x49, 0x4a], "4 teams, 2 per conference (WCHL 1921)", 2, s => s.Teams >= 4 && s.Conferences == 2 && s.SmallestConference >= 2),
        ([0x59, 0xa], "6 teams, bye for 1 and 2 (LNAH)", 3, s => s.Teams >= 6),
        ([0x4f, 0x50, 0xc], "6 teams, 3 per division (NHL 1926)", 3, s => s.Teams >= 6 && s.Divisions == 2 && s.SmallestDivision >= 3),
        ([0x1a, 0xf, 0x10, 0x11], "8 teams", 3, s => s.Teams >= 8),
        ([0x53], "8 teams, reseeding", 3, s => s.Teams >= 8),
        ([7], "8 teams, 4 per division (NHL 1968-1970)", 3, s => s.Teams >= 8 && s.Divisions == 2 && s.SmallestDivision >= 4),
        ([6], "8 teams, 4 per division", 3, s => s.Teams >= 8 && s.Divisions == 2 && s.SmallestDivision >= 4),
        ([0x5a], "8 teams, 4 per division, reseeding", 3, s => s.Teams >= 8 && s.Divisions == 2 && s.SmallestDivision >= 4),
        ([0x5b], "8 teams, 4 per conference", 3, s => s.Teams >= 8 && s.Conferences == 2 && s.SmallestConference >= 4),
        ([0x93], "8 teams, 4 per conference (DEL 2019)", 3, s => s.Teams >= 8 && s.Conferences == 2 && s.SmallestConference >= 4),
        ([5], "12 teams, 3 per division (NHL 1975-1977)", 4, s => s.Teams >= 12 && s.Divisions == 4 && s.SmallestDivision >= 3),
        ([0xc0], "12 teams, 3 per division (FPHL 2026)", 4, s => s.Teams >= 12 && s.Divisions == 4 && s.SmallestDivision >= 3),
        ([0x14, 4], "16 teams (KHL)", 4, s => s.Teams >= 16),
        ([0x12, 0x65, 1, 0xb1], "16 teams, 8 per conference (NHL 1999-2013)", 4, s => s.Teams >= 16 && s.Conferences == 2 && s.SmallestConference >= 8),
        ([0], "Stanley Cup playoffs (2014-2019)", 4, s => s.Teams >= 16 && s.Conferences == 2 && s.SmallestConference >= 8 && s.Divisions == 4 && s.SmallestDivision >= 3),
        ([0x13], "16 teams, 4 per division (ECHL)", 4, s => s.Teams >= 16 && s.Conferences == 2 && s.Divisions == 4 && s.SmallestDivision >= 4),
        ([2, 3], "16 teams, 4 per division (NHL 1987-1993)", 4, s => s.Teams >= 16 && s.Divisions == 4 && s.SmallestDivision >= 4),
        ([0x94], "Stanley Cup playoffs (2021)", 4, s => s.Teams >= 16 && s.Divisions == 4 && s.SmallestDivision >= 4),
    ];
    private readonly record struct Shape(int Teams, int Conferences, int SmallestConference, int Divisions, int SmallestDivision);
    private static readonly HashSet<int> Qualification =
        [.. Enumerable.Range(0, 0x3d).Where(i => (0x10000000000052a5 >> i & 1) != 0).Select(i => i + 0x19), .. Enumerable.Range(0, 0x3f).Where(i => (0x4004000000086015 >> i & 1) != 0).Select(i => i + 0x5c), 0xa3, 0xae];

    private readonly SaveGame _save;
    private readonly LeagueStructure _structure;
    private readonly int _index;
    public Record Playoffs { get; private set; }

    private LeaguePlayoffs(SaveGame save, int index, LeagueStructure structure) => (_save, _index, _structure, Playoffs) = (save, index, structure, save.Playoffs.Get(index));

    /// <summary>The playoffs of a league that is played, or null when it has none.</summary>
    public static LeaguePlayoffs? Of(SaveGame save, int league, Record record) =>
        LeagueRules.Find(save, record) is >= 0 and var id && save.Rules.Get(id).Int("108") is >= 0 and var i && i < save.Playoffs.Count && save.Playoffs.Get(i).Int("28") == league
            ? new(save, i, new LeagueStructure(save, league, record)) : null;

    /// <summary>The series that decides who moves between the league and the one under it, or null when the table decides it.</summary>
    public static string? QualificationSeries(SaveGame save, int league) => Enumerable.Range(0, save.Playoffs.Count).Select(save.Playoffs.Get)
        .FirstOrDefault(t => t.Int("28") == league && !t.Flag("1a5") && !t.Flag("1a6") && Qualification.Contains(t.Int("8")))?.Text("str310");

    public string Name => Playoffs.Text("str310") ?? "";
    public DateOnly Start => DateOnly.FromDayNumber((int)(Playoffs.Number("20") - SaveGame.JulianDay));
    /// <summary>From the first day of the playoffs until the seasons change, the series on the way would no longer match the settings.</summary>
    public bool Started => _save.Today >= Start && _save.Today < new DateOnly(Start.Year, 7, 1);
    public IEnumerable<Round> Rounds => All.Where(r => Playoffs.Int(r.Wins) > 0);

    // ---- format ----
    private Record Original => new(_save.Playoffs.Original(_index).ToArray(), _save.Playoffs.Schema);
    private static int Known(int type) => Array.FindIndex(Formats, f => f.Types.Contains(type));

    /// <summary>The formats that the league has enough teams for. The one it had when the save was opened always stays on the list, even when it's the league's own.</summary>
    public List<(int Type, string Name)> Choices
    {
        get
        {
            var shape = Measure();
            int own = Original.Int("8"), known = Known(own);
            var l = Formats.Where((f, i) => i == known || f.Fits(shape)).Select(f => (f.Types.Contains(own) ? own : f.Types[0], f.Name)).ToList();
            if (known < 0) l.Insert(0, (own, "The league's own format"));
            return l;
        }
    }

    public int Format
    {
        get => Playoffs.Int("8");
        set
        {
            if (value == Format) return;
            var r = _save.Playoffs.Get(_index);
            var old = Original;
            if (value == old.Int("8"))
                foreach (var f in new[] { "8", "1a0", "1a2", "1b6", "1b8" }.Concat(All.SelectMany(x => new[] { x.Wins, x.Rest, x.Between }))) r.Set(f, old.Number(f));
            else
            {
                int rounds = Formats[Known(value)].Rounds;
                r.Set("8", value);
                r.Set("1a0", rounds - 1); r.Set("1a2", rounds - 1);
                if (value == 0x12) { r.Set("1b6", 1); r.Set("1b8", 1); }
                foreach (var x in All[..4]) r.Set(x.Wins, 0);
                double final = Math.Clamp(r.Number("1be"), 1, 4);
                for (int i = 0; i < Main.Length; i++)
                {
                    bool played = i >= Main.Length - rounds;
                    r.Set(Main[i].Wins, !played ? 0 : r.Int(Main[i].Wins) is >= 1 and <= 4 and var n ? n : final);
                    if (i > 0) r.Set(Main[i].Rest, 3);
                    if (played && r.Int(Main[i].Between) == 0) r.Set(Main[i].Between, 1);
                }
            }
            Put(r);
        }
    }

    private Shape Measure()
    {
        var c = _structure.Conferences;
        var d = c.SelectMany(x => x.Divisions).ToList();
        bool conferences = c.Count > 0 && c[0].Name != "", divisions = d.Count > 0 && d[0].Name != "";
        return new(d.Sum(x => x.Teams.Length), conferences ? c.Count : 0, c.Count == 0 ? 0 : c.Min(x => x.Divisions.Sum(y => y.Teams.Length)), divisions ? d.Count : 0, d.Count == 0 ? 0 : d.Min(x => x.Teams.Length));
    }

    /// <summary>False if the format needs more teams in a conference or a division than there are. Formats of the league's own can't be told.</summary>
    public bool FormatFits => Known(Format) is var k && (k < 0 || Formats[k].Fits(Measure()));

    // ---- rounds ----
    public int Wins(Round r) => Playoffs.Int(r.Wins);
    public void SetWins(Round r, int wins) => Change(r.Wins, wins);
    public int Rest(Round r) => Playoffs.Int(r.Rest) is >= 0 and var d ? d : 7;
    public void SetRest(Round r, int days) => Change(r.Rest, days);
    public int Between(Round r) => Math.Max(1, Playoffs.Int(r.Between));
    public void SetBetween(Round r, int days) => Change(r.Between, days);
    public string NameOf(Round r) => Playoffs.Text(r.Name) ?? "";
    public void SetName(Round r, string name) { Playoffs.SetText(r.Name, name); _save.Playoffs.Put(_index, Playoffs); }

    private void Change(string field, int value) { var r = _save.Playoffs.Get(_index); r.Set(field, value); Put(r); }

    private void Put(Record r)
    {
        // When the playoffs would go on too long the game moves the whole season to an earlier date. Shorter ones than before are always fine.
        if (Last(r) > Limit && Days(r) > Days(Playoffs)) throw new InvalidOperationException($"With that the playoffs could last until {Last(r):d MMMM}. They have to be over by {Limit:d MMMM}.");
        Playoffs = r;
        _save.Playoffs.Put(_index, r);
    }

    private DateOnly Limit => new(Start.Year, 6, 22);
    /// <summary>The last day the playoffs can go on if every series goes the distance.</summary>
    public DateOnly LastDay => Last(Playoffs);
    private DateOnly Last(Record r) => Start.AddDays(Days(r));
    private static int Days(Record r) => All.Where(x => r.Int(x.Wins) > 0).Sum(x =>
    {
        int games = 2 * r.Int(x.Wins) - 1, rest = r.Int(x.Rest);
        return games + (games - 1) * Math.Max(1, r.Int(x.Between)) + (rest < 0 ? 7 : rest);
    });

    public void Undo() { _save.Playoffs.Revert(_index); Playoffs = _save.Playoffs.Get(_index); }
    public bool IsEdited => _save.Playoffs.IsEdited(_index);
}
