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

    /// <summary>Whether something in the player's record makes them turn a team down.</summary>
    public bool IsInterested(PlayerEdit p, int team)
    {
        var r = p.Rec;
        return r.Flag("6d4") && r.Int("6d2") == 0 && !NeedsAdapting(r) && !r.Root["list26"].Items.Any(i => r.Int(i["10"]) == team) &&
            !PlayerEdit.Contracts(r).Any(c => r.Int(c["4c"]) == team && (r.Int(c["52"]) == RefusedTalks || r.Int(c["7c"]) is -99 or -98));
    }

    /// <summary>Players of 20 and under only go abroad if they adapt easily.</summary>
    private bool NeedsAdapting(Record r) => PlayerEdit.AgeOn(PlayerEdit.Birthday(r), _save.Today) <= 20 && r.Int("2ec") < 20;

    /// <summary>Clears what makes a player refuse to talk to a team: attachment to the current club, reluctance to move, a no-trade list and earlier refusals.</summary>
    public void MakeInterested(PlayerEdit p, int team)
    {
        var r = p.Rec;
        if (NeedsAdapting(r)) r.Set("2ec", 20);
        r.Set("6d4", 1); r.Set("6d2", 0);
        RemoveFrom(r, () => r.Root["list26"], "10", team);
        for (int i = r.Root["list3"].Items.Length - 1; i >= 0; i--)
        {
            var c = r.Root["list3"].Items[i]["s324800"].Items[0];
            if (r.Int(c["4c"]) != team) continue;
            if (r.Int(c["52"]) == RefusedTalks) r.Remove(r.Root["list3"], i);
            else if (r.Int(c["7c"]) is -99 or -98) r.Set(c["7c"], 0);
        }
        Renumber(r);
        p.Commit();
    }

    /// <summary>Contracts are numbered by their place in the list.</summary>
    internal static void Renumber(Record r)
    {
        int n = 0;
        foreach (var c in PlayerEdit.Contracts(r)) r.Set(c["48"], n++);
    }
}
