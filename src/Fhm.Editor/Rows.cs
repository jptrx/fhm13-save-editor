using System.ComponentModel;
using Fhm.Core;

namespace Fhm.Editor;

public abstract class Row(int index) : INotifyPropertyChanged
{
    public int Index => index;
    public string Name { get; protected set; } = "";
    public bool Edited { get; protected set; }
    public string Mark => Edited ? "●" : "";
    public event PropertyChangedEventHandler? PropertyChanged;
    public abstract void Load();
    public void Refresh() { Load(); PropertyChanged?.Invoke(this, new(null)); }
}

/// <summary>Things the rows need to look up: team names, leagues, and field positions for fast loading.</summary>
public sealed class Lookup
{
    public SaveGame Save { get; }
    public string[] TeamNames { get; }
    public int[] TeamLeague { get; }
    public string[] LeagueNames { get; }
    /// <summary>Leagues that have players, by name, and the teams in each; what the team picker offers.</summary>
    public int[] PickLeagues { get; }
    public ILookup<int, int> PickTeams { get; }
    /// <summary>The team "make interested" and "new player" work for.</summary>
    public int MyTeam => Save.ManagedTeams is [var t, ..] ? t : -1;
    public string PlayerName(int i) { var r = Save.Players.Get(i); return $"{Save.Names[r.Int("18")]} {Save.Names[r.Int("1c")]}".Trim(); }
    public string StaffName(int i) { var r = Save.Staff.Get(i); return $"{Save.Names[r.Int("18")]} {Save.Names[r.Int("1c")]}".Trim(); }
    public string LeagueShort(int i) => i >= 0 && Save.Leagues.Get(i).Text("str2") is { Length: > 0 } s ? s : League(i);
    /// <summary>The league whose rights were last looked at.</summary>
    public int PickedRights { get; set; } = -1;
    /// <summary>The last choice in the team picker, kept while going from player to player.</summary>
    public int PickedLeague { get; set; } = -1;
    public int PickedTeam { get; set; } = -1;
    /// <summary>The unit last looked at on the tactics page.</summary>
    public int PickedUnit { get; set; }
    internal readonly int[] PlayerSlots;
    private readonly DatFile _players;

    public Lookup(SaveGame save)
    {
        Save = save;
        _players = save.Players;
        PlayerSlots = _players.Slots("18", "1c", "year", "month", "day", "68", "80", "38", "4f", "670", "678", "862");
        LeagueNames = new string[save.Leagues.Count];
        for (int i = 0; i < LeagueNames.Length; i++) LeagueNames[i] = save.Leagues.Get(i).Text("str1") ?? "";
        TeamNames = new string[save.Teams.Count];
        TeamLeague = new int[save.Teams.Count];
        for (int i = 0; i < TeamNames.Length; i++) UpdateTeam(i);
        PickTeams = save.Roster.ActiveTeams();
        PickLeagues = [.. PickTeams.Select(g => g.Key).OrderBy(l => LeagueNames[l], StringComparer.CurrentCulture)];
    }

    public void UpdateTeam(int i)
    {
        var r = Save.Teams.Get(i);
        string place = r.Text("str3") ?? "", nick = r.Text("str4") ?? "";
        TeamNames[i] = (r.Flag("820") ? $"{nick} {place}" : $"{place} {nick}").Trim();
        TeamLeague[i] = r.Int("824");
    }

    public string Team(int i) => i >= 0 && i < TeamNames.Length ? TeamNames[i] : "";
    public string League(int i) => i >= 0 && i < LeagueNames.Length ? LeagueNames[i] : "";
    public string TeamsLeague(int team) => team >= 0 && team < TeamLeague.Length ? League(TeamLeague[team]) : "";
    public string Nation(int i) => i >= 0 && i < Save.Nations.Length ? Save.Nations[i] : "";
}

public sealed class PlayerRow : Row
{
    private readonly Lookup _x;
    public PlayerRow(Lookup x, int index) : base(index) { _x = x; Load(); }
    public string Position { get; private set; } = "";
    public int Age { get; private set; }
    public string Team { get; private set; } = "";
    public string League { get; private set; } = "";
    public string Nation { get; private set; } = "";
    public double Ability { get; private set; }
    public double Potential { get; private set; }
    public bool Retired { get; private set; }
    public bool KeptHome { get; private set; }

    public override void Load()
    {
        var f = _x.Save.Players;
        Span<int> at = stackalloc int[12];
        f.Locate(Index, _x.PlayerSlots, at);
        var d = f.Raw(Index);
        static int I32(ReadOnlySpan<byte> d, int o) => System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(d[o..]);
        static double F64(ReadOnlySpan<byte> d, int o) => System.Buffers.Binary.BinaryPrimitives.ReadDoubleBigEndian(d[o..]);
        Name = $"{_x.Save.Names[I32(d, at[0])]} {_x.Save.Names[I32(d, at[1])]}".Trim();
        int y = I32(d, at[2]), m = I32(d, at[3]), day = I32(d, at[4]);
        var t = _x.Save.Today;
        Age = y <= 0 ? 0 : t.Year - y - ((t.Month, t.Day).CompareTo((m, day)) < 0 ? 1 : 0);
        Nation = _x.Nation((d[at[5]] << 8) | d[at[5] + 1]);
        int team = I32(d, at[6]), pos = I32(d, at[7]);
        Team = _x.Team(team);
        League = _x.TeamsLeague(team);
        Position = pos >= 0 && pos < 6 ? PlayerEdit.Positions[pos] : "";
        Retired = d[at[8]] != 0;
        (Ability, Potential) = (F64(d, at[9]), F64(d, at[10]));
        KeptHome = d[at[11]] == 0;
        Edited = f.IsEdited(Index);
    }
}

public sealed class TeamRow : Row
{
    private readonly Lookup _x;
    public TeamRow(Lookup x, int index) : base(index) { _x = x; Load(); }
    public string Abbreviation { get; private set; } = "";
    public string League { get; private set; } = "";
    public double Budget { get; private set; }
    public bool Mine { get; private set; }
    public string Whose => Mine ? "★" : "";
    public override void Load()
    {
        var r = _x.Save.Teams.Get(Index);
        _x.UpdateTeam(Index);
        (Name, Abbreviation, League, Budget, Edited) = (_x.Team(Index), r.Text("str5") ?? "", _x.League(r.Int("824")), r.Int("874"), _x.Save.Teams.IsEdited(Index) || (r.Int("888") is >= 0 and var arena && arena < _x.Save.Arenas.Count && _x.Save.Arenas.IsEdited(arena)));
        Mine = _x.Save.ManagedTeams.Contains(Index);
    }
}

public sealed class StaffRow : Row
{
    public static readonly string[] Jobs = ["GM / Head Coach", "General Manager", "Head Coach", "Owner", "Scout", "Assistant Coach", "", "Trainer", "Other"];
    private readonly Lookup _x;
    public StaffRow(Lookup x, int index) : base(index) { _x = x; Load(); }
    public string Job { get; private set; } = "";
    public int Age { get; private set; }
    public string Team { get; private set; } = "";
    public string League { get; private set; } = "";
    public int Reputation { get; private set; }
    public bool Retired { get; private set; }
    public override void Load()
    {
        var r = _x.Save.Staff.Get(Index);
        int job = r.Int("88"), team = r.Int("80");
        Name = $"{_x.Save.Names[r.Int("18")]} {_x.Save.Names[r.Int("1c")]}".Trim();
        Job = job >= 0 && job < Jobs.Length ? Jobs[job] : "";
        (Team, League) = (_x.Team(team), _x.TeamsLeague(team));
        Age = PlayerEdit.AgeOn(PlayerEdit.Birthday(r), _x.Save.Today);
        Reputation = r.Int("16a") > 100 ? 0 : r.Int("16a");
        Retired = r.Flag("4f");
        Edited = _x.Save.Staff.IsEdited(Index);
    }
}

/// <summary>An open trade, transfer or contract offer.</summary>
public abstract class DealRow(Lookup x, int index) : Row(index)
{
    protected Lookup X => x;
    public string Kind { get; protected set; } = "";
    public string From { get; protected set; } = "";
    public string To { get; protected set; } = "";
    public double Money { get; protected set; }
    public string Status { get; protected set; } = "";
}

public sealed class OfferRow : DealRow
{
    public OfferRow(Lookup x, int index) : base(x, index) => Load();
    public Offer Offer { get; private set; } = null!;
    public override void Load()
    {
        Offer = new Offer(X.Save, Index);
        (Kind, From, To, Status, Money) = (Offer.IsTrade ? "Trade" : "Transfer", X.Team(Offer.TeamA), X.Team(Offer.TeamB), Offer.Status, Offer.FeeA + Offer.FeeB);
        var names = Offer.Players.Concat(Offer.From(true).Rights).Concat(Offer.From(false).Rights).Select(X.PlayerName).ToList();
        Name = names.Count > 0 ? string.Join(", ", names) : Offer.HasPicks ? "Draft picks" : "(nothing offered yet)";
        Edited = X.Save.Trades.IsEdited(Index);
    }
}

public sealed class TalkRow : DealRow
{
    private readonly int _team;
    public TalkRow(Lookup x, int player, int team) : base(x, player) { _team = team; Load(); }
    public ContractTalk Talk { get; private set; } = null!;
    public override void Load()
    {
        Talk = new ContractTalk(X.Save, Index, _team);
        (Name, Kind, From, To, Money) = (X.PlayerName(Index), "Contract", X.Team(_team), "", Talk.Salary());
        Status = Talk.Contract is not null ? "Open" : Talk.Player.Rec.Int("864") == _team ? "Signed" : "Withdrawn";
        Edited = Status != "Open";
    }
}

public sealed class LeagueRow : Row
{
    private readonly Lookup _x;
    public int RulesIndex { get; }
    public LeagueRow(Lookup x, int index) : base(index)
    {
        _x = x;
        RulesIndex = LeagueRules.Find(x.Save, x.Save.Leagues.Get(index));
        Load();
    }
    public string Abbreviation { get; private set; } = "";
    public double Cap { get; private set; }
    public int Teams { get; private set; }
    public override void Load()
    {
        var r = _x.Save.Leagues.Get(Index);
        (Name, Abbreviation) = (r.Text("str1") ?? "", r.Text("str2") ?? "");
        Cap = RulesIndex >= 0 ? Math.Max(0, _x.Save.Rules.Get(RulesIndex).Int("1ec")) : 0;
        Teams = _x.TeamLeague.Count(l => l == Index);
        Edited = _x.Save.Leagues.IsEdited(Index) || (RulesIndex >= 0 && _x.Save.Rules.IsEdited(RulesIndex)) || LeagueStructure.IsEdited(_x.Save, Index);
        _x.LeagueNames[Index] = Name;
    }
}
