namespace Fhm.Core;

/// <summary>
/// The rules of one league. Most are in its rules record; how games are played and the draft pick prices of restricted free agents are in the league itself.
/// A rule that depends on another is kept in line with it the way the game's own league editor does.
/// </summary>
public sealed class LeagueRules
{
    public const int NoLimit = 99;
    private static readonly string[] Shares = ["138", "140", "148"];   // the parts goals per game is made of
    private static readonly string[] Balance = ["120", "128", "130"];
    public static readonly string[] Compensation = ["21c", "220", "224", "228", "22c", "230"];

    private readonly SaveGame _save;
    private readonly int _league, _id;
    public int Index => _league;
    public Record Rules { get; }
    public Record League { get; }

    /// <param name="league">The league's record as the caller has it, so that both see the same edits.</param>
    public LeagueRules(SaveGame save, int index, Record? league = null)
    {
        (_save, _league, League) = (save, index, league ?? save.Leagues.Get(index));
        _id = Find(save, League) is >= 0 and var id ? id : throw new ArgumentException("This league has no rules.");
        Rules = save.Rules.Get(_id);
    }

    /// <summary>Where the league's rules are, or -1.</summary>
    public static int Find(SaveGame save, Record league) => league.Int("63a") is >= 0 and var id && id < save.Rules.Count && save.Rules.Get(id).Int("1b8") == id ? id : -1;

    /// <summary>The game doesn't let anyone edit these in leagues that it runs by rules of their own, such as college hockey.</summary>
    public bool HasStyle => League.Int("f0") != 2;

    public double this[string rule]
    {
        get => Rules.Number(rule);
        set
        {
            Rules.Set(rule, value);
            switch (rule)
            {
                case "1fa" or "1fc" or "202":
                    AtLeast("1fc", Rules.Number("1fa"));
                    AtLeast("202", Rules.Number("1fc"));
                    if (Rules.Number("28") > Rules.Number("1fa")) Rules.Set("28", Rules.Number("1fa"));
                    break;
                case "240" or "244":
                    if (Rules.Number("244") > Rules.Number("240")) Rules.Set("244", Rules.Number("240"));
                    if (Rules.Number("28") > 0) Rules.Set("2a", Math.Clamp(Rules.Number("2a"), Rules.Number("244"), Rules.Number("240")));
                    break;
                case "160" when value > 0: AtLeast("160", Rules.Number("14")); break;
            }
            _save.Rules.Put(_id, Rules);
        }
    }

    private void AtLeast(string rule, double least) { if (Rules.Number(rule) < least) Rules.Set(rule, least); }

    public bool Is(string rule) => Rules.Flag(rule);
    public void Turn(string rule, bool on) => this[rule] = on ? 1 : 0;

    /// <summary>A team can't have fewer players than it dresses.</summary>
    public int SmallestRoster => Math.Max(20, Rules.Int("1f4") + Rules.Int("1f6"));

    /// <summary>The limit is stored twice. A few leagues have two different numbers; there only the one the game shows is changed.</summary>
    public int ForeignPlayers
    {
        get => Rules.Int("v7");
        set { if (Rules.Int("v4") == Rules.Int("v7")) Rules.Set("v4", value); this["v7"] = value; }
    }

    // ---- salary cap ----
    /// <summary>A team has to be able to fill its roster at the lowest salary.</summary>
    public double SmallestCap => Math.Max(1, (Rules.Int("1f8") + 5) * Math.Max(0, Rules.Number("14")));
    public bool HasCap => Rules.Int("1ec") > 0;
    public double Cap
    {
        get => Rules.Number("1ec");
        set
        {
            this["1ec"] = value;
            if (Floor > value) Floor = value;
            ShareCap(_save, _league);
        }
    }
    public double Floor { get => Math.Max(0, Rules.Number("1f0")); set => this["1f0"] = Math.Min(value, Cap); }

    /// <summary>Experimental: gives a league that has none a salary cap that every team is under now, or takes the cap and the floor away.</summary>
    public void TurnCap(bool on)
    {
        if (on == HasCap) return;
        if (!on) { Rules.Set("1f0", 0); this["1ec"] = 0; ShareCap(_save, _league); return; }
        double was = Original.Number("1ec"), floor = Original.Number("1f0");
        if (was <= 0)
        {
            this["1ec"] = int.MaxValue;   // some contracts count towards the payroll only where there's a cap
            was = Enumerable.Range(0, _save.Teams.Count).Where(t => _save.Teams.Get(t).Int("824") == _league).Max(t => TeamStatus.Of(_save, t)?.Payroll ?? 0);
            (was, floor) = (Math.Max(Math.Ceiling(was / 10_000) * 10_000, SmallestCap), 0);
        }
        Cap = was;
        Floor = floor;
    }

    private Record Original => new(_save.Rules.Original(_id).ToArray(), _save.Rules.Schema);

    /// <summary>
    /// Each team stores the cap it works under. It starts from the league's cap, and grows during the season by the space the team leaves unused,
    /// so the teams' caps move by as much as the league's did. In a league that just got its first cap, every team starts from it.
    /// </summary>
    public static void ShareCap(SaveGame save, int league, int onlyTeam = -1)
    {
        int id = Find(save, save.Leagues.Get(league));
        if (id < 0) return;
        double cap = save.Rules.Get(id).Number("1ec"), before = new Record(save.Rules.Original(id).ToArray(), save.Rules.Schema).Number("1ec");
        for (int i = Math.Max(0, onlyTeam); i < (onlyTeam < 0 ? save.Teams.Count : onlyTeam + 1); i++)
        {
            var t = save.Teams.Get(i);
            if (t.Int("824") != league) continue;
            double was = new Record(save.Teams.Original(i).ToArray(), save.Teams.Schema).Number("4dc");
            // Teams without a cap keep the number they had; the game doesn't look at it then.
            double now = cap <= 0 ? was : before <= 0 ? cap : was <= 0 ? was : Math.Max(1, was + cap - before);
            if (t.Number("4dc") == now) continue;
            t.Set("4dc", now); save.Teams.Put(i, t);
        }
    }

    // ---- how games are played ----
    public double Setting(string field) => League.Number(field);
    public void Set(string field, double value) { League.Set(field, value); _save.Leagues.Put(_league, League); }

    /// <summary>These three are in both records.</summary>
    public double Penalties { get => League.Number("1c8"); set { this["b8"] = value; Set("1c8", value); } }
    public double Fights { get => League.Number("1a0"); set { this["100"] = value; Set("1a0", value); } }
    public double Assists { get => League.Number("118"); set { this["c0"] = value; Set("118", value); } }

    public double Goals
    {
        get => Shares.Sum(League.Number) + League.Number("188");
        set
        {
            double wanted = value - League.Number("188"), now = Shares.Sum(League.Number);
            if (now > 0 && wanted > 0)
                for (int i = 0; i < Shares.Length; i++)
                {
                    double old = League.Number(Shares[i]), share = old / now * wanted;
                    League.Set(Shares[i], share);
                    League.Set(Balance[i], League.Number(Balance[i]) - (share - old));
                }
            this["b0"] = value;
            _save.Leagues.Put(_league, League);
        }
    }

    // ---- deadlines ----
    /// <summary>The first and last day of the season that is on. The game changes seasons on 1 July.</summary>
    public (DateOnly First, DateOnly Last) Season => _save.Today is var d && new DateOnly(d.Month >= 7 ? d.Year : d.Year - 1, 7, 1) is var first ? (first, first.AddYears(1).AddDays(-1)) : default;

    public bool HasTradeDeadline { get => Is("22a"); set { if (value) TradeDeadline = InSeason(TradeDeadline); Turn("22a", value); } }
    public bool HasTransferDeadline { get => Is("110"); set { if (value) TransferDeadline = InSeason(TransferDeadline); Turn("110", value); } }

    public DateOnly TradeDeadline
    {
        get => TradeDate(Rules);
        set { Rules.Set("year", value.Year); Rules.Set("month", value.Month); Rules.Set("day", value.Day); _save.Rules.Put(_id, Rules); }
    }

    public DateOnly TransferDeadline { get => TransferDate(Rules); set => this["50#4"] = value.DayNumber + SaveGame.JulianDay; }

    private static DateOnly TradeDate(Record r)
    {
        try { return new(r.Int("year"), r.Int("month"), r.Int("day")); }
        catch (ArgumentOutOfRangeException) { return default; }
    }

    private static DateOnly TransferDate(Record r) => r.Number("50#4") - SaveGame.JulianDay is >= 0 and < 3_000_000 and var day ? DateOnly.FromDayNumber((int)day) : default;

    /// <summary>A league without a deadline can still have an old date. The same day of this season is used then.</summary>
    private DateOnly InSeason(DateOnly d)
    {
        var (first, last) = Season;
        if (d >= first && d <= last) return d;
        if (d == default) d = new(2000, 2, 15);
        int year = d.Month >= 7 ? first.Year : last.Year;
        return new(year, d.Month, Math.Min(d.Day, DateTime.DaysInMonth(year, d.Month)));
    }

    /// <summary>The game's calendar has an entry for each deadline. Returns the calendar with the edited deadlines, or null when none of them changed.</summary>
    internal static DatFile? Calendar(SaveGame save, Func<DatFile> open)
    {
        DatFile? events = null;
        for (int i = 0; i < save.Leagues.Count; i++)
        {
            var l = save.Leagues.Get(i);
            int id = Find(save, l);
            if (id < 0 || !save.Rules.IsEdited(id) || !l.Flag("60c")) continue;   // leagues that aren't played have no calendar
            Record now = save.Rules.Get(id), was = new(save.Rules.Original(id).ToArray(), save.Rules.Schema);
            Update(5, "Trading Deadline", "22a", TradeDate);
            Update(6, "Transfer Deadline", "110", TransferDate);

            void Update(int kind, string name, string on, Func<Record, DateOnly> date)
            {
                if (now.Flag(on) == was.Flag(on) && date(now) == date(was)) return;
                if (!now.Flag(on) && !was.Flag(on)) return;
                events ??= open();
                int at = Enumerable.Range(0, events.Count).FirstOrDefault(k => events.Get(k) is var e && e.Int("league") == i && e.Int("kind") == kind, -1);
                if (at < 0 && !now.Flag(on)) return;
                var entry = events.Get(Math.Max(at, 0));
                if (at < 0)
                {
                    foreach (var (f, v) in new[] { ("league", i), ("kind", kind), ("14", 0), ("20", -1), ("24", 0), ("28", -1) }) entry.Set(f, v);
                    entry.SetText("name", name);
                }
                if (now.Flag(on)) { var d = date(now); entry.Set("year", d.Year); entry.Set("month", d.Month); entry.Set("day", d.Day); }
                entry.Set("free", now.Flag(on) ? 0 : 1);
                if (at < 0) events.Add(entry); else events.Put(at, entry);
            }
        }
        return events;
    }
}
