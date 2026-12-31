using Fhm.Core;

/// <summary>Fathers, brothers and hometowns.</summary>
static class FamilyTests
{
    public static void Run(string source, string work, Action<string, bool, string> check)
    {
        var s = new SaveGame(source);
        var f = s.Family;
        int players = s.Players.Count, retired = s.Retired.Count;
        Kin Find(string name, int year) => new(false, Enumerable.Range(0, players).First(i => s.Players.Get(i).Int("year") == year && f.Name(new(false, i)) == name));
        Kin enzo = Find("Enzo Tikkanen", 2005), quinn = Find("Quinn Hughes", 1999), jack = Find("Jack Hughes", 2001), luke = Find("Luke Hughes", 2003), matthew = Find("Matthew Tkachuk", 1997), brady = Find("Brady Tkachuk", 1999);

        // What the game itself stored.
        check("family: Enzo Tikkanen is Esa Tikkanen's son", f.Father(enzo) is { } esa && f.Name(esa) == "Esa Tikkanen" && f.Children(esa).Contains(enzo), "");
        check("family: the Tkachuks are brothers", f.Brothers(matthew).Contains(brady) && f.Name(f.Father(brady)!.Value) == "Keith Tkachuk", "");
        check("family: links go both ways", new[] { new Kin(true, 0), new(true, 5544), new(false, 0), new(false, 5544) }.All(k => Kin.At(k.Link) == k) && Kin.At(-1) is null && new Kin(false, 0).Link == -2, "");
        int known = 0, shown = 0, later = 0;
        for (int i = 0; i < players; i++) if (s.Players.Get(i).Int("84") != -1) { known++; if (f.Father(new(false, i)) is { } d) { shown++; if (f.CantBeFather(new(false, i), d) is not null) later++; } }
        check("family: nearly all fathers in the save can be shown", shown > known * 0.95, $"{shown} of {known}; {later} would be refused as new choices");
        check("family: reading changes nothing", !s.IsDirty, "");

        // A father from the list, and a grandfather.
        Kin keith = f.Father(brady)!.Value, tikkanen = f.Father(enzo)!.Value;
        f.SetFather(jack, keith);
        check("family: a father is set", s.Players.Get(jack.Index).Int("84") == keith.Index && f.Brothers(jack).Contains(brady) && s.Players.EditedCount == 1, "");
        f.SetFather(jack, null);
        check("family: and taken away again", f.Father(jack) is null && !s.IsDirty, "");
        int older = Enumerable.Range(0, retired).First(i => s.Retired.Get(i) is var r && r.Int("year") is > 1900 and < 1940 && r.Int("1c") >= 0);
        f.SetFather(tikkanen, new(true, older));
        check("family: a grandfather is the father's father", f.Father(f.Father(enzo)!.Value) == new Kin(true, older) && s.Retired.EditedCount == 1, "");
        string? Refused(Action a) { try { a(); return null; } catch (Exception e) when (e is InvalidOperationException or ArgumentException) { return e.Message; } }
        check("family: nobody is their own forefather", Refused(() => f.SetFather(new(true, older), tikkanen)) is not null && Refused(() => f.SetFather(tikkanen, tikkanen)) is not null, Refused(() => f.SetFather(new(true, older), tikkanen)) ?? "");
        check("family: a father can't be too young, or still playing", Refused(() => f.SetFather(tikkanen, keith)) is not null && Refused(() => f.SetFather(luke, quinn)) is not null, Refused(() => f.SetFather(tikkanen, keith)) ?? "");
        f.SetFather(tikkanen, null);

        // Brothers without a father in the game.
        check("family: brothers need a father", Refused(() => f.MakeBrothers(quinn, jack)) is not null && !s.IsDirty, "");
        check("family: a made-up father can't be too young", Refused(() => f.CreateFather(quinn, "Jim", "Hughes", new DateOnly(1990, 1, 1))) is not null && !s.IsDirty, "");
        var jim = f.CreateFather(quinn, "Jim", "Hughes", new DateOnly(1967, 1, 1));
        f.SetFather(quinn, jim);
        f.MakeBrothers(quinn, jack); f.MakeBrothers(jack, luke);
        check("family: the Hughes brothers", f.Brothers(quinn).ToHashSet().SetEquals([jack, luke]) && f.Name(jim) == "Jim Hughes", "");
        check("family: the made-up father takes a blank place", s.Retired.Count == retired && s.Retired.EditedCount == 1 && !f.Get(jim).Flag("4e") && f.Get(jim).Flag("4f") && f.Get(jim).Int("5c") == jim.Index, $"#{jim.Index}");
        s.Players.Revert(jack.Index); s.Players.Revert(luke.Index);
        bool still = f.Name(jim) == "Jim Hughes";
        s.Players.Revert(quinn.Index);
        check("family: he goes away with the last son", still && f.Name(jim) == "" && s.Retired.EditedCount == 0, "");
        jim = f.CreateFather(quinn, "Jim", "Hughes", new DateOnly(1967, 1, 1));
        f.SetFather(quinn, jim); f.MakeBrothers(quinn, jack); f.MakeBrothers(quinn, luke);

        // Hometowns.
        var places = s.Places;
        check("hometown: cities read right", places.Name(s.Players.Get(quinn.Index).Int("70")) == "Orange Park, Florida, United States" && places.Name(s.Players.Get(enzo.Index).Int("70")) == "Espoo, Uusimaa, Finland", $"{places.Cities.Count:N0} cities");
        check("hometown: every city has a name and a country", places.Cities.All(c => c.Name != "" && c.Nation >= 0 && c.Nation < s.Nations.Length), "");
        check("hometown: everyone's city exists", Enumerable.Range(0, players).All(i => s.Players.Get(i).Int("70") is >= -1 and var c && c < places.Cities.Count) && Enumerable.Range(0, s.Staff.Count).All(i => s.Staff.Get(i).Int("70") is >= -1 and var c && c < places.Cities.Count), "");
        int pori = Enumerable.Range(0, places.Cities.Count).First(i => places.Name(i) == "Pori, Satakunta, Finland"), member = 5;
        new PlayerEdit(s, enzo.Index).Set("70", pori);
        var m = s.Staff.Get(member); m.Set("70", pori); s.Staff.Put(member, m);
        int made = NewPeople.Player(s, "Uusi", "Tikkanen", 121, 4, new DateOnly(2008, 1, 1));
        f.MakeBrothers(enzo, new(false, made));
        check("family: works for a player created here", f.Brothers(enzo).Contains(new(false, made)), "");

        // On disk.
        string root = Path.Combine(work, "family");
        if (Directory.Exists(root)) Directory.Delete(root, true);
        Directory.CreateDirectory(root);
        var t = new SaveGame(s.SaveAsNewLeague("Family", root));
        var g = t.Family;
        check("saved: the brothers and their father", g.Brothers(quinn).ToHashSet().SetEquals([jack, luke]) && g.Name(g.Father(luke)!.Value) == "Jim Hughes", "");
        check("saved: hometowns", places.Name(t.Players.Get(enzo.Index).Int("70")).StartsWith("Pori") && t.Staff.Get(member).Int("70") == pori, "");
        check("saved: the new player's brother", g.Brothers(new(false, made)).Contains(enzo), "");
        check("saved: only that one retired player changed", Enumerable.Range(0, retired).Where(i => !t.Retired.Original(i).SequenceEqual(s.Retired.Original(i))).SequenceEqual([jim.Index]), "");
        check("saved: nothing is left to save", !t.IsDirty, "");
        // Overwriting with a retired player among the edits keeps a backup of that file too.
        t.Family.SetFather(luke, null);
        t.Family.SetFather(jim, new(true, older));
        string backup = t.Save(Path.Combine(work, "family-backups"));
        check("saved: the backup has the files that changed", File.Exists(Path.Combine(backup, "retired.dat")) && File.Exists(Path.Combine(backup, "players.dat")) && new SaveGame(t.Folder).Family.Father(jim) == new Kin(true, older), "");
        Directory.Delete(root, true); Directory.Delete(Path.Combine(work, "family-backups"), true);
    }
}
