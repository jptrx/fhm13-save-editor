namespace Fhm.Core;

public enum Spot { Goalie, LeftDefence, RightDefence, LeftWing, Centre, RightWing, Forward, Defence, Any }

/// <summary>A line or unit: where its places are stored in the team and what each place is called.</summary>
public sealed record LineUnit(string Title, string List, int First, Spot[] Spots)
{
    public string Label(int i) => Spots[i] switch
    {
        Spot.LeftDefence => "Left defence", Spot.RightDefence => "Right defence", Spot.LeftWing => "Left wing", Spot.Centre => "Centre", Spot.RightWing => "Right wing",
        Spot.Goalie => i == 0 ? "Starter" : "Backup", Spot.Forward => $"Forward {Spots.Take(i + 1).Count(s => s == Spot.Forward)}", Spot.Defence => "Defence", _ => $"Skater {i + 1}",
    };
}

/// <summary>A team's lines, as the game stores them: player ids by place, a lock per place, and a "dressed" flag on each player.</summary>
public sealed class Lineup
{
    private const Spot G = Spot.Goalie, LD = Spot.LeftDefence, RD = Spot.RightDefence, LW = Spot.LeftWing, C = Spot.Centre, RW = Spot.RightWing, F = Spot.Forward, S = Spot.Any;
    private static readonly string[] Nth = ["1st", "2nd", "3rd", "4th"];
    private static LineUnit[] Units(string title, string list, int count, params Spot[] spots) =>
        [.. Enumerable.Range(0, count).Select(i => new LineUnit(count == 1 ? title : $"{Nth[i]} {title}", list, i * spots.Length, spots))];

    /// <summary>Who dresses: 5-on-5 lines and goalies.</summary>
    public static readonly LineUnit[] Main = [.. Units("line", "list7", 4, LW, C, RW), .. Units("defence pair", "list8", 4, LD, RD), .. Units("Goalies", "list19", 1, G, G)];
    public static readonly LineUnit[] Special =
    [
        .. Units("power play, 5 on 4", "list9", 2, LW, C, RW, LD, RD), .. Units("power play, 5 on 3", "list10", 2, LW, C, RW, LD, RD), .. Units("power play, 4 on 3", "list15", 2, LW, C, LD, RD),
        .. Units("penalty kill, 4 on 5", "list11", 3, F, F, LD, RD), .. Units("penalty kill, 3 on 5", "list12", 2, F, LD, RD), .. Units("penalty kill, 3 on 4", "list16", 2, F, LD, RD),
        .. Units("4 on 4", "list13", 2, LW, C, LD, RD), .. Units("3 on 3", "list14", 2, F, F, Spot.Defence), .. Units("Extra attackers", "list17", 1, S, S, S, S, S), .. Units("Shootout", "list18", 1, S, S, S, S, S),
    ];
    private static readonly HashSet<string> MainLists = [.. Main.Select(u => u.List)];
    private static string Locks(string list) => "list" + (int.Parse(list[4..]) + 42);

    private readonly SaveGame _save;
    private readonly int _team;
    private readonly Record _rec;
    public Lineup(SaveGame save, int team, Record rec) => (_save, _team, _rec) = (save, team, rec);

    public int this[LineUnit u, int i] => u.First + i < _rec.Root[u.List].Items.Length ? _rec.Int(_rec.Root[u.List].Items[u.First + i]["10"]) : -1;
    private void Write(string list, int at, int player, bool locked)
    {
        if (at >= _rec.Root[list].Items.Length) return;
        _rec.Set(_rec.Root[list].Items[at]["10"], player);
        if (_rec.Root[Locks(list)].Items is var locks && at < locks.Length) _rec.Set(locks[at]["v1"], locked ? 1 : 0);
    }

    /// <summary>Everyone who can play: on the active roster, healthy, not retired.</summary>
    public List<PlayerEdit> Available() => [.. _save.Roster.PlayersOf(_team).Select(i => new PlayerEdit(_save, i)).Where(CanPlay)];
    private static bool CanPlay(PlayerEdit p) => !p.Rec.Flag("4f") && !p.IsInjured && p.Rec.Int("86c") == 0;
    /// <summary>The players in the 5-on-5 lines and in goal; only they can play on special teams.</summary>
    public HashSet<int> Dressed() => [.. MainLists.SelectMany(l => _rec.Root[l].Items.Select(i => _rec.Int(i["10"]))).Where(p => p >= 0)];
    public const int MostDressed = 20;

    /// <summary>
    /// Puts a player in a place (-1 empties it) and locks it, so the game's automatic line builder keeps the choice.
    /// Someone who already has another place in the same lines swaps with whoever was here.
    /// </summary>
    public void Set(LineUnit u, int i, int player)
    {
        int was = this[u, i];
        if (player == was) return;
        if (player >= 0)
        {
            bool main = MainLists.Contains(u.List);
            var others = main ? MainLists.SelectMany(l => Enumerable.Range(0, _rec.Root[l].Items.Length).Select(k => (List: l, At: k)))
                : Enumerable.Range(u.First, u.Spots.Length).Select(k => (List: u.List, At: k));
            foreach (var (list, at) in others.ToList())
                if ((list, at) != (u.List, u.First + i) && at < _rec.Root[list].Items.Length && _rec.Int(_rec.Root[list].Items[at]["10"]) == player) Write(list, at, was, was >= 0);
        }
        Write(u.List, u.First + i, player, player >= 0);
        Store();
    }

    public void Clear()
    {
        foreach (var u in Main.Concat(Special)) for (int i = 0; i < u.Spots.Length; i++) Write(u.List, u.First + i, -1, false);
        Store();
    }

    /// <summary>Fills the empty places with the best players left, first the 5-on-5 lines and goalies, then the other units.</summary>
    public void Fill()
    {
        var all = Available();
        var used = Dressed();
        void FillUnits(IEnumerable<LineUnit> units, Func<LineUnit, HashSet<int>> taken, Func<PlayerEdit, Spot, double> score, Func<PlayerEdit, bool> eligible, int most)
        {
            foreach (var u in units)
                foreach (int i in Enumerable.Range(0, u.Spots.Length).Where(i => this[u, i] < 0 && u.First + i < _rec.Root[u.List].Items.Length).OrderBy(i => u.Spots[i] == Spot.Centre ? 0 : 1))
                {
                    var not = taken(u);
                    if (not.Count >= most) return;
                    var best = all.Where(p => !not.Contains(p.Index) && eligible(p) && Fits(p, u.Spots[i])).MaxBy(p => score(p, u.Spots[i]));
                    if (best is null) continue;
                    Write(u.List, u.First + i, best.Index, false);
                    not.Add(best.Index);
                }
        }
        FillUnits(Main.Where(u => u.List == "list19"), _ => used, (p, _) => p.Rec.Number("670"), _ => true, int.MaxValue);
        // Three pairs and four lines make the usual twenty.
        FillUnits(Main.Where(u => u.List == "list8" && u.First < 6), _ => used, Even, _ => true, MostDressed);
        FillUnits(Main.Where(u => u.List == "list7"), _ => used, Even, _ => true, MostDressed);

        used = Dressed();
        foreach (var list in Special.GroupBy(u => u.List))
        {
            bool attack = list.Key is "list9" or "list10" or "list15" or "list17" or "list18", defend = list.Key is "list11" or "list12" or "list16";
            var inList = new HashSet<int>(list.SelectMany(u => Enumerable.Range(0, u.Spots.Length).Select(i => this[u, i])).Where(p => p >= 0));
            FillUnits(list, _ => inList, (p, s) => Even(p, s) + (attack ? Average(p, 0x2c0, 0x2c6) : defend ? Average(p, 0x2c7, 0x2cd) : 0), p => used.Contains(p.Index), int.MaxValue);
            // With a short bench a second unit reuses players from the first.
            foreach (var u in list) FillUnits([u], _ => [.. Enumerable.Range(0, u.Spots.Length).Select(i => this[u, i])], Even, p => used.Contains(p.Index), int.MaxValue);
        }
        Store();
    }

    private static double Average(PlayerEdit p, int from, int to) => Enumerable.Range(from, to - from + 1).Average(f => p.Rec.Number(f.ToString("x")));
    private static bool IsForward(PlayerEdit p) => p.Rec.Int("38") >= 3;
    private static bool Fits(PlayerEdit p, Spot s) => s switch
    {
        Spot.Goalie => p.Rec.Int("38") == 0,
        Spot.LeftDefence or Spot.RightDefence or Spot.Defence => p.Rec.Int("38") is 1 or 2,
        Spot.Any => p.Rec.Int("38") > 0,
        _ => IsForward(p),
    };
    private static double Even(PlayerEdit p, Spot s) => p.Rec.Number("670") * (s <= Spot.RightWing ? 0.6 + 0.02 * p.PositionRating((int)s) : 1);

    /// <summary>Empties special-team places of players who no longer dress, and marks who dresses.</summary>
    private void Store()
    {
        var dressed = Dressed();
        foreach (var u in Special)
            for (int i = 0; i < u.Spots.Length; i++)
                if (this[u, i] is >= 0 and var p && !dressed.Contains(p)) Write(u.List, u.First + i, -1, false);
        _save.Teams.Put(_team, _rec);
        foreach (int i in _save.Roster.PlayersOf(_team).ToList())
        {
            var r = _save.Players.Get(i);
            if (r.Flag("870") == dressed.Contains(i)) continue;
            r.Set("870", dressed.Contains(i) ? 1 : 0);
            _save.Players.Put(i, r);
        }
    }

    /// <summary>What's missing for the lines to be usable in a game.</summary>
    public string Summary()
    {
        var d = Dressed();
        if (d.Count == 0) return "No lines set.";
        int skaters = Main.Where(u => u.List != "list19").Sum(u => Enumerable.Range(0, u.Spots.Length).Count(i => this[u, i] >= 0)), goalies = d.Count - skaters;
        string s = $"{skaters} skaters and {goalies} {(goalies == 1 ? "goalie" : "goalies")} dressed.";
        if (d.Count > MostDressed) s += $" The usual limit is {MostDressed}.";
        var out_ = d.Where(p => !CanPlay(new PlayerEdit(_save, p)) || _save.Players.Get(p).Int("80") != _team).ToList();
        return out_.Count == 0 ? s : s + " Can't play: " + string.Join(", ", out_.Select(p => new PlayerEdit(_save, p)).Select(p => $"{p.FirstName} {p.LastName}")) + ".";
    }
}
