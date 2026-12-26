namespace Fhm.Core;

/// <summary>What the overall ratings depend on. Attribute arrays are indexed by (field offset - 0x2c0).</summary>
public sealed class RatingInput
{
    public required byte[] Attr;           // 0x2c0 .. 0x2f9
    public required int Position;          // 0=G 1=LD 2=RD 3=LW 4=C 5=RW
    public required int DefPotential, OffPotential, GoaliePotential;   // 0..1000
    public required int AgeMonths, AgeYears, PrimeMonths;
    public required bool EnforcerRole;
    public int this[int field] => Attr[field - 0x2c0];
}

/// <summary>
/// The game caches a player's overall ability/potential (0-10+) in the save and does not recalculate them on load,
/// so the editor has to keep them in step with edited attributes. These are the game's formulas:
/// a weighted attribute sum mapped through a piecewise-linear scale.
/// </summary>
public static class Ratings
{
    // Development ages used by the default game settings.
    private const int SkaterPeakAge = 24, PhysicalPeakAge = 23;

    private readonly record struct W(int Field, int Defence, int Forward);

    private static readonly W[] Physical =
        [new(0x2d9, 16, 16), new(0x2da, 16, 16), new(0x2dc, 17, 17), new(0x2df, 3, 3), new(0x2db, 17, 16), new(0x2dd, 18, 17), new(0x2de, 15, 16)];
    private static readonly W[] Mental =
        [new(0x2e0, 5, 5), new(0x2e1, 11, 11), new(0x2e2, 12, 12), new(0x2e3, 8, 8), new(0x2e4, 7, 7), new(0x2e5, 11, 11), new(0x2e6, 6, 6)];
    private static readonly W[] Offence =
        [new(0x2c0, 8, 18), new(0x2c1, 18, 19), new(0x2c2, 20, 19), new(0x2c3, 20, 20), new(0x2c4, 15, 20), new(0x2c5, 20, 13), new(0x2c6, 20, 20)];
    private static readonly W[] Defence =
        [new(0x2c7, 20, 19), new(0x2c8, 2, 15), new(0x2c9, 17, 16), new(0x2ca, 20, 19), new(0x2cb, 18, 6), new(0x2cc, 20, 18), new(0x2cd, 20, 20)];

    private static readonly W[] EnfPhysical =
        [new(0x2d9, 14, 14), new(0x2da, 14, 14), new(0x2dc, 15, 15), new(0x2df, 25, 25), new(0x2db, 15, 14), new(0x2dd, 16, 15), new(0x2de, 15, 13)];
    private static readonly W[] EnfMental =
        [new(0x2e0, 25, 25), new(0x2e1, 11, 11), new(0x2e2, 12, 12), new(0x2e3, 8, 8), new(0x2e4, 7, 7), new(0x2e5, 13, 13), new(0x2e6, 1, 1)];
    private static readonly W[] EnfOffence =
        [new(0x2c0, 7, 17), new(0x2c1, 15, 16), new(0x2c2, 17, 16), new(0x2c3, 16, 16), new(0x2c4, 11, 16), new(0x2c5, 18, 11), new(0x2c6, 16, 16)];
    private static readonly W[] EnfDefence =
        [new(0x2c7, 19, 18), new(0x2c8, 1, 14), new(0x2c9, 17, 16), new(0x2ca, 19, 18), new(0x2cb, 17, 5), new(0x2cc, 19, 17), new(0x2cd, 19, 19)];

    private static readonly (int Field, int Weight)[] GoalieSkill =
        [(0x2ce, 25), (0x2cf, 10), (0x2d0, 16), (0x2d1, 25), (0x2d2, 25), (0x2d3, 22), (0x2d4, 21), (0x2d5, 15), (0x2d6, 25), (0x2d7, 10), (0x2d8, 25)];
    private static readonly (int Field, int Weight)[] GoalieMental =
        [(0x2e0, 3), (0x2e1, 11), (0x2e2, 10), (0x2e3, 6), (0x2e4, 7), (0x2e7, 13), (0x2e8, 11)];

    // Score at which each step of the 1..10 scale begins.
    private static readonly double[] SkaterScale = [0, 325, 425, 500, 590, 660, 710, 760, 785, 800];
    private static readonly double[] GoalieScale = [0, 375, 465, 545, 625, 690, 730, 760, 795, 805];

    public static double Ability(RatingInput p) =>
        p.Position == 0 ? Goalie(p, 0, 0) : Skater(p, 0, 0, 0, 0);

    public static double Potential(RatingInput p) => p.Position == 0 ? GoaliePotential(p) : SkaterPotential(p);

    /// <summary>Current overall offence, 0-1000.</summary>
    public static int Offensive(RatingInput p) => Percent(p, 0x2c0, 0x2c6);
    /// <summary>Current overall defence, 0-1000.</summary>
    public static int Defensive(RatingInput p) => Percent(p, 0x2c7, 0x2cd);
    /// <summary>Current overall goaltending, 0-1000.</summary>
    public static int Goaltending(RatingInput p) => Percent(p, 0x2ce, 0x2d8);

    private static int Sum(RatingInput p, int from, int to) { int t = 0; for (int f = from; f <= to; f++) t += p[f]; return t; }
    private static int Percent(RatingInput p, int from, int to) => (int)(Sum(p, from, to) / (20.0 * (to - from + 1)) * 1000 + 0.5);

    /// <summary>The two 0-1000 role ratings the game also caches, ignoring role-specific weighting.</summary>
    public static (double Current, double Future) RoleScores(RatingInput p)
    {
        if (p.Position == 0)
        {
            double mental = (Sum(p, 0x2e0, 0x2e4) + p[0x2e7] + p[0x2e8]) * 7.1 * 0.75;
            return ((Sum(p, 0x2ce, 0x2d8) * 4.5 * 1.25 + mental) * 0.5, (p.GoaliePotential * 1.25 + mental) * 0.5);
        }
        double body = (Sum(p, 0x2d9, 0x2df) + Sum(p, 0x2e0, 0x2e6)) * 7.1 * 0.7;
        var (wo, wd) = p.Position >= 3 ? (1.9, 0.7) : (0.7, 1.9);
        return ((body + Sum(p, 0x2c0, 0x2c6) * 7.1 * wo + Sum(p, 0x2c7, 0x2cd) * 7.1 * wd) * 0.25,
                (body + p.OffPotential * wo + p.DefPotential * wd) * 0.25);
    }

    private static double Weighted(RatingInput p, W[] w, double add)
    {
        double t = 0;
        foreach (var x in w) t += (p[x.Field] + add) * (p.Position >= 3 ? x.Forward : x.Defence);
        return t;
    }

    private static double Scale(double score, double[] steps)
    {
        if (score < 0) return 0;
        int i = steps.Length - 1;
        while (score < steps[i]) i--;
        double width = i == steps.Length - 1 ? 100 : steps[i + 1] - steps[i];
        return (score - steps[i]) / width + i + 1;
    }

    private static double Skater(RatingInput p, double phys, double ment, double off, double def)
    {
        double normal = Scale((Weighted(p, Physical, phys) + Weighted(p, Mental, ment) + Weighted(p, Offence, off) + Weighted(p, Defence, def)) * 0.125, SkaterScale);
        if (!p.EnforcerRole && p[0x2df] + p[0x2e0] < 35) return normal;
        // Speed does not get the growth bonus for enforcers.
        double body = Weighted(p, EnfPhysical, phys) - phys * 15;
        double enforcer = Scale((body + Weighted(p, EnfMental, ment) + Weighted(p, EnfOffence, off) + Weighted(p, EnfDefence, def)) * 0.125, SkaterScale);
        return Math.Max(normal, Math.Min(6.5, enforcer));
    }

    private static double Goalie(RatingInput p, double skill, double ment)
    {
        double t = 0;
        foreach (var (f, w) in GoalieSkill) t += (p[f] + skill) * w;
        foreach (var (f, w) in GoalieMental) t += (p[f] + ment) * w;
        return Scale(t / 5.6, GoalieScale);
    }

    /// <summary>Expected attribute growth: full until 80% of the peak age, tapering to nothing at 115%.</summary>
    private static double Growth(double gap, double peakMonths, int months)
    {
        double full = peakMonths * 0.8, end = peakMonths * 1.15;
        return Math.Max(0, months < full ? gap : months < end ? (end - months) / full * gap : 0);
    }

    private static double Taper(double v, double startMonths, int months) =>
        Math.Max(0, months > startMonths + 60 ? 0 : months >= startMonths ? v * (startMonths + 60 - months) / 60 : v);

    private static double SkaterPotential(RatingInput p)
    {
        double offGap = (p.OffPotential - Offensive(p)) / 50.0, defGap = (p.DefPotential - Defensive(p)) / 50.0;
        double peak = SkaterPeakAge * 12 * (p.Position >= 3 ? 1 : 1.075);
        double best = Math.Max(offGap, defGap);
        double phys = p.AgeMonths <= p.PrimeMonths ? Math.Max(1, best) : best;
        double ment = p.AgeYears <= SkaterPeakAge + 2 ? Math.Max(1, best) : best;
        return Skater(p, Taper(phys, PhysicalPeakAge * 12, p.AgeMonths), Taper(ment, (SkaterPeakAge + 3) * 12, p.AgeMonths),
            Growth(offGap, peak, p.AgeMonths), Growth(defGap, peak, p.AgeMonths));
    }

    private static double GoaliePotential(RatingInput p)
    {
        double gap = (p.GoaliePotential - Goaltending(p)) / 50.0;
        double ment = p.AgeYears <= SkaterPeakAge + 2 ? Math.Max(1, gap) : gap;
        return Goalie(p, Growth(gap, SkaterPeakAge * 12 * 1.125, p.AgeMonths), Math.Max(0, ment));
    }
}
