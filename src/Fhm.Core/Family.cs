using System.Buffers.Binary;

namespace Fhm.Core;

/// <summary>Someone in the player list, or in the list of retired players.</summary>
public readonly record struct Kin(bool Retired, int Index)
{
    /// <summary>How the game writes down a father: a retired player's number, or -2 minus the number of someone who still plays. -1 is nobody.</summary>
    public int Link => Retired ? Index : -2 - Index;
    public static Kin? At(int link) => link == -1 ? null : link >= 0 ? new(true, link) : new(false, -2 - link);
}

/// <summary>
/// Family ties. The game stores one thing, the father. Everything else follows from it: brothers have the same father, and a grandfather is the father's father.
/// </summary>
public sealed class Family
{
    /// <summary>The smallest age gap between father and son that is offered.</summary>
    public const int MinGap = 14;
    private readonly SaveGame _save;
    private readonly int[] _players, _retired;   // father links
    private readonly Dictionary<int, int> _new = [];   // the same for players created here

    internal Family(SaveGame save)
    {
        _save = save;
        (_players, _retired) = (Links(save.Players), Links(save.Retired));
        for (int i = save.Players.SavedCount; i < save.Players.Count; i++) _new[i] = save.Players.Get(i).Int("84");
        save.Players.Changed += OnPlayer;
        save.Retired.Changed += i => _retired[i] = save.Retired.Get(i).Int("84");
    }

    private static int[] Links(DatFile f)
    {
        var slot = f.Slots("84");
        var all = new int[f.SavedCount];
        Parallel.For(0, all.Length, i =>
        {
            Span<int> at = stackalloc int[1];
            f.Locate(i, slot, at);
            all[i] = BinaryPrimitives.ReadInt32BigEndian(f.Raw(i)[at[0]..]);
        });
        return all;
    }

    private void OnPlayer(int i)
    {
        int now = i < _save.Players.Count ? _save.Players.Get(i).Int("84") : -1, before = FatherLink(new(false, i));
        if (i < _players.Length) _players[i] = now; else if (i < _save.Players.Count) _new[i] = now; else _new.Remove(i);
        // A father who was made up here goes away with the last son.
        if (before != now && before >= 0 && IsMade(before) && !Children(new(true, before)).Any()) _save.Retired.Revert(before);
    }

    private int FatherLink(Kin k) => k.Retired ? k.Index < _retired.Length ? _retired[k.Index] : -1 : k.Index < _players.Length ? _players[k.Index] : _new.GetValueOrDefault(k.Index, -1);
    private bool Exists(Kin k) => k.Index >= 0 && k.Index < File(k).Count;
    private DatFile File(Kin k) => k.Retired ? _save.Retired : _save.Players;

    public Record Get(Kin k) => File(k).Get(k.Index);
    /// <summary>The name, or an empty text when the save has none for them.</summary>
    public string Name(Kin k) => Exists(k) && Get(k) is var r ? $"{_save.Names[r.Int("18")]} {_save.Names[r.Int("1c")]}".Trim() : "";
    /// <summary>The father, or null when there is none, or none that can be shown.</summary>
    public Kin? Father(Kin k) => Kin.At(FatherLink(k)) is { } f && Name(f) != "" ? f : null;
    public IEnumerable<Kin> Children(Kin k)
    {
        int link = k.Link;
        for (int i = 0; i < _players.Length; i++) if (_players[i] == link) yield return new(false, i);
        foreach (var (i, l) in _new) if (l == link) yield return new(false, i);
        for (int i = 0; i < _retired.Length; i++) if (_retired[i] == link) yield return new(true, i);
    }
    public IEnumerable<Kin> Brothers(Kin k) => Father(k) is { } f ? Children(f).Where(c => c != k && Name(c) != "") : [];

    /// <summary>Why one can't be the other's father, or null.</summary>
    public string? CantBeFather(Kin son, Kin father)
    {
        if (!father.Retired) return "Only a retired player can be chosen as a father, as in the game's own editor.";
        for (Kin? k = father; k is { } up; k = Father(up)) if (up == son) return $"{Name(son)} is already in {Name(father)}'s family line.";
        int gap = Get(son).Int("year") - Get(father).Int("year");
        return Get(father).Int("year") > 0 && gap < MinGap ? $"{Name(father)} was born in {Get(father).Int("year")}, which is too late to be {Name(son)}'s father." : null;
    }

    public void SetFather(Kin son, Kin? father)
    {
        if (father is { } f && CantBeFather(son, f) is { } why) throw new InvalidOperationException(why);
        SetLink(son, father?.Link ?? -1);
    }

    private void SetLink(Kin k, int link)
    {
        var r = Get(k);
        r.Set("84", link);
        File(k).Put(k.Index, r);
    }

    /// <summary>Gives the second player the first one's father. The first one must have a father.</summary>
    public void MakeBrothers(Kin one, Kin other)
    {
        if (one == other) throw new InvalidOperationException("Nobody can be their own brother.");
        if (Father(one) is not { } father) throw new InvalidOperationException($"{Name(one)} has no father in the game yet.");
        if (father.Retired) { SetFather(other, father); return; }
        for (Kin? k = father; k is { } up; k = Father(up)) if (up == other) throw new InvalidOperationException($"{Name(other)} is an ancestor of {Name(one)}.");
        SetLink(other, father.Link);
    }

    // ---- fathers who aren't in the game ----

    private static bool IsBlank(Record r) => r.Flag("4e") && r.Int("18") == -1 && r.Int("1c") == -1 && (r.Text("str1") ?? "") == "";
    private bool IsMade(int retired) => _save.Retired.IsEdited(retired) && IsBlank(new Record(_save.Retired.Original(retired).ToArray(), _save.Retired.Schema));

    /// <summary>
    /// Makes up a retired player to be someone's father. The game's retired list has thousands of blank places, for people who were taken out of its database;
    /// this fills one of them, so nothing has to be renumbered. The new father needs a son right away: see <see cref="SetFather"/>.
    /// </summary>
    public Kin CreateFather(Kin son, string first, string last, DateOnly born)
    {
        if (string.IsNullOrWhiteSpace(first) || string.IsNullOrWhiteSpace(last)) throw new ArgumentException("Enter a first and a last name.");
        var child = Get(son);
        if (child.Int("year") - born.Year < MinGap) throw new ArgumentException($"A father has to be at least {MinGap} years older than {Name(son)}.");
        var file = _save.Retired;
        var taken = Enumerable.Range(0, _save.Staff.Count).Select(i => _save.Staff.Get(i).Int("204")).Concat(_players).Concat(_retired).Concat(_new.Values).ToHashSet();
        int nation = child.Int("68");
        var blank = Enumerable.Range(0, file.SavedCount).AsParallel().AsOrdered().Where(i => !file.IsEdited(i) && file.Original(i).Length < 1200 && !taken.Contains(i))
            .Select(i => (Index: i, Rec: file.Get(i))).Where(c => IsBlank(c.Rec) && c.Rec.Root["list6"].Items.Length == 0).Select(c => (c.Index, Same: c.Rec.Int("68") == nation)).ToList();
        if (blank.Count == 0) throw new InvalidOperationException("This league has no free place for another retired player. Choose a father who is already in the game.");
        int index = blank.FirstOrDefault(c => c.Same, blank[0]).Index;
        var r = file.Get(index);
        r.Set("18", _save.Names.GetOrAdd(first.Trim(), child.Int("18")));
        r.Set("1c", _save.Names.GetOrAdd(last.Trim(), child.Int("1c")));
        r.Set("year", born.Year); r.Set("month", born.Month); r.Set("day", born.Day);
        r.Set("4e", 0);
        foreach (var f in new[] { "68", "70", "50", "52", "38" }) r.Set(f, child.Int(f));
        r.Set("638", 1);
        file.Put(index, r);
        return new(true, index);
    }
}
