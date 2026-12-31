namespace Fhm.Core;

/// <summary>Edits one player and keeps the values the game derives from the attributes in step.</summary>
public sealed partial class PlayerEdit
{
    public static readonly string[] Positions = ["G", "LD", "RD", "LW", "C", "RW"];
    /// <summary>The highest value the game's commissioner mode takes for an attribute. Position ratings and the pass/shoot tendency stop at 20.</summary>
    public const int MaxAttribute = 40;
    private readonly SaveGame _save;
    private readonly RatingInput _originalInput;
    private readonly double _storedAbility, _storedPotential, _storedRole, _storedFutureRole;
    private readonly int _storedPlayingRole;
    private readonly Dictionary<string, int> _chosenPotential;   // what was set by hand, before the floor below is applied
    private double _abilityCap = double.MaxValue, _roleCap = double.MaxValue;   // see Underrate
    public int Index { get; }
    public Record Rec { get; private set; }

    public PlayerEdit(SaveGame save, int index)
    {
        (_save, Index) = (save, index);
        Rec = save.Players.Get(index);
        // Derived values are always worked out from the player as it was in the save, so repeated edits don't drift.
        var o = new Record(save.Players.Original(index).ToArray(), save.Players.Schema);
        _originalInput = Input(o);
        _storedPlayingRole = o.Int("5fc");
        _chosenPotential = new[] { "300", "2fc", "304" }.ToDictionary(f => f, f => Rec.Int(f));
        (_storedAbility, _storedPotential, _storedRole, _storedFutureRole) = (o.Number("670"), o.Number("678"), o.Number("8a4"), o.Number("8a6"));
        if (!save.Players.IsEdited(index)) return;
        var d = Derive(Input(Rec));
        if (Rec.Number("670") < d.Ability) _abilityCap = Rec.Number("670");
        if (Rec.Int("8a4") < d.Role) _roleCap = Rec.Int("8a4");
    }

    /// <summary>
    /// Stores a lower ability or role score than the ratings give. The game compares these with a league's level, and works them out again the next time the
    /// player develops. Changing a rating here does the same.
    /// </summary>
    internal void Underrate(double ability, double role)
    {
        (_abilityCap, _roleCap) = (Math.Min(_abilityCap, ability), Math.Min(_roleCap, role));
        Commit();
    }
    private void Rerate() => (_abilityCap, _roleCap) = (double.MaxValue, double.MaxValue);
    private static bool IsRating(string field) => field.Length == 3 && int.TryParse(field, System.Globalization.NumberStyles.HexNumber, null, out int f) && f is >= 0x2c0 and <= 0x2e8 or 0x2fc or 0x300 or 0x304;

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
    public void SetPositionRating(int p, int value) { Rec.Set(PositionRatings[p * 2]["v1"], value); Rerate(); Commit(); }

    public void Set(string field, double value)
    {
        Rec.Set(field, value);
        if (IsRating(field)) Rerate();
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
        // Goalies and skaters have different roles. A player who changes from one to the other gets the most common one, or the old one when changed back.
        if (primary >= 0 && IsGoalieRole(Rec.Int("5fc")) != (primary == 0))
            Rec.Set("5fc", IsGoalieRole(_storedPlayingRole) == (primary == 0) ? _storedPlayingRole : UsualRoles[primary]);

        var now = Input(Rec);
        // Like the in-game editor: potential can't be lower than what the player already is.
        bool changed = !now.Attr.AsSpan().SequenceEqual(_originalInput.Attr);
        Rec.Set("300", Math.Max(_chosenPotential["300"], changed ? Ratings.Offensive(now) : 0));
        Rec.Set("2fc", Math.Max(_chosenPotential["2fc"], changed ? Ratings.Defensive(now) : 0));
        Rec.Set("304", Math.Max(_chosenPotential["304"], changed ? Ratings.Goaltending(now) : 0));
        now = Input(Rec);
        // Apply the change the formula predicts to the stored value; untouched players keep their exact numbers.
        var d = Derive(now);
        Rec.Set("670", Math.Min(d.Ability, _abilityCap));
        Rec.Set("678", d.Potential);
        Rec.Set("8a4", Math.Min(d.Role, _roleCap));
        Rec.Set("8a6", d.FutureRole);
        _save.Players.Put(Index, Rec);
    }

    private (double Ability, double Potential, double Role, double FutureRole) Derive(RatingInput now)
    {
        double ability = Math.Max(0, _storedAbility + Ratings.Ability(now) - Ratings.Ability(_originalInput));
        double potential = Math.Max(ability, _storedPotential + Ratings.Potential(now) - Ratings.Potential(_originalInput));
        bool same = Ratings.Ability(now) == Ratings.Ability(_originalInput) && Ratings.Potential(now) == Ratings.Potential(_originalInput);
        var (c0, f0) = Ratings.RoleScores(_originalInput);
        var (c1, f1) = Ratings.RoleScores(now);
        return (same ? _storedAbility : ability, same ? _storedPotential : potential,
            c0 > 0 && c1 != c0 ? Math.Clamp((int)(_storedRole * c1 / c0), 0, 65535) : _storedRole,
            f0 > 0 && f1 != f0 ? Math.Clamp((int)(_storedFutureRole * f1 / f0), 0, 65535) : _storedFutureRole);
    }

    private static readonly int[] UsualRoles = [15, 5, 5, 40, 24, 40];   // by position
    public static bool IsGoalieRole(int role) => role is >= 10 and <= 15;

    public void Revert()
    {
        _save.Players.Revert(Index);
        Rec = _save.Players.Get(Index);
        foreach (var f in _chosenPotential.Keys) _chosenPotential[f] = Rec.Int(f);
        Rerate();
    }

    public static (double Ability, double Potential) Calculate(SaveGame save, int index)
    {
        var e = new PlayerEdit(save, index);
        return (Ratings.Ability(e._originalInput), Ratings.Potential(e._originalInput));
    }
}
