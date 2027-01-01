namespace Fhm.Core;

/// <summary>One league rule applied to one team.</summary>
/// <param name="Over">How far over the limit the team is; 0 when it's fine.</param>
/// <param name="Applies">False when the limit isn't enforced right now, such as roster size in the off-season.</param>
public sealed record RuleCheck(string Rule, string Text, double Over, bool Applies)
{
    public bool Broken => Over > 0 && Applies;
}

/// <summary>Where a team stands against the rules of its league.</summary>
public sealed class TeamStatus
{
    private const int NoLimit = 99;
    public int Team { get; }
    public int Active { get; private init; }
    public int Contracts { get; private init; }
    /// <summary>What counts against the cap, or the salaries for this season where there is no cap.</summary>
    public double Payroll { get; private init; }
    public double Cap { get; private init; }
    public IReadOnlyList<RuleCheck> Checks { get; private init; } = [];

    private TeamStatus(int team) => Team = team;

    /// <param name="original">Look at the league as it is on disk, without the edits.</param>
    public static TeamStatus? Of(SaveGame save, int team, bool original = false)
    {
        var teams = save.Teams;
        Record T(int i) => original ? new Record(teams.Original(i).ToArray(), teams.Schema) : teams.Get(i);
        var t = T(team);
        int league = t.Int("824");
        if (league < 0) return null;
        var l = save.Leagues.Get(league);
        int id = l.Int("63a");
        if (id >= save.Rules.Count) return null;
        var rules = original ? new Record(save.Rules.Original(id).ToArray(), save.Rules.Schema) : save.Rules.Get(id);
        bool season = l.Int("668") == 0;

        var players = Players(save, team, original).ToList();
        var active = players.Where(p => p.Int("80") == team && p.Int("86c") == 0 && !p.Flag("4f")).ToList();
        var owned = players.Where(p => p.Int("864") == team && p.Int("868") == team && !p.Flag("73a") && PlayerEdit.ActiveContract(p) is not null).ToList();

        double cap = Math.Max(0, rules.Number("1ec")), floor = Math.Max(0, rules.Number("1f0")), payroll = 0;
        int oldest = (save.Today.Month >= 7 ? save.Today.Year : save.Today.Year - 1) - 22;
        foreach (var p in owned)
        {
            var c = PlayerEdit.ActiveContract(p)!;
            int year = p.Int(c["6a"]) * 2;
            var slots = PlayerEdit.SalarySlots(c);
            if (cap > 0) payroll += p.Flag("4f") || p.Int("86c") == 3 ? 0 : CapHit(rules, p, c, p.Int("80") == team, oldest);
            else if (year < slots.Length) payroll += Math.Max(0, p.Number(slots[year]["v1"]));
        }
        if (t.Root["list27"].Items is [var now, ..]) payroll += t.Number(now["10"]);
        if (!original) payroll += save.Roster.Unbooked(team).Buyouts;

        var checks = new List<RuleCheck>();
        int limit = rules.Int("1fa");
        checks.Add(limit is > 0 and < NoLimit
            ? new("Roster size", $"Active roster: {active.Count} of {limit}" + (active.Count > limit ? season ? $" - {active.Count - limit} too many" : $" - cut {active.Count - limit} before the season starts" : ""), Math.Max(0, active.Count - limit), season)
            : new("Roster size", $"Active roster: {active.Count} (no limit)", 0, false));
        int signed = owned.Count, most = rules.Int("1fc");
        if (most is > 0 and < NoLimit) checks.Add(new("Contracts", $"Contracts: {signed} of {most}" + (signed > most ? $" - {signed - most} too many" : ""), Math.Max(0, signed - most), cap > 0));   // the game lets teams in small leagues go over
        if (cap > 0)
        {
            // In the season a team may also use the cap space it saved up earlier in it; the team's own cap has that included. Outside the season the game
            // stretches the cap by 10%, except during the playoffs of some leagues. Players on long-term injured reserve add the lowest salary each.
            double allowed = season ? Math.Max(1, t.Number("4dc")) : l.Int("668") == 1 && rules.Flag("1b4") ? cap : cap * 1.1;
            allowed += Math.Max(0, rules.Number("14")) * players.Count(p => p.Int("80") == team && p.Int("86c") == 4);
            string text;
            if (season) text = $"Salary cap: {payroll:N0} of {allowed:N0} - " + (payroll > allowed ? $"{payroll - allowed:N0} over" : $"{allowed - payroll:N0} left") + (allowed != cap ? $" ({cap:N0} adjusted by the team's spending this season)" : "");
            else text = $"Salary cap: {payroll:N0} of {cap:N0} - " + (payroll > allowed ? $"{payroll - allowed:N0} over" : payroll > cap ? $"{payroll - cap:N0} over the season's cap, allowed until the season starts" : $"{cap - payroll:N0} left");
            checks.Add(new("Salary cap", text, Math.Max(0, payroll - allowed), true));
            if (floor > 0) checks.Add(new("Salary floor", $"Salary floor: {floor:N0}" + (payroll < floor ? $" - {floor - payroll:N0} short" : " - met"), Math.Max(0, floor - payroll), season));
        }
        else checks.Add(new("Salary cap", $"No salary cap. Salaries this season: {payroll:N0} of a {t.Number("874"):N0} budget", 0, false));
        int foreign = rules.Int("v4");
        if (foreign is > 0 and < NoLimit)
        {
            int home = l.Int("662"), have = active.Count(p => p.Int("68") != home && !(rules.Flag("a9") && (p.Int("6a") == home || p.Int("6c") == home)));
            checks.Add(new("Foreign players", $"Foreign players: {have} of {foreign}" + (have > foreign ? $" - {have - foreign} too many" : ""), Math.Max(0, have - foreign), season));
        }
        return new TeamStatus(team) { Active = active.Count, Contracts = signed, Payroll = payroll, Cap = cap, Checks = checks };
    }

    /// <summary>What a contract counts against the cap.</summary>
    /// <param name="bornBy">Some leagues don't count younger players: those who were born after this year.</param>
    private static double CapHit(Record rules, Record p, Group contract, bool here, int bornBy)
    {
        bool yearly = rules.Int("1ac") == 1;
        if (yearly && p.Int("year") > bornBy) return 0;
        double hit = p.Number(contract["20"]);
        if (hit <= 0)
        {
            // Outside the NHL contracts have no cap hit of their own. This season's salary counts in some leagues, and the average of all the years in the others.
            var years = PlayerEdit.SalarySlots(contract).Where((_, i) => i % 2 == 0).Select(y => p.Number(y["v1"])).ToList();
            int year = p.Int(contract["6a"]);
            hit = yearly ? year < years.Count ? years[year] : 0 : years.Where(y => y > -1).DefaultIfEmpty(0).Average();
        }
        if (here) return Math.Max(0, hit);
        // On a farm team only the part over a limit counts, or nothing in leagues without such a limit.
        double hidden = rules.Number("1c");
        return hidden > 0 ? Math.Max(0, hit - hidden - Math.Max(0, rules.Number("14"))) : 0;
    }

    private static IEnumerable<Record> Players(SaveGame save, int team, bool original)
    {
        var file = save.Players;
        if (!original)
        {
            foreach (int i in save.Roster.PlayersOf(team).Union(save.Roster.OwnedBy(team))) yield return file.Get(i);
            yield break;
        }
        foreach (int i in save.Roster.PlayersOf(team).Union(save.Roster.OwnedBy(team)).Union(file.EditedIndexes))
        {
            if (i >= file.SavedCount) continue;
            var r = new Record(file.Original(i).ToArray(), file.Schema);
            if (r.Int("80") == team || r.Int("864") == team) yield return r;
        }
    }

    /// <summary>Tries something out on a player and says where a team would stand after it, without keeping the change.</summary>
    public static TeamStatus? After(SaveGame save, int player, Action<PlayerEdit> change, int team)
    {
        var before = save.Players.Get(player);
        try { change(new PlayerEdit(save, player)); return Of(save, team); }
        finally { save.Players.Put(player, before); }
    }

    /// <summary>Limits that the edits break, or break worse than before, in the teams they touched.</summary>
    public static List<(int Team, RuleCheck Check)> NewProblems(SaveGame save)
    {
        var teams = new HashSet<int>();
        foreach (int i in save.Players.EditedIndexes)
        {
            foreach (var r in new[] { save.Players.Get(i), new Record(save.Players.Original(i).ToArray(), save.Players.Schema) })
                teams.UnionWith([r.Int("80"), r.Int("864")]);
        }
        var changedRules = save.Rules.EditedIndexes.ToHashSet();
        for (int i = 0; i < save.Teams.Count; i++)
            if (save.Teams.IsEdited(i) || (changedRules.Count > 0 && save.Teams.Get(i).Int("824") is >= 0 and var l && changedRules.Contains(save.Leagues.Get(l).Int("63a")))) teams.Add(i);
        teams.Remove(-1);
        var found = new List<(int, RuleCheck)>();
        foreach (int t in teams.Order())
        {
            if (Of(save, t) is not { } now || !now.Checks.Any(c => c.Broken)) continue;
            var was = Of(save, t, original: true)?.Checks.ToDictionary(c => c.Rule, c => c.Over) ?? [];
            found.AddRange(now.Checks.Where(c => c.Broken && c.Over > was.GetValueOrDefault(c.Rule)).Select(c => (t, c)));
        }
        return found;
    }
}
