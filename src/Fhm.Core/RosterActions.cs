namespace Fhm.Core;

/// <summary>Money a team gets or pays because of something done here. It's booked when the league is saved, so undoing the action also undoes the money.</summary>
/// <param name="Income">Transfer fees received.</param>
/// <param name="Expense">Transfer fees paid.</param>
/// <param name="Buyout">What a buyout costs per season, starting this season.</param>
internal sealed record Booking(int Team, double Income, double Expense, int[] Buyout)
{
    public void ApplyTo(Record t)
    {
        t.Set("878", t.Number("878") + Income);
        t.Set("87c", t.Number("87c") + Expense);
        foreach (var f in new[] { "688", "6c4" }) t.Set(f, t.Number(f) + Income - Expense);
        var seasons = t.Root["list27"].Items;
        for (int i = 0; i < Buyout.Length && i < seasons.Length; i++) t.Set(seasons[i]["10"], t.Number(seasons[i]["10"]) + Buyout[i]);
    }
}

public sealed partial class Roster
{
    private const int Finished = 2, RefusedTalks = 5;
    private readonly Dictionary<int, Booking> _buyouts = [];         // by player
    private readonly Dictionary<int, Booking[]> _fees = [];          // by offer
    internal IEnumerable<Booking> Bookings() => _buyouts.Values.Concat(_fees.Values.SelectMany(f => f));
    internal void BookFees(int offer, params Booking[] fees) { if (fees.Length == 0) _fees.Remove(offer); else _fees[offer] = fees; }

    internal Record? RulesOf(int team)
    {
        int league = LeagueOf(team), rules = league < 0 ? int.MaxValue : _save.Leagues.Get(league).Int("63a");
        return rules < _save.Rules.Count ? _save.Rules.Get(rules) : null;
    }

    /// <summary>Hands the league rights to a player who isn't under contract to another team.</summary>
    internal void GiveRights(int player, int team)
    {
        var r = _save.Players.Get(player);
        SetRights(r, team, team);
        _save.Players.Put(player, r);
    }

    // ---- release ----

    /// <summary>What buying out the contract costs the club each season, or empty when its league charges nothing (or by rules this editor doesn't know).</summary>
    public int[] BuyoutCost(PlayerEdit p)
    {
        if (p.Contract is not { } c || IsFreeAgent(p) || RulesOf(p.Rec.Int("864")) is not { } rules || rules.Flag("38") || rules.Flag("aa")) return [];
        var slots = PlayerEdit.SalarySlots(c);
        var left = Enumerable.Range(p.Rec.Int(c["6a"]), Math.Max(0, slots.Length / 2 - p.Rec.Int(c["6a"]))).Select(y => p.Rec.Int(slots[y * 2]["v1"])).TakeWhile(v => v != -1).ToList();
        if (left.Count == 0) return [];
        // Two thirds of what is left, spread over twice the remaining years.
        return [.. Enumerable.Repeat((int)(0.67 * left.Sum(v => (double)v) / (2 * left.Count)), 2 * left.Count)];
    }

    /// <summary>Makes a player a free agent, the way the game does when a club releases one.</summary>
    public void Release(PlayerEdit p, bool buyout)
    {
        Require(p, freeAgent: false);
        var r = p.Rec;
        int club = r.Int("864");
        int[] cost = buyout ? BuyoutCost(p) : [];
        double today = _save.Today.DayNumber + 1721426;
        foreach (var c in PlayerEdit.Contracts(r))
        {
            r.Set(c["76"], 0);
            if (r.Int(c["52"]) is 0 or 1 && r.Int(c["4c"]) == club) { r.Set(c["52"], Finished); r.Set(c["40"], today); }
        }
        SetRights(r, club, -2);
        foreach (var f in new[] { "80", "864", "868", "658", "56c", "7f8" }) r.Set(f, -1);
        foreach (var f in new[] { "870", "a8", "75a", "86c", "6da", "618", "17e", "568", "570" }) r.Set(f, 0);
        r.Set("58", 50); r.Set("57c", 1);
        r.Set("628", Math.Max(1000, Terms(LeagueOf(club)).Salary));
        while (r.Root["list14"].Items.Length > 0) r.Remove(r.Root["list14"], 0);
        p.Commit();
        if (cost.Length > 0) _buyouts[p.Index] = new Booking(club, 0, 0, cost); else _buyouts.Remove(p.Index);
    }

    /// <summary>Buyouts and fees that will be added to a team's books on saving.</summary>
    public (double Income, double Expense, double Buyouts) Unbooked(int team)
    {
        var all = Bookings().Where(b => b.Team == team).ToList();
        return (all.Sum(b => b.Income), all.Sum(b => b.Expense), all.Sum(b => b.Buyout.FirstOrDefault()));
    }

    // ---- interest ----

    private const double TopLevel = 1.0, StarAbility = 8.5;   // only a league rated 1.0 (the NHL) gets everyone
    private const int NoDeal = -99, NoRenewal = -98, OpenMarket = 2, College = 1, Junior = 2, Europe = 3;
    private static readonly string[] Homely = ["Sweden", "Switzerland", "Finland", "Germany", "Austria", "Denmark"];

    /// <summary>Whether the game would let this player talk to a team.</summary>
    public bool IsInterested(PlayerEdit p, int team) => WhyNotInterested(p, team) is null;

    /// <summary>What makes the game turn a team's offer down before money is discussed, or null. These are the game's own checks, in plain words.</summary>
    public string? WhyNotInterested(PlayerEdit p, int team)
    {
        var r = p.Rec;
        if (LeagueOf(team) is var index and >= 0 && _save.Leagues.Get(index) is var l)
        {
            double level = l.Number("640");
            if (level < TopLevel && r.Number("670") > StarAbility) return $"players this good don't sign in the {l.Text("str1")}";
            if (AskingPrice(r, l) is { } price) { if (r.Int(price) == NoDeal) return $"the player has ruled out the {l.Text("str1")}"; }
            else if (level < TopLevel && l.Int("f0") == -1 && r.Int("8a4") > l.Int("2a2")) return $"the player is above the level of the {l.Text("str1")}";
            if (WrongPath(r, l)) return "the player wants to develop elsewhere, such as in college";
            if (AdaptabilityNeeded(r, l) > r.Int("2ec")) return "the player is young and doesn't adapt easily to a new country";
            if (r.Number("670") > AbilityLimitOverseas(r, l)) return "the player won't move overseas to a league at this level";
        }
        if (r.Int("864") >= 0 && (!r.Flag("6d4") || r.Int("6d2") != 0)) return "the player may not want to leave the current team";
        if (r.Root["list26"].Items.Any(i => r.Int(i["10"]) == team)) return "the team is on the player's no-trade list";
        return PlayerEdit.Contracts(r).Any(c => r.Int(c["4c"]) == team && (r.Int(c["52"]) == RefusedTalks || r.Int(c["7c"]) is NoDeal or NoRenewal)) ? "the player has already refused this team" : null;
    }

    /// <summary>The price the player has set for a league. When the market is open and there is a list of them, the game goes by it and not by the league's level.</summary>
    private static Val? AskingPrice(Record r, Record league)
    {
        var prices = r.Root["list13"].Items;
        return league.Int("668") == OpenMarket && league.Int("608") is >= 0 and var i && i < prices.Length ? prices[i]["10"] : null;
    }

    /// <summary>Young players choose between college, major junior and Europe.</summary>
    private bool WrongPath(Record r, Record league)
    {
        int path = r.Int("5dc"), kind = league.Int("f0"), age = AgeOf(r);
        if (kind == -1) return path == College && age is >= 18 and <= 22 && (age <= 19 || r.Int("864") != -1);
        return !(path switch { College => kind is 1 or 2 or 3, Junior => kind is 0 or 1 or 3, Europe => kind == 1, _ => true });
    }

    private int AgeOf(Record r) => PlayerEdit.AgeOn(PlayerEdit.Birthday(r), _save.Today);

    /// <summary>Players of 20 and under only join a men's league abroad if it is good enough for their potential, or they adapt easily.</summary>
    private int AdaptabilityNeeded(Record r, Record league)
    {
        int home = league.Int("662");
        if (AgeOf(r) > 20 || !league.Flag("60c") || league.Int("f0") != -1 || home < 0 || home >= _save.Nations.Length || new[] { "68", "6a", "6c" }.Any(f => r.Int(f) == home)) return 0;
        const double margin = 2;   // the game's idea of the potential varies a little
        return (int)Math.Ceiling(r.Number("678") + margin + (Homely.Contains(_save.Nations[home]) ? 72 : 77) - 100 * league.Number("640"));
    }

    /// <summary>The highest ability with which a player still considers a league on another continent. Below zero when nothing would do.</summary>
    /// <remarks>Someone who speaks the language is a little more willing, which isn't counted here.</remarks>
    private double AbilityLimitOverseas(Record r, Record league)
    {
        int? Continent(int nation) => nation >= 0 && nation < _save.Continents.Length ? _save.Continents[nation] : null;
        var there = Continent(league.Int("662"));
        var home = Continent(r.Int("68"));
        if (there is null || home is null || home == there || Continent(r.Int("6a")) == there) return double.MaxValue;
        double level = league.Number("640"), pull = Math.Max(5, league.Number("200") / 10000) + Math.Max(0.5, level * 50);
        int reluctance = r.Int("6d2") + (home == Continent(Array.IndexOf(_save.Nations, "Canada")) && AgeOf(r) < 20 ? 40 : 0);
        double Limit(int threshold) => reluctance >= threshold ? -1 : 10 * level + (threshold - 1 - reluctance) / 5.0;
        int whole = (int)(pull + 0.5);
        return level < TopLevel ? Math.Max(Math.Min(7.25, Limit(whole)), Limit(whole - 10)) : Limit(whole);
    }

    /// <summary>Clears what makes a player refuse to talk to a team, as far as it can be. Skills stay, but the scores the game measures against the league's level are lowered until it works them out again.</summary>
    public void MakeInterested(PlayerEdit p, int team)
    {
        var r = p.Rec;
        double ability = double.MaxValue, role = double.MaxValue;
        if (LeagueOf(team) is var index and >= 0 && _save.Leagues.Get(index) is var l)
        {
            if (l.Number("640") < TopLevel)
            {
                ability = StarAbility;
                if (l.Int("f0") == -1 && l.Int("2a2") > 0) role = l.Int("2a2");
            }
            r.Set("6d2", 0);
            const double form = 1;   // the game adds or takes off up to this much for a player's form
            if (AbilityLimitOverseas(r, l) is >= 0 and var limit && r.Number("670") > limit - form) ability = Math.Min(ability, Math.Max(0, limit - form));
            if (AskingPrice(r, l) is { } price && r.Int(price) == NoDeal) r.Set(price, Math.Max(1000, r.Int("628")));
            if (WrongPath(r, l)) r.Set("5dc", l.Int("f0") switch { 0 => Junior, 2 or 3 => College, _ => Europe });
            r.Set("2ec", Math.Clamp(AdaptabilityNeeded(r, l), r.Int("2ec"), Math.Max(PlayerEdit.MaxAttribute, r.Int("2ec"))));
        }
        r.Set("6d4", 1); r.Set("6d2", 0);
        RemoveFrom(r, () => r.Root["list26"], "10", team);
        for (int i = r.Root["list3"].Items.Length - 1; i >= 0; i--)
        {
            var c = r.Root["list3"].Items[i]["s324800"].Items[0];
            if (r.Int(c["4c"]) != team) continue;
            if (r.Int(c["52"]) == RefusedTalks) r.Remove(r.Root["list3"], i);
            else if (r.Int(c["7c"]) is NoDeal or NoRenewal) r.Set(c["7c"], 0);
        }
        Renumber(r);
        p.Underrate(ability, role);
    }

    /// <summary>Contracts are numbered by their place in the list.</summary>
    internal static void Renumber(Record r)
    {
        int n = 0;
        foreach (var c in PlayerEdit.Contracts(r)) r.Set(c["48"], n++);
    }
}
