namespace Fhm.Core;

/// <summary>A team's tactics: choices for the whole team, and the same choices again for each line that has its own settings.</summary>
public sealed class Tactics(SaveGame save, int team, Record rec)
{
    /// <summary>What there is to choose, by the kind number in team_tactics.dat.</summary>
    public static readonly string[] Kinds =
    [
        "Breakout", "Neutral zone", "Offensive zone", "Forecheck", "Neutral coverage", "Defensive coverage",
        "Breakout", "Offensive zone", "Defence", "Forecheck", "Defensive coverage", "Attack",
    ];
    public static readonly string[] Tendencies = ["Attacking", "Aggressiveness", "Backchecking", "Pressure", "Hitting", "Tempo", "Passing", "Shooting"];
    /// <summary>Seconds left when the goalie is pulled, and goals before he's switched, from very fast to very slow.</summary>
    public static readonly int[] PullDownOne = [120, 90, 60, 45, 30], PullDownTwo = [150, 120, 90, 75, 60], GoalieSwitch = [3, 4, 5, 6, 7];

    /// <param name="Choices">Where the 12 choices start.</param>
    /// <param name="Sliders">Where the 8 tendencies start; their "use" switches come just before them.</param>
    /// <param name="Own">The switch for using the unit's own settings, or -1 for the whole team.</param>
    /// <param name="Group">Which kinds matter: 0 even strength, 1 power play, 2 penalty kill, -1 all.</param>
    public sealed record Block(string Title, int Choices, int Sliders, int Own, int Group);
    public static readonly Block WholeTeam = new("Whole team", 0x7a, 0xa0, -1, -1);
    public static readonly Block[] Units =
    [
        new("1st line", 0xb2, 0x12c, 0x192, 0), new("2nd line", 0xce, 0x148, 0x193, 0), new("3rd line", 0xea, 0x164, 0x194, 0), new("4th line", 0x106, 0x180, 0x195, 0),
        new("1st power play, 5 on 4", 0x196, 0x1d8, 0x206, 1), new("2nd power play, 5 on 4", 0x1b2, 0x1f4, 0x207, 1),
        new("1st power play, 5 on 3", 0x208, 0x24a, 0x278, 1), new("2nd power play, 5 on 3", 0x224, 0x266, 0x279, 1),
        new("1st power play, 4 on 3", 0x27a, 0x2bc, 0x2ea, 1), new("2nd power play, 4 on 3", 0x296, 0x2d8, 0x2eb, 1),
        new("1st penalty kill, 4 on 5", 0x2ec, 0x34a, 0x394, 2), new("2nd penalty kill, 4 on 5", 0x308, 0x366, 0x395, 2), new("3rd penalty kill, 4 on 5", 0x324, 0x382, 0x396, 2),
        new("1st penalty kill, 3 on 5", 0x398, 0x3da, 0x408, 2), new("2nd penalty kill, 3 on 5", 0x3b4, 0x3f6, 0x409, 2),
        new("1st penalty kill, 3 on 4", 0x40a, 0x44c, 0x47a, 2), new("2nd penalty kill, 3 on 4", 0x426, 0x468, 0x47b, 2),
        new("1st 4 on 4", 0x47c, 0x4be, 0x4ec, 0), new("2nd 4 on 4", 0x498, 0x4da, 0x4ed, 0), new("1st 3 on 3", 0x4ee, 0x530, 0x55e, 0), new("2nd 3 on 3", 0x50a, 0x54c, 0x55f, 0),
    ];

    private Group? Root => rec.Root["opt46"].Items is [var g] ? g : null;
    public bool Exists => Root is not null;
    public int Get(string field) => rec.Int(Root![field]);
    public void Set(string field, int value) { rec.Set(Root![field], value); save.Teams.Put(team, rec); }
    private static string At(int offset) => offset.ToString("x");

    public int Choice(Block b, int kind) => Get(At(b.Choices + 2 * kind));
    public void SetChoice(Block b, int kind, int id) => Set(At(b.Choices + 2 * kind), id);
    public bool HasOwn(Block b) => b.Own >= 0 && Get(At(b.Own)) != 0;
    /// <summary>Gives a unit its own settings. They start out like the team's, so nothing changes until something is picked.</summary>
    public void SetOwn(Block b, bool own)
    {
        if (own && !HasOwn(b))
        {
            for (int k = 0; k < Kinds.Length; k++) SetChoice(b, k, Choice(WholeTeam, k));
            for (int t = 0; t < Tendencies.Length; t++) Set(At(b.Sliders + 2 * t), Tendency(WholeTeam, t));
        }
        Set(At(b.Own), own ? 1 : 0);
    }

    public int Tendency(Block b, int t) => Get(At(b.Sliders + 2 * t));
    public void SetTendency(Block b, int t, int value) => Set(At(b.Sliders + 2 * t), value);
    /// <summary>A unit's tendency only counts when its "use" switch is on.</summary>
    public bool UsesTendency(Block b, int t) => Get(At(b.Sliders - 10 + t)) != 0;
    public void SetUsesTendency(Block b, int t, bool use) => Set(At(b.Sliders - 10 + t), use ? 1 : 0);
}
