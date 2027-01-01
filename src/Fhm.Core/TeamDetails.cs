namespace Fhm.Core;

/// <summary>A number a team has retired or honoured. The player is someone who plays, a retired one, or null.</summary>
public readonly record struct RetiredNumber(int Number, int Year, bool Honoured, Kin? Player);

/// <summary>The less common details of a team: colours, rivals, retired numbers, the arena, farm teams and everybody on the roster at once.</summary>
public sealed class TeamDetails(SaveGame save, int team, Record r)
{
    public static readonly (string Title, (string Field, string Label)[] Colours)[] Colours =
    [
        ("Team colours", [("128", "Primary"), ("v95", "Secondary"), ("v96", "Text")]),
        ("Home kit", [("v97", "Helmet"), ("v98", "Helmet, second"), ("v99", "Jersey"), ("v100", "Jersey, second"), ("v101", "Jersey, third")]),
        ("Away kit", [("48", "Helmet"), ("58", "Helmet, second"), ("18", "Jersey"), ("28", "Jersey, second"), ("38", "Jersey, third")]),
    ];

    private void Store() => save.Teams.Put(team, r);
    public (byte R, byte G, byte B) this[string colour] { get => r.Color(colour); set { r.SetColor(colour, value); Store(); } }

    // ---- retired numbers ----

    /// <summary>In this list the game counts retired players from -1 downwards and those who still play from 0 up.</summary>
    private static Kin At(int link) => link < 0 ? new(true, -1 - link) : new(false, link);
    private static int Link(Kin k) => k.Retired ? -1 - k.Index : k.Index;

    public IReadOnlyList<RetiredNumber> Numbers => [.. r.Root["list45"].Items.Select(i =>
    {
        var who = At(r.Int(i["v1"]));
        return new RetiredNumber(r.Int(i["4a"]), r.Int(i["48"]), r.Int(i["4c"]) != 0, who.Index < (who.Retired ? save.Retired : save.Players).Count ? who : null);
    })];

    private static void Fill(Record on, Func<string, Val> at, RetiredNumber n)
    {
        on.Set(at("48"), n.Year); on.Set(at("4a"), n.Number); on.Set(at("4c"), n.Honoured ? 1 : 0);
        if (n.Player is { } who) on.Set(at("v1"), Link(who));
    }
    public void AddNumber(RetiredNumber n)
    {
        if (n.Player is null) throw new ArgumentException("Choose a player.");
        var item = Record.NewItem(r.Root["list45"]);
        Fill(item, f => item.Root[f], n);
        r.Add(r.Root["list45"], item);
        Store();
    }
    public void SetNumber(int index, RetiredNumber n) { var item = r.Root["list45"].Items[index]; Fill(r, f => item[f], n); Store(); }
    public void RemoveNumber(int index) { r.Remove(r.Root["list45"], index); Store(); }

    // ---- arena ----

    public int Arena { get => r.Int("888") is var a && a >= 0 && a < save.Arenas.Count ? a : -1; set { r.Set("888", value); Store(); } }
    /// <summary>Other teams that play in the same arena.</summary>
    public IEnumerable<int> SharedWith => Arena < 0 ? [] : Enumerable.Range(0, save.Teams.Count).Where(t => t != team && save.Teams.Get(t).Int("888") == Arena);

    /// <summary>Changes the team's arena, and the newest line in its history with it, as the game does.</summary>
    public void EditArena(Action<Record> change)
    {
        if (Arena < 0) return;
        var a = save.Arenas.Get(Arena);
        change(a);
        if (a.Root["list1"].Items.Length > 0)
        {
            // The text goes first, because everything after it moves.
            a.SetText(a.Root["list1"].Items[^1]["8"], a.Text("30") ?? "");
            var now = a.Root["list1"].Items[^1];
            foreach (var (to, from) in new[] { ("2", "6"), ("4", "8"), ("6", "4"), ("10", "c"), ("14", "0"), ("18", "38"), ("19", "10") }) a.Set(now[to], a.Number(from));
        }
        save.Arenas.Put(Arena, a);
    }

    // ---- farm teams ----

    /// <summary>The club this team is a farm team of, or -1.</summary>
    public int Parent => r.Int("4e0");
    public IEnumerable<int> FarmTeams => Enumerable.Range(0, save.Teams.Count).Where(t => save.Teams.Get(t).Int("4e0") == team);

    public string? CantBeFarmOf(int parent)
    {
        if (parent == team) return "A team can't be its own farm team.";
        if (save.Roster.LeagueOf(parent) == save.Roster.LeagueOf(team)) return "Both teams play in the same league.";
        for (int up = parent, n = 0; up >= 0 && n < 10; up = save.Teams.Get(up).Int("4e0"), n++) if (up == team) return "That club is a farm team of this one.";
        return null;
    }

    /// <summary>Makes this the farm team of a club, or of nobody (-1). Players the old club has here go back to it first, as in the game.</summary>
    /// <returns>How many went back.</returns>
    public int SetParent(int parent)
    {
        if (parent == Parent) return 0;
        if (parent >= 0 && CantBeFarmOf(parent) is { } why) throw new InvalidOperationException(why);
        int old = Parent, back = 0;
        if (old >= 0)
        {
            var here = save.Roster.PlayersOf(team).Select(i => new PlayerEdit(save, i)).Where(p => p.Rec.Int("864") == old).ToList();
            if (here.FirstOrDefault(p => save.Roster.Blocked(p) is not null) is { } stuck) throw new InvalidOperationException($"{stuck.FirstName} {stuck.LastName} can't go back to the old club. {save.Roster.Blocked(stuck)}");
            foreach (var p in here) { save.Roster.Move(p, old); back++; }
        }
        r.Set("4e0", parent);
        if (r.Int("4e4") >= 0) r.Set("4e4", -1);
        Store();
        return back;
    }

    // ---- national teams ----

    /// <summary>The team's players and everybody else the club has under contract, farm teams included.</summary>
    private IEnumerable<PlayerEdit> Squad() => save.Roster.PlayersOf(team).Union(save.Roster.OwnedBy(team)).ToList().Select(i => new PlayerEdit(save, i)).Where(p => !p.IsRetired);
    /// <summary>The players national teams may pick, and those they may not.</summary>
    public (int Yes, int No) NationalTeams => Squad().Select(p => p.NationalTeams).ToList() is var all ? (all.Count(y => y), all.Count(y => !y)) : default;
    public void AllowNationalTeams(bool yes) { foreach (var p in Squad()) if (p.NationalTeams != yes) p.NationalTeams = yes; }

    // ---- everybody at once ----

    /// <summary>Everybody the club has under contract who isn't part of an open offer.</summary>
    private List<PlayerEdit> Everybody() => [.. save.Roster.OwnedBy(team).ToList().Select(i => new PlayerEdit(save, i)).Where(p => save.Roster.Blocked(p) is null)];
    public int Contracted => save.Roster.OwnedBy(team).Count();
    /// <returns>How many players were released.</returns>
    public int ReleaseAll() { var all = Everybody(); foreach (var p in all) save.Roster.Release(p, false); return all.Count; }
    /// <returns>How many players retired.</returns>
    public int RetireAll() { var all = Everybody(); foreach (var p in all) p.Retire(); return all.Count; }
}
