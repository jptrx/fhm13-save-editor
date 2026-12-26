namespace Fhm.Core;

/// <summary>Edits one player and keeps the values the game derives from the attributes in step.</summary>
public sealed class PlayerEdit
{
    public static readonly string[] Positions = ["G", "LD", "RD", "LW", "C", "RW"];
    private readonly SaveGame _save;
    private readonly RatingInput _originalInput;
    private readonly double _storedAbility, _storedPotential, _storedRole, _storedFutureRole;
    private readonly Dictionary<string, int> _chosenPotential;   // what was set by hand, before the floor below is applied
    public int Index { get; }
    public Record Rec { get; private set; }

    public PlayerEdit(SaveGame save, int index)
    {
        (_save, Index) = (save, index);
        Rec = save.Players.Get(index);
        // Derived values are always worked out from the player as it was in the save, so repeated edits don't drift.
        var o = new Record(save.Players.Original(index).ToArray(), save.Players.Schema);
        _originalInput = Input(o);
        _chosenPotential = new[] { "300", "2fc", "304" }.ToDictionary(f => f, f => Rec.Int(f));
        (_storedAbility, _storedPotential, _storedRole, _storedFutureRole) = (o.Number("670"), o.Number("678"), o.Number("8a4"), o.Number("8a6"));
    }

    public string FirstName => _save.Names[Rec.Int("18")];
    public string LastName => _save.Names[Rec.Int("1c")];

    private RatingInput Input(Record r)
    {
        var a = new byte[0x2fa - 0x2c0];
        for (int f = 0x2c0; f <= 0x2f9; f++) a[f - 0x2c0] = (byte)r.Int(f.ToString("x"));
        var born = Birthday(r);
        int role = r.Int("5fc"), days = _save.Today.DayNumber - born.DayNumber;
        return new RatingInput
        {
            Attr = a, Position = r.Int("38"), DefPotential = r.Int("2fc"), OffPotential = r.Int("300"), GoaliePotential = r.Int("304"),
            AgeMonths = Math.Max(0, (int)(days / 30.5 + 0.5)), AgeYears = AgeOn(born, _save.Today), PrimeMonths = r.Int("12a"),
            EnforcerRole = role >= 0 && role < _save.Roles.Length && _save.Roles[role].Code.Contains("Enf"),
        };
    }

    public static DateOnly Birthday(Record r)
    {
        int y = r.Int("year"), m = r.Int("month"), d = r.Int("day");
        return y is < 1 or > 9998 || m is < 1 or > 12 || d < 1 ? new DateOnly(1900, 1, 1) : new DateOnly(y, m, Math.Min(d, DateTime.DaysInMonth(y, m)));
    }
    public static int AgeOn(DateOnly born, DateOnly today) => today.Year - born.Year - (today.DayOfYear < born.DayOfYear && (today.Month, today.Day).CompareTo((born.Month, born.Day)) < 0 ? 1 : 0);

    public Group[] PositionRatings => Rec.Root["list1"].Items;
    public int PositionRating(int p) => p * 2 < PositionRatings.Length ? Rec.Int(PositionRatings[p * 2]["v1"]) : 0;
    public void SetPositionRating(int p, int value) { Rec.Set(PositionRatings[p * 2]["v1"], value); Commit(); }

    public void Set(string field, double value)
    {
        Rec.Set(field, value);
        if (_chosenPotential.ContainsKey(field)) _chosenPotential[field] = (int)value;
        Commit();
    }
    public void Set(Val v, double value) { Rec.Set(v, value); Commit(); }

    public void SetName(bool first, string value)
    {
        value = value.Trim();
        string field = first ? "18" : "1c";
        if (value.Length == 0 || value == _save.Names[Rec.Int(field)]) return;
        Rec.Set(field, _save.Names.GetOrAdd(value, Rec.Int(field)));
        Commit();
    }

    public void SetBirthday(DateOnly d)
    {
        Rec.Set("year", d.Year); Rec.Set("month", d.Month); Rec.Set("day", d.Day);
        Commit();
    }

    public bool IsInjured => Rec.Int("874") != -1;
    /// <summary>What the injury is called, or null when healthy.</summary>
    public string? Injury => !IsInjured ? null : _save.Injuries.GetValueOrDefault(Rec.Int("874"), "unknown injury");

    /// <summary>Clears the injury the way the game does when a player recovers, and takes the player off injured reserve.</summary>
    public void Heal()
    {
        if (!IsInjured) return;
        const int noDate = 2415021;   // what the game stores for healthy players (1 January 1900)
        Rec.Set("874", -1); Rec.Set("878", 0); Rec.Set("50#2", noDate);
        foreach (var f in new[] { "568", "569", "56a", "570" }) Rec.Set(f, 0);
        Rec.Set("56c", -1);
        if (Rec.Int("86c") == 1) Rec.Set("86c", 0);
        Commit();
    }

    /// <summary>The game's special abilities, by the number it stores.</summary>
    public static readonly string[] SpecialAbilities =
    [
        "Behind the Net", "Big Hitter", "Blind in Left Eye", "Blind in Right Eye", "Charismatic", "Elusive", "Erratic", "Faceoff Cheater", "Goalie Shooter",
        "Hatchet Man", "Homebody", "Infuriating", "Intimidator", "Iron Man", "Knockout Power", "Malcontent", "Plays Through Pain", "Rebounder", "Resilient",
        "Sharp Elbows", "Skilled Fighter", "Soft Passer", "Suitcase", "Unmovable Object", "Wild Card", "Great Deke",
    ];
    public const int MaxAbilities = 3;
    public int[] Abilities => [.. Rec.Root["list25"].Items.Select(i => Rec.Int(i["10"]))];
    public void SetAbilities(IEnumerable<int> values)
    {
        while (Rec.Root["list25"].Items.Length > 0) Rec.Remove(Rec.Root["list25"], 0);
        foreach (int v in values.Where(v => v >= 0).Distinct().Take(MaxAbilities))
        {
            var item = Record.NewItem(Rec.Root["list25"]);
            item.Set("10", v);
            Rec.Add(Rec.Root["list25"], item);
        }
        Commit();
    }

    /// <summary>The contract that is currently running, if any (status 0; a player never has more than one).</summary>
    public Group? Contract => ActiveContract(Rec);
    internal static IEnumerable<Group> Contracts(Record r) => r.Root["list3"].Items.Select(i => i["s324800"].Items[0]);
    internal static Group? ActiveContract(Record r) => Contracts(r).FirstOrDefault(c => r.Int(c["52"]) == 0);

    /// <summary>Salary slots of a contract: one (major, minor) pair per year, -1 when unused.</summary>
    public static Group[] SalarySlots(Group contract) => contract["list1"].Items;

    /// <summary>Recalculates everything the game would derive from the edited values, then stores the record.</summary>
    internal void Commit()
    {
        int best = 0, primary = -1;
        for (int i = 0; i < Positions.Length; i++) if (PositionRating(i) > best) (best, primary) = (PositionRating(i), i);
        Rec.Set("38", primary);

        var now = Input(Rec);
        // Like the in-game editor: potential can't be lower than what the player already is.
        bool changed = !now.Attr.AsSpan().SequenceEqual(_originalInput.Attr);
        Rec.Set("300", Math.Max(_chosenPotential["300"], changed ? Ratings.Offensive(now) : 0));
        Rec.Set("2fc", Math.Max(_chosenPotential["2fc"], changed ? Ratings.Defensive(now) : 0));
        Rec.Set("304", Math.Max(_chosenPotential["304"], changed ? Ratings.Goaltending(now) : 0));
        now = Input(Rec);
        // Apply the change the formula predicts to the stored value; untouched players keep their exact numbers.
        double ability = Math.Max(0, _storedAbility + Ratings.Ability(now) - Ratings.Ability(_originalInput));
        double potential = Math.Max(ability, _storedPotential + Ratings.Potential(now) - Ratings.Potential(_originalInput));
        bool same = Ratings.Ability(now) == Ratings.Ability(_originalInput) && Ratings.Potential(now) == Ratings.Potential(_originalInput);
        Rec.Set("670", same ? _storedAbility : ability);
        Rec.Set("678", same ? _storedPotential : potential);
        var (c0, f0) = Ratings.RoleScores(_originalInput);
        var (c1, f1) = Ratings.RoleScores(now);
        Rec.Set("8a4", c0 > 0 && c1 != c0 ? Math.Clamp((int)(_storedRole * c1 / c0), 0, 65535) : _storedRole);
        Rec.Set("8a6", f0 > 0 && f1 != f0 ? Math.Clamp((int)(_storedFutureRole * f1 / f0), 0, 65535) : _storedFutureRole);
        _save.Players.Put(Index, Rec);
    }

    public void Revert()
    {
        _save.Players.Revert(Index);
        Rec = _save.Players.Get(Index);
        foreach (var f in _chosenPotential.Keys) _chosenPotential[f] = Rec.Int(f);
    }

    public static (double Ability, double Potential) Calculate(SaveGame save, int index)
    {
        var e = new PlayerEdit(save, index);
        return (Ratings.Ability(e._originalInput), Ratings.Potential(e._originalInput));
    }
}
