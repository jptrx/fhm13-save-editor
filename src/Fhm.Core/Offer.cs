namespace Fhm.Core;

/// <summary>A trade or transfer offer between two teams (trade.dat). Team A makes the offer and, in a transfer, buys the player from team B.</summary>
public sealed class Offer
{
    private const int Open = 0, Completed = 2, Rejected = 3;
    // What accepting changed, so that it can be undone.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SaveGame, Dictionary<int, List<(int Player, byte[] Before)>>> Accepted = [];
    private readonly SaveGame _save;

    public int Index { get; }
    public Record Rec { get; }
    public Offer(SaveGame save, int index) => (_save, Index, Rec) = (save, index, save.Trades.Get(index));
    public static IEnumerable<Offer> All(SaveGame save) => Enumerable.Range(0, save.Trades.Count).Select(i => new Offer(save, i));

    public int TeamA => Rec.Int("9c");
    public int TeamB => Rec.Int("a0");
    public bool IsTrade => Rec.Flag("14");
    public bool IsOpen => Rec.Int("c8") == Open;
    public string Status => Rec.Int("c8") switch { Open => "Open", Completed => "Accepted", Rejected => "Declined", _ => "Closed" };
    public DateOnly? Date { get { int y = Rec.Int("year"), m = Rec.Int("month"), d = Rec.Int("day"); return y is > 0 and < 9999 && m is >= 1 and <= 12 && d >= 1 && d <= DateTime.DaysInMonth(y, m) ? new DateOnly(y, m, d) : null; } }
    private int[] Ids(string list) => [.. Rec.Root[list].Items.Select(i => Rec.Int(i["10"]))];

    /// <summary>What a team gives: players, and players whose rights it holds.</summary>
    public (int[] Players, int[] Rights) From(bool a)
    {
        int[] players = Ids(a ? "a8" : "b0"), rights = Ids(a ? "b8" : "c0");
        if (!a && !IsTrade && Rec.Int("98") is >= 0 and var p && !players.Contains(p)) players = [.. players, p];
        return (players, rights);
    }
    public IEnumerable<int> Players => From(true).Players.Concat(From(false).Players);
    public bool HasPicks => new[] { "18", "28", "38", "48" }.Any(l => Rec.Root[l].Items.Length > 0);
    public bool IsEmpty => !HasPicks && !Players.Any() && From(true).Rights.Length + From(false).Rights.Length == 0;

    public double FeeA { get => Rec.Number("c"); set => Set("c", value); }
    public double FeeB { get => Rec.Number("10"); set => Set("10", value); }
    private void Set(string f, double v) { Rec.Set(f, v); _save.Trades.Put(Index, Rec); _save.Roster.OffersChanged(); }

    /// <summary>Why the offer can't be accepted here, or null.</summary>
    public string? Blocked()
    {
        if (!IsOpen) return "This offer is already settled.";
        if (HasPicks) return "This offer includes draft picks. Accept it in the game, or decline it here.";
        if (IsEmpty) return "Nothing has been put in this offer yet.";
        foreach (var (players, team) in new[] { (From(true).Players, TeamA), (From(false).Players, TeamB) })
            foreach (int p in players)
                if (_save.Players.Get(p) is var r && (r.Flag("4f") || r.Int("864") != team)) return "A player in this offer no longer belongs to the team that offers them.";
        return null;
    }

    /// <summary>Completes the offer: players and rights change teams and the fees are paid.</summary>
    public void Accept()
    {
        if (Blocked() is { } why) throw new InvalidOperationException(why);
        var (a, b) = (From(true), From(false));
        var before = a.Players.Concat(b.Players).Concat(a.Rights).Concat(b.Rights).Distinct().Select(p => (p, _save.Players.Raw(p).ToArray())).ToList();
        Set("c8", Completed);
        foreach (int p in a.Players) _save.Roster.Move(new PlayerEdit(_save, p), TeamB);
        foreach (int p in b.Players) _save.Roster.Move(new PlayerEdit(_save, p), TeamA);
        foreach (int p in a.Rights) _save.Roster.GiveRights(p, TeamB);
        foreach (int p in b.Rights) _save.Roster.GiveRights(p, TeamA);
        _save.Roster.BookFees(Index, new Booking(TeamA, FeeB, FeeA, []), new Booking(TeamB, FeeA, FeeB, []));
        Accepted.GetOrCreateValue(_save)[Index] = before;
    }

    public void Decline()
    {
        if (!IsOpen) throw new InvalidOperationException("This offer is already settled.");
        Set("c8", Rejected);
    }

    /// <summary>Puts the offer back, and the players in it back as they were before it was accepted.</summary>
    public void Undo()
    {
        if (Accepted.TryGetValue(_save, out var all) && all.Remove(Index, out var before))
            foreach (var (p, bytes) in before) _save.Players.Put(p, new Record(bytes, _save.Players.Schema));
        _save.Roster.BookFees(Index);
        _save.Trades.Revert(Index);
        _save.Roster.OffersChanged();
    }
}

/// <summary>A contract the user's team has offered a player and that is still being talked about.</summary>
public sealed class ContractTalk(SaveGame save, int player, int team)
{
    private const int Negotiating = 3;
    public PlayerEdit Player { get; } = new(save, player);
    public int Team => team;

    private static Group? Find(Record r, int team) => PlayerEdit.Contracts(r).FirstOrDefault(c => r.Int(c["52"]) == Negotiating && r.Int(c["4c"]) == team);
    public Group? Contract => Find(Player.Rec, team);

    /// <summary>The players a team is in talks with.</summary>
    public static List<int> All(SaveGame save, int team) => team < 0 ? [] :
        [.. Enumerable.Range(0, save.Players.Count).AsParallel().AsOrdered().Where(i => save.Players.Get(i) is var r && !r.Flag("4f") && Find(r, team) is not null)];

    public int Salary(int year = 0) => Contract is { } c && PlayerEdit.SalarySlots(c) is var s && year * 2 < s.Length ? Math.Max(0, Player.Rec.Int(s[year * 2]["v1"])) : 0;
    public int Years => Contract is { } c ? PlayerEdit.SalarySlots(c).Where((_, i) => i % 2 == 0).TakeWhile(s => Player.Rec.Int(s["v1"]) != -1).Count() : 0;
    /// <summary>What the player asks per year.</summary>
    public int Asked => Math.Max(0, Player.Rec.Int("628"));

    /// <summary>The player signs for this salary and number of years; a free agent joins the team, one who is under contract with it gets an extension of the running contract.</summary>
    public void Accept(int salary, int years)
    {
        if (Contract is null) throw new InvalidOperationException("There is no open contract offer.");
        bool free = Roster.IsFreeAgent(Player);
        if (!free && Player.Rec.Int("864") != team) throw new InvalidOperationException("This player is under contract with another club.");
        Withdraw();
        if (free) save.Roster.Sign(Player, team, years);
        var c = Player.Contract!;
        var slots = PlayerEdit.SalarySlots(c);
        int from = Player.Rec.Int(c["6a"]);
        if (!free) while (from * 2 + 2 < slots.Length && Player.Rec.Int(slots[from * 2]["v1"]) != -1) from++;   // the new years follow the running ones
        for (int y = 0; y < years && (from + y) * 2 + 1 < slots.Length; y++)
        {
            Player.Rec.Set(slots[(from + y) * 2]["v1"], salary);
            if (free && Player.Rec.Int(slots[(from + y) * 2 + 1]["v1"]) != -1) Player.Rec.Set(slots[(from + y) * 2 + 1]["v1"], salary);
        }
        if (free && Player.Rec.Int(c["20"]) > 0) Player.Rec.Set(c["20"], salary);
        Player.Commit();
    }

    /// <summary>Ends the talks without a deal.</summary>
    public void Withdraw()
    {
        var r = Player.Rec;
        for (int i = r.Root["list3"].Items.Length - 1; i >= 0; i--)
            if (r.Root["list3"].Items[i]["s324800"].Items[0] is var c && r.Int(c["52"]) == Negotiating && r.Int(c["4c"]) == team) r.Remove(r.Root["list3"], i);
        Roster.Renumber(r);
        Player.Commit();
    }
}
