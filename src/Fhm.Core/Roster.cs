using System.Buffers.Binary;

namespace Fhm.Core;

/// <summary>
/// Moves players between teams and signs free agents. The game rebuilds its rosters from the players when a league is loaded,
/// so the player's own team fields, contract and league rights decide everything; teams only need stale references removed.
/// </summary>
public sealed partial class Roster
{
    private const double NoDate = long.MinValue;
    // Top-level lists in teams.dat that hold player ids: line slots, special-role slots with their "locked" flags, and saved scratch lists.
    private static readonly string[] LineSlots = [.. Enumerable.Range(62, 17).Select(i => "list" + i)], RoleSlots = [.. Enumerable.Range(7, 13).Select(i => "list" + i)],
        RoleLocks = [.. Enumerable.Range(49, 13).Select(i => "list" + i)], IdLists = ["list28", "list29", "list30"], Captains = ["928", "92c", "930"];

    private readonly SaveGame _save;
    private readonly int[] _slots;
    private readonly List<int> _team = [], _owner = [];   // by player, kept up to date
    private Dictionary<int, LeagueTerms>? _terms;

    /// <summary>How contracts look in a league: the type its teams use, what they pay, and whether cap hits and a separate minor-league salary are stored.</summary>
    private sealed record LeagueTerms(int Type, int Level, int Salary, bool StoresCapHit, bool OneWay);

    internal Roster(SaveGame save)
    {
        _save = save;
        _slots = save.Players.Slots("80", "864", "868", "75a", "4f");
        for (int i = 0; i < save.Players.Count; i++) Track(i);
        save.Players.Changed += Track;
    }

    private void Track(int i)
    {
        if (i >= _save.Players.Count) { _team.RemoveAt(i); _owner.RemoveAt(i); _buyouts.Remove(i); return; }
        if (i == _team.Count) { _team.Add(-1); _owner.Add(-1); }
        Span<int> at = stackalloc int[5];
        Locate(i, at, out var d);
        (_team[i], _owner[i]) = (I32(d, at[0]), I32(d, at[1]));
        if (_buyouts.TryGetValue(i, out var b) && b.Team == _owner[i]) _buyouts.Remove(i);   // the release was undone
    }

    /// <summary>The players who play for a team.</summary>
    public IEnumerable<int> PlayersOf(int team) => Enumerable.Range(0, _team.Count).Where(i => _team[i] == team);
    /// <summary>The players a club has under contract, wherever they play.</summary>
    public IEnumerable<int> OwnedBy(int team) => Enumerable.Range(0, _owner.Count).Where(i => _owner[i] == team);

    // ---- questions ----

    public int LeagueOf(int team) => _save.Teams.Get(team).Int("824");
    /// <summary>The clubs a farm team works for.</summary>
    private int[] Parents(int team) { var t = _save.Teams.Get(team); return [t.Int("4e0"), t.Int("4e4")]; }

    /// <summary>Why this player can't change teams, or null when it's fine.</summary>
    public string? Blocked(PlayerEdit p) =>
        p.Rec.Flag("4f") ? "Retired players can't join a team." :
        Offered.Contains(p.Index) ? "This player is part of an open trade or transfer offer. Settle it on the Offers tab first." : null;

    /// <summary>Players named in open trade and transfer offers.</summary>
    public IReadOnlySet<int> Offered => _offered ??= Offer.All(_save).Where(o => o.IsOpen).SelectMany(o => o.Players).ToHashSet();
    private HashSet<int>? _offered;
    internal void OffersChanged() => _offered = null;
    public static bool IsFreeAgent(PlayerEdit p) => p.Rec.Int("864") == -1;

    /// <summary>True if the move only assigns the player between a club and its own farm team, under the same contract.</summary>
    public bool IsAssignment(PlayerEdit p, int team)
    {
        int owner = p.Rec.Int("864");
        return owner >= 0 && (team == owner || Parents(team).Contains(owner));
    }

    /// <summary>Teams that take part in a league that has players, by league.</summary>
    public ILookup<int, int> ActiveTeams()
    {
        var used = _team.ToHashSet();
        var teams = Enumerable.Range(0, _save.Teams.Count).Select(i => (Index: i, Rec: _save.Teams.Get(i))).Where(t => t.Rec.Int("824") >= 0 && t.Rec.Flag("808")).ToList();
        var leagues = teams.Where(t => used.Contains(t.Index)).Select(t => t.Rec.Int("824")).ToHashSet();
        return teams.Where(t => leagues.Contains(t.Rec.Int("824"))).ToLookup(t => t.Rec.Int("824"), t => t.Index);
    }

    // ---- actions ----

    public void Move(PlayerEdit p, int team)
    {
        Require(p, freeAgent: false);
        if (team == p.Rec.Int("80")) return;
        if (IsAssignment(p, team))
        {
            int owner = p.Rec.Int("864");
            Join(p, team, owner);
            p.Commit();
            return;
        }
        int from = p.Rec.Int("864");
        if (p.Rec.Root["list5"].Items.Any(e => p.Rec.Int(e["v2"]) == from)) SetRights(p.Rec, from, -2);
        Join(p, team, team);
        // The running contract, and an extension that starts later, go along to the new team.
        foreach (var c in PlayerEdit.Contracts(p.Rec)) if (p.Rec.Int(c["52"]) is 0 or 1 && p.Rec.Int(c["4c"]) == from) p.Rec.Set(c["4c"], team);
        SetRights(p.Rec, team, team);
        p.Commit();
    }

    /// <summary>Signs a free agent for the lowest usual salary in the team's league.</summary>
    public void Sign(PlayerEdit p, int team, int years = 1)
    {
        Require(p, freeAgent: true);
        var terms = Terms(LeagueOf(team));
        Join(p, team, team);
        SetRights(p.Rec, team, team);
        p.Rec.Set("628", -1); p.Rec.Set("7f8", -1); p.Rec.Set("17e", 1);

        var list = p.Rec.Root["list3"];
        var item = Record.NewItem(list);
        Val F(string f) => item.Root["s324800"].Items[0][f];
        void Set(string f, double v) => item.Set(F(f), v);
        Set("48", list.Items.Length); Set("4c", team); Set("54", terms.Type);
        Set("year", _save.Today.Year); Set("month", _save.Today.Month); Set("day", _save.Today.Day);
        Set("40", NoDate);
        Set("68", 14); Set("6c", terms.Level);
        foreach (var f in new[] { "58", "70", "84", "88", "14", "30", "b4" }) Set(f, -1);
        foreach (var f in new[] { "83", "94", "b1" }) Set(f, 1);
        Set("38", 65535); Set("a0", 255); Set("b0", 255);
        Set("20", terms.StoresCapHit ? terms.Salary : 0);
        for (int i = 0; i < 28; i++)
        {
            var slot = Record.NewItem(F("list1"));
            slot.Set("v1", i < years * 2 && (i % 2 == 0 || !terms.OneWay) ? terms.Salary : -1);
            item.Add(F("list1"), slot);
        }
        p.Rec.Add(p.Rec.Root["list3"], item);
        p.Commit();
    }

    private void Require(PlayerEdit p, bool freeAgent)
    {
        if (Blocked(p) is { } why) throw new InvalidOperationException(why);
        if (IsFreeAgent(p) != freeAgent) throw new InvalidOperationException(freeAgent ? "The player already has a team." : "The player has no team to move from.");
    }

    /// <summary>What the game resets when a player changes teams.</summary>
    private void Join(PlayerEdit p, int team, int owner)
    {
        var r = p.Rec;
        bool newOwner = owner != r.Int("864");
        r.Set("80", team); r.Set("864", owner); r.Set("868", owner);
        r.Set("870", 0);
        foreach (var f in new[] { "160", "161", "162", "163", "164" }) r.Set(f, 0);
        if (r.Root["opt18"].Items is [var use])
        {
            foreach (var f in new[] { "v2", "v3", "v4", "v5", "v6", "v7", "a", "b" }) r.Set(use[f], 0);
            foreach (var f in new[] { "e", "10", "12", "14", "16", "18", "1a", "1c" }) r.Set(use[f], 2);
        }
        if (newOwner)
        {
            r.Set("7c4", -1); r.Set("7c8", 0); r.Set("7d0", NoDate); r.Set("7d8", 0); r.Set("7e0", 0);
            foreach (var f in new[] { "7f0", "7f2", "7f4", "7f6" }) r.Set(f, 9999);
            if (r.Int("86c") == 3) r.Set("86c", 0);
        }
        r.Set("75a", FreeJersey(p.Index, team, r.Int("75a"), r.Int("38") == 0));
    }

    /// <summary>Which team holds the player in the team's league; -2 is what the game stores for "nobody".</summary>
    private void SetRights(Record r, int team, int holder)
    {
        int league = LeagueOf(team);
        if (holder >= 0 && !KeepsRights(league)) return;
        SetHolder(r, league, holder);
    }

    /// <summary>Only some leagues, such as the NHL, keep rights; elsewhere the game doesn't record who has them.</summary>
    public bool KeepsRights(int league) => _save.Leagues.Get(league).Int("63a") is var rules && rules < _save.Rules.Count && _save.Rules.Get(rules).Flag("210");

    internal void SetHolder(Record r, int league, int holder)
    {
        if (holder < 0) holder = -2;
        var entry = r.Root["list5"].Items.FirstOrDefault(e => r.Int(e["v1"]) == league);
        if (entry is not null) { r.Set(entry["v2"], holder); return; }
        if (holder < 0) return;
        var item = Record.NewItem(r.Root["list5"]);
        item.Set("v1", league); item.Set("v2", holder);
        r.Add(r.Root["list5"], item);
    }

    private int FreeJersey(int player, int team, int wanted, bool goalie)
    {
        var taken = new HashSet<int> { 0, 99 };
        var t = _save.Teams.Get(team);
        foreach (var n in t.Root["list45"].Items) taken.Add(t.Int(n["4a"]));   // retired numbers
        Span<int> at = stackalloc int[5];
        foreach (int i in PlayersOf(team))
        {
            if (i == player) continue;
            Locate(i, at, out var d);
            taken.Add(BinaryPrimitives.ReadUInt16BigEndian(d[at[3]..]));
        }
        if (!taken.Contains(wanted)) return wanted;
        var order = goalie ? Enumerable.Range(30, 12).Concat(Enumerable.Range(1, 98)) : Enumerable.Range(10, 89).Concat(Enumerable.Range(2, 8));
        return order.FirstOrDefault(n => !taken.Contains(n), wanted);
    }

    private LeagueTerms Terms(int league)
    {
        if (_terms is null)
        {
            var leagueOf = Enumerable.Range(0, _save.Teams.Count).Select(LeagueOf).ToArray();
            var seen = Enumerable.Range(0, _save.Players.Count).AsParallel().Select(i =>
            {
                Span<int> at = stackalloc int[5];
                var d = _save.Players.Original(i);
                Walker.Locate(d, _save.Players.Schema.Fields, _slots, at);
                int owner = I32(d, at[1]);
                if (owner < 0 || leagueOf[owner] < 0) return default;
                var r = new Record(d.ToArray(), _save.Players.Schema);
                return PlayerEdit.ActiveContract(r) is not { } c ? default : (League: leagueOf[owner], Terms: new LeagueTerms(
                    r.Int(c["54"]), r.Int(c["6c"]), r.Int(PlayerEdit.SalarySlots(c)[r.Int(c["6a"]) * 2]["v1"]), r.Int(c["20"]) > 0,
                    r.Int(PlayerEdit.SalarySlots(c)[r.Int(c["6a"]) * 2 + 1]["v1"]) == -1));
            }).Where(c => c.Terms is not null).ToLookup(c => c.League, c => c.Terms);
            _terms = seen.ToDictionary(s => s.Key, s =>
            {
                static int Usual(IEnumerable<int> v) => v.GroupBy(x => x).MaxBy(g => g.Count())!.Key;
                int type = Usual(s.Select(c => c.Type));
                var same = s.Where(c => c.Type == type).ToList();
                int rules = _save.Leagues.Get(s.Key).Int("63a"), min = rules < _save.Rules.Count ? _save.Rules.Get(rules).Int("14") : 0;
                return new LeagueTerms(type, Usual(same.Select(c => c.Level)), type == 0 ? Math.Max(min, same.Min(c => c.Salary)) : Usual(same.Select(c => c.Salary)), same.Any(c => c.StoresCapHit), same.Count(c => c.OneWay) * 2 > same.Count);
            });
        }
        return _terms.GetValueOrDefault(league, new LeagueTerms(0, 2, 1000, false, false));
    }

    // ---- teams ----

    /// <summary>
    /// Removes players from the lines, captaincies and social groups of teams they left, and books buyouts and fees.
    /// Returns the teams as they were, so that this can be redone on every save.
    /// </summary>
    internal List<(int Index, Record Before)> TidyTeams()
    {
        var gone = new Dictionary<int, HashSet<int>>();
        Span<int> at = stackalloc int[5];
        foreach (int i in _save.Players.EditedIndexes)
        {
            var old = _save.Players.Original(i);
            Walker.Locate(old, _save.Players.Schema.Fields, _slots, at);
            var teams = new HashSet<int> { I32(old, at[0]), I32(old, at[1]), I32(old, at[2]) };
            if (_team[i] == I32(old, at[0]) && _owner[i] == I32(old, at[1])) continue;
            teams.Remove(-1); teams.Remove(_team[i]);
            foreach (int t in teams) (gone.TryGetValue(t, out var g) ? g : gone[t] = []).Add(i);
        }
        var before = new List<(int, Record)>();
        foreach (int team in gone.Keys.Union(Bookings().Select(b => b.Team)).ToList())
        {
            before.Add((team, _save.Teams.Get(team)));
            var r = _save.Teams.Get(team);
            foreach (int p in gone.GetValueOrDefault(team, [])) Forget(r, p);
            foreach (var b in Bookings().Where(b => b.Team == team)) b.ApplyTo(r);
            _save.Teams.Put(team, r);
        }
        return before;
    }

    internal static void Forget(Record t, int player)
    {
        foreach (var f in Captains) if (t.Int(f) == player) t.Set(f, -1);
        foreach (var f in LineSlots)
        {
            // The game moves the others up and leaves the last place empty.
            var s = t.Root[f].Items.Select(i => i["ffffffff"]).ToArray();
            var ids = s.Select(v => t.Int(v)).Where(v => v != player).ToArray();
            for (int i = 0; i < s.Length; i++) t.Set(s[i], i < ids.Length ? ids[i] : -1);
        }
        for (int l = 0; l < RoleSlots.Length; l++)
        {
            Group[] slots = t.Root[RoleSlots[l]].Items, locks = t.Root[RoleLocks[l]].Items;
            for (int i = 0; i < slots.Length; i++)
                if (t.Int(slots[i]["10"]) == player) { t.Set(slots[i]["10"], -1); if (i < locks.Length) t.Set(locks[i]["v1"], 0); }
        }
        foreach (var f in new[] { "list91", "list92" }) foreach (var line in t.Root[f].Items) Empty(line["list1"].Items);
        Empty(t.Root["list93"].Items);
        void Empty(Group[] places) { foreach (var s in places) if (t.Int(s["ffffffff"]) == player) { t.Set(s["ffffffff"], -1); t.Set(s["v1"], 0); } }

        foreach (var f in IdLists) RemoveFrom(t, () => t.Root[f], "ffffffff", player);
        RemoveFrom(t, () => t.Root["list89"], "5c", player);

        Val Groups() => t.Root["s872b70"].Items[0]["list1"];
        for (int g = Groups().Items.Length - 1; g >= 0; g--)
        {
            if (!RemoveFrom(t, () => Groups().Items[g]["list1"], "10", player)) continue;
            var group = Groups().Items[g];
            if (t.Int(group["14"]) == player) t.Set(group["14"], -1);
            if (group["list1"].Items.Length < (t.Int(group["v2"]) == 6 ? 3 : 2)) t.Remove(Groups(), g);
        }
    }

    private static bool RemoveFrom(Record t, Func<Val> list, string id, int player)
    {
        bool any = false;
        for (int i = list().Items.Length - 1; i >= 0; i--) if (t.Int(list().Items[i][id]) == player) { t.Remove(list(), i); any = true; }
        return any;
    }

    // ---- helpers ----

    private void Locate(int i, Span<int> at, out ReadOnlySpan<byte> d) { d = _save.Players.Raw(i); Walker.Locate(d, _save.Players.Schema.Fields, _slots, at); }
    private static int I32(ReadOnlySpan<byte> d, int o) => BinaryPrimitives.ReadInt32BigEndian(d[o..]);
}
