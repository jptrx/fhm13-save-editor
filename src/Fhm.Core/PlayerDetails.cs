namespace Fhm.Core;

/// <summary>A suspension: the games left in one league.</summary>
public readonly record struct Suspension(int League, int Games);

/// <summary>The less common details of a player: injuries, suspensions, languages, league rights and retirement.</summary>
public sealed partial class PlayerEdit
{
    public string Nickname { get => _save.Nickname(Rec); set { _save.SetNickname(Rec, value); Commit(); } }

    // ---- injury ----

    /// <summary>The longest injury the game's own editor takes, in days.</summary>
    public const int MaxInjury = 1000;
    public DateOnly InjuredOn => DateOnly.FromDayNumber((int)Math.Clamp(Rec.Number("50#2") - SaveGame.JulianDay, 0, DateOnly.MaxValue.DayNumber));

    /// <summary>Gives the player an injury the way the game's editor does, or heals with a length of 0.</summary>
    public void Injure(int injury, DateOnly date, int days)
    {
        if (days <= 0) { Heal(); return; }
        if (!_save.Injuries.ContainsKey(injury)) throw new ArgumentException("There is no such injury.");
        Rec.Set("874", injury); Rec.Set("878", Math.Min(days, MaxInjury)); Rec.Set("50#2", date.DayNumber + SaveGame.JulianDay);
        Rec.Set("56c", -1); Rec.Set("570", 0);
        Commit();
    }

    // ---- suspensions ----

    public const int MaxSuspension = 999;
    public IEnumerable<Suspension> Suspensions => Rec.Root["list22"].Items.Where(i => Rec.Int(i["c"]) > 0).Select(i => new Suspension(Rec.Int(i["v1"]), Rec.Int(i["c"])));

    /// <summary>Sets how many games the player still has to sit out in a league. 0 ends the suspension, but it stays in the player's history like one that was served.</summary>
    public void Suspend(int league, int games)
    {
        var item = Rec.Root["list22"].Items.LastOrDefault(i => Rec.Int(i["v1"]) == league && Rec.Int(i["c"]) > 0);
        if (item is not null)
        {
            Rec.Set(item["c"], games);
            Rec.Set(item["a"], Math.Max(games, Rec.Int(item["a"])));
        }
        else if (games > 0)
        {
            var add = Record.NewItem(Rec.Root["list22"]);
            add.Set("v1", league); add.Set("a", games); add.Set("c", games); add.Set("v2", _save.Today.DayNumber + SaveGame.JulianDay);
            Rec.Add(Rec.Root["list22"], add);
        }
        Commit();
    }

    // ---- languages ----

    /// <summary>The game's languages, by the number it stores.</summary>
    public static readonly string[] LanguageNames =
    [
        "English", "French", "Spanish", "Norwegian", "Finnish", "Swedish", "Danish", "Icelandic", "Italian", "Dutch", "German", "Serbo-Croatian", "Slovene", "Czech", "Slovak",
        "Hungarian", "Romanian", "Polish", "Lithuanian", "Latvian", "Estonian", "Russian", "Ukrainian", "Belarusian", "Kazakh", "Korean", "Japanese", "Chinese", "Hebrew", "Arabic",
        "Punjabi", "Bulgarian", "Mongolian", "Turkish", "Armenian", "Georgian", "Romansh", "Azeri", "Kyrgyz", "Greek", "Tagalog", "Vietnamese", "Malay", "Hindi", "Portuguese",
        "Basque", "Catalan", "Luxembourgish", "Thai", "Creole", "Albanian", "Tajik", "Uzbek",
    ];
    /// <summary>The level of a native speaker, and the highest the game takes.</summary>
    public const int NativeLevel = 200;
    public IEnumerable<(int Language, int Level)> Languages => Rec.Root["list20"].Items.Select(i => (Rec.Int(i["v1"]), Rec.Int(i["v2"])));

    /// <summary>Sets how well the player speaks a language; 0 makes the player forget it.</summary>
    public void SetLanguage(int language, int level)
    {
        var list = Rec.Root["list20"];
        int at = Array.FindIndex(list.Items, i => Rec.Int(i["v1"]) == language);
        if (level <= 0) { if (at >= 0) Rec.Remove(list, at); }
        else if (at >= 0) Rec.Set(list.Items[at]["v2"], Math.Min(level, NativeLevel));
        else
        {
            var add = Record.NewItem(list);
            add.Set("v1", language); add.Set("v2", Math.Min(level, NativeLevel));
            Rec.Add(list, add);
        }
        Commit();
    }

    // ---- contract type ----

    /// <summary>Whether the running contract can be an entry-level one. Junior and college leagues use types of their own.</summary>
    public bool CanBeEntryLevel => Contract is { } c && Rec.Int(c["4c"]) is >= 0 and var club && _save.Roster.LeagueOf(club) is >= 0 and var league && _save.Leagues.Get(league).Int("f0") == -1 && Rec.Int(c["54"]) is 0 or 1;
    public bool IsEntryLevel
    {
        get => Contract is { } c && Rec.Int(c["54"]) == 1;
        set
        {
            if (!CanBeEntryLevel) return;
            Rec.Set(Contract!["54"], value ? 1 : 0);
            if (value) Rec.Set("57c", 0);
            Commit();
        }
    }

    // ---- league rights ----

    /// <summary>The team that holds the player's rights in a league, or -1.</summary>
    public int RightsIn(int league) => Rec.Root["list5"].Items.FirstOrDefault(i => Rec.Int(i["v1"]) == league) is { } e ? Math.Max(-1, Rec.Int(e["v2"])) : -1;

    /// <summary>Gives a player's rights in a league to one of its teams, or to nobody (-1).</summary>
    public void SetRights(int league, int team)
    {
        if (CantChangeRights(league) is { } why) throw new InvalidOperationException(why);
        if (team >= 0 && _save.Roster.LeagueOf(team) != league) throw new ArgumentException("The team doesn't play in that league.");
        _save.Roster.SetHolder(Rec, league, team);
        Commit();
    }

    /// <summary>Why the rights in a league are fixed, or null.</summary>
    public string? CantChangeRights(int league) =>
        Rec.Flag("4f") ? "Retired players have no league rights." :
        Rec.Int("864") is >= 0 and var club && _save.Roster.LeagueOf(club) == league ? "The player is under contract in this league, so the club has the rights." : null;

    // ---- retirement ----

    public bool IsRetired => Rec.Flag("4f");

    /// <summary>Whether national teams may pick the player. The game looks at this for every tournament; players already in a squad stay there.</summary>
    public bool NationalTeams { get => Rec.Flag("862"); set => Set("862", value ? 1 : 0); }

    /// <summary>Ends the player's career. A contract ends first, without a buyout.</summary>
    public void Retire()
    {
        if (IsRetired) return;
        if (!Roster.IsFreeAgent(this)) _save.Roster.Release(this, false);
        Heal();
        while (Rec.Root["list5"].Items.Length > 0) Rec.Remove(Rec.Root["list5"], 0);
        Rec.Set("17c", 0);
        Rec.Set("4f", 1);
        Commit();
    }

    /// <summary>Makes a retired player a free agent again.</summary>
    public void Return()
    {
        if (!IsRetired) return;
        Rec.Set("4f", 0);
        Rec.Set("17c", _save.Today.Month < 7 ? _save.Today.Year - 1 : _save.Today.Year);   // everyone who plays has the season here
        Commit();
    }
}
