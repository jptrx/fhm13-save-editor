using System.Windows;
using System.Windows.Input;
using Fhm.Core;

namespace Fhm.Editor;

/// <summary>Family ties and hometowns: the fields on the pages and the lists behind their buttons.</summary>
public static class Relations
{
    private static Window Owner => Application.Current.MainWindow;

    private static T Busy<T>(Func<T> work)
    {
        Mouse.OverrideCursor = Cursors.Wait;
        try { return work(); } finally { Mouse.OverrideCursor = null; }
    }

    // ---- hometown ----

    /// <summary>Lets the user pick a city, or returns -1. Places in the person's own country come first.</summary>
    public static int PickCity(Lookup x, int nation, Window? owner = null, string title = "Hometown")
    {
        var places = x.Save.Places;
        var items = Busy(() => places.Cities.Select((c, i) => new PickItem(i, c.Name, places.Region(c), c.People + (c.Nation == nation ? 1e10 : 0))).ToList());
        var d = new PickDialog(title, "Type a city. Add the state or the country if there are several with the same name.", items) { Owner = owner ?? Owner };
        return d.ShowDialog() == true && d.Picked is { } p ? p.Id : -1;
    }

    public static Field Hometown(Lookup x, Func<int> get, Action<int> set, Func<int> nation) =>
        new PickField("Hometown", () => x.Save.Places.Name(get()) is { Length: > 0 } n ? n : "(unknown)", () => { if (PickCity(x, nation()) is >= 0 and var c) set(c); });

    // ---- family ----

    public static FieldGroup FamilyOf(Lookup x, PlayerEdit p)
    {
        var family = x.Save.Family;
        var me = new Kin(false, p.Index);
        string Name(Kin? k) => k is { } w ? $"{family.Name(w)} ({family.Get(w).Int("year")})" : "(none)";
        string List(IEnumerable<Kin> all) => string.Join(", ", all.OrderBy(k => family.Get(k).Int("year")).Select(k => family.Name(k)).Where(n => n != ""));
        var father = family.Father(me);
        var fields = new List<Field> { new PickField("Father", () => Name(family.Father(me)), () => PickFather(x, me)) { Hint = "rebuild" } };
        if (father is { } f) fields.Add(new PickField("Grandfather", () => Name(family.Father(f)), () => PickFather(x, f)) { Hint = "rebuild" });
        foreach (var (one, more, who) in new (string, string, List<Kin>)[] { ("Brother", "Brothers", [.. family.Brothers(me)]), ("Son", "Sons", [.. family.Children(me)]), ("Grandson", "Grandsons", [.. family.Children(me).SelectMany(family.Children)]) })
            if (List(who) is { Length: > 0 } names) fields.Add(new InfoField("", () => $"{(who.Count == 1 ? one : more)}: {names}"));
        fields.Add(new ActionField("Add a brother…", () => PickBrother(x, me), () => true) { Hint = "rebuild" });
        fields.Add(new InfoField("", () => "Brothers are players who have the same father. The game's profile page shows the father and the grandfather."));
        return new FieldGroup("Family", [.. fields]);
    }

    private static List<PickItem> People(Lookup x, bool retired, Func<int, int, bool> suits, int nation)
    {
        var file = retired ? x.Save.Retired : x.Save.Players;
        var slots = file.Slots("18", "1c", "year", "68", "80", "4f");
        return [.. Enumerable.Range(0, file.Count).AsParallel().AsOrdered().Select(PickItem? (i) =>
        {
            Span<int> at = stackalloc int[6];
            file.Locate(i, slots, at);
            var d = file.Raw(i);
            static int I32(ReadOnlySpan<byte> d, int o) => System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(d[o..]);
            string name = $"{x.Save.Names[I32(d, at[0])]} {x.Save.Names[I32(d, at[1])]}".Trim();
            int year = I32(d, at[2]), from = (d[at[3]] << 8) | d[at[3] + 1], team = I32(d, at[4]);
            if (name == "" || !suits(i, year) || (!retired && d[at[5]] != 0)) return null;
            return new PickItem(i, name, string.Join(", ", new[] { year > 0 ? $"born {year}" : "", x.Nation(from), x.Team(team) }.Where(s => s != "")), from == nation ? 1 : 0);
        }).OfType<PickItem>()];
    }

    /// <summary>Lets the user choose someone who plays, or a retired player.</summary>
    public static Kin? PickPerson(Lookup x, bool retired, string title, string hint)
    {
        var items = Busy(() => People(x, retired, (_, _) => true, -1));
        var d = new PickDialog(title, hint, items) { Owner = Owner };
        return d.ShowDialog() == true && d.Picked is { } p ? new Kin(retired, p.Id) : null;
    }

    private static void PickFather(Lookup x, Kin son)
    {
        var family = x.Save.Family;
        var r = family.Get(son);
        string name = family.Name(son), last = x.Save.Names[r.Int("1c")];
        var items = Busy(() => People(x, true, (i, year) => year > 0 && year <= r.Int("year") - Family.MinGap && new Kin(true, i) != son, r.Int("68")));
        string[] extras = family.Father(son) is null ? ["Create a new one…"] : ["Create a new one…", "No father"];
        var d = new PickDialog($"Father of {name}", "Choose from the retired players in this league.", items, last, extras) { Owner = Owner };
        if (d.ShowDialog() != true) return;
        if (d.Extra == 0) CreateFather(x, son, $"This adds a retired player to the league as {name}'s father. Only the name and the birth date are needed.");
        else family.SetFather(son, d.Extra == 1 ? null : new Kin(true, d.Picked!.Id));
    }

    private static bool CreateFather(Lookup x, Kin son, string why)
    {
        var family = x.Save.Family;
        var r = family.Get(son);
        var d = new FatherDialog(why, x.Save.Names[r.Int("1c")], PlayerEdit.Birthday(r)) { Owner = Owner };
        if (d.ShowDialog() != true) return false;
        try { family.SetFather(son, family.CreateFather(son, d.First, d.Last, d.Born)); return true; }
        catch (ArgumentException e) { throw new InvalidOperationException(e.Message); }
    }

    private static void PickBrother(Lookup x, Kin me)
    {
        var family = x.Save.Family;
        var r = family.Get(me);
        string name = family.Name(me);
        var items = Busy(() => People(x, false, (i, _) => i != me.Index, r.Int("68")));
        var d = new PickDialog($"Brother of {name}", "Choose a player. Both will have the same father.", items, x.Save.Names[r.Int("1c")]) { Owner = Owner };
        if (d.ShowDialog() != true || d.Picked is not { } picked) return;
        var other = new Kin(false, picked.Id);
        Kin? mine = family.Father(me), theirs = family.Father(other);
        if (mine is { } a && theirs is { } b && a != b &&
            MessageBox.Show(Owner, $"{family.Name(other)}'s father is {family.Name(b)}. Change it to {family.Name(a)}, {name}'s father?", "Different fathers", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        if (mine is null && theirs is not null) { family.MakeBrothers(other, me); return; }
        // The older one decides how young the father can be.
        var older = family.Get(me).Int("year") <= family.Get(other).Int("year") ? me : other;
        if (mine is null && !CreateFather(x, older, $"The game knows brothers by their father, and neither {name} nor {family.Name(other)} has one yet. Enter their father, and he is added to the league's retired players.")) return;
        if (mine is null) family.MakeBrothers(older, older == me ? other : me); else family.MakeBrothers(me, other);
    }
}
