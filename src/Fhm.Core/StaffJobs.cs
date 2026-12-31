namespace Fhm.Core;

/// <summary>Jobs of staff: who works where, and what happens at the club when that changes.</summary>
public static class StaffJobs
{
    public static readonly (int Role, string Name)[] Roles = [(1, "General Manager"), (2, "Head Coach"), (0, "GM / Head Coach"), (5, "Assistant Coach"), (4, "Scout"), (7, "Trainer")];
    private const int BothJobs = 0, JobEntry = 8;   // numbers in one entry of the job history: team, salary, start and end date
    internal static readonly string[] AllDesks = ["68", "6c", "548", "54c", "550", "554", "558"];

    /// <summary>Where a team keeps who does a job. One person can hold both of the first two.</summary>
    private static string[] Desks(int role) => role switch { 0 => ["68", "6c"], 2 => ["68"], 1 => ["6c"], 5 => ["548", "54c", "550", "554"], 7 => ["558"], _ => [] };

    /// <summary>Who has to go when someone else takes this job, if anyone. Only coaches and managers are one of a kind.</summary>
    public static int[] Holders(SaveGame save, int staff, int role, int team)
    {
        if (role is not (0 or 1 or 2)) return [];
        var t = save.Teams.Get(team);
        return [.. Desks(role).Select(d => t.Int(d)).Where(i => i >= 0 && i < save.Staff.Count && i != staff && save.Staff.Get(i).Int("80") == team).Distinct()];
    }

    /// <summary>Why someone can't get a job at a team, or null.</summary>
    public static string? CantAssign(SaveGame save, int staff, int role, int team)
    {
        var r = save.Staff.Get(staff);
        if (r.Flag("2b8")) return "This is a manager played by a person. Change their job in the game.";
        if (r.Flag("4f")) return "This staff member has retired.";
        if (Roles.All(j => j.Role != r.Int("88"))) return "The editor can only give jobs to coaches, managers, scouts and trainers.";
        if (Roles.All(j => j.Role != role)) return "The editor doesn't know this job.";
        return Holders(save, staff, role, team).Any(h => save.Staff.Get(h).Flag("2b8")) ? "A person plays the manager who has this job." : null;
    }

    /// <summary>Gives someone a job, wherever they worked before. Whoever had a job that only one can have is let go.</summary>
    public static void Assign(SaveGame save, int staff, int role, int team, int salary, int years)
    {
        if (CantAssign(save, staff, role, team) is { } why) throw new InvalidOperationException(why);
        foreach (int h in Holders(save, staff, role, team))
        {
            var t0 = save.Teams.Get(team);
            var lost = new LostJob(h, save.Staff.Get(h), team, [.. AllDesks.Where(d => t0.Int(d) == h)]);
            LetGo(save, h);
            if (!save.LostJobs.TryGetValue(staff, out var others)) save.LostJobs[staff] = others = [];
            others.Add(lost);
        }
        bool stays = save.Staff.Get(staff).Int("80") == team;
        if (stays) LeaveDesks(save, staff, team); else LetGo(save, staff);
        var r = save.Staff.Get(staff);
        r.Set("80", team); r.Set("88", role); r.Set("178", years); r.Set("2bc", salary); r.Set("18e", 0); r.Set("190", 0);
        if (!stays)
        {
            var today = save.Today;
            foreach (int v in new[] { team, salary, today.Year, today.Month, today.Day, -1, -1, -1 })
            {
                var item = Record.NewItem(r.Root["list3"]);
                item.Set("10", v);
                r.Add(r.Root["list3"], item);
            }
            r.Set("19a", r.Int("19a") + 1);
        }
        save.Staff.Put(staff, r);

        var t = save.Teams.Get(team);
        var desks = role == BothJobs ? Desks(role) : Desks(role).Where(d => t.Int(d) < 0).Take(1);   // teams can have more staff than desks
        foreach (var d in desks) t.Set(d, staff);
        save.Teams.Put(team, t);
    }

    /// <summary>Someone who was let go because another got the job, as they were before that.</summary>
    internal sealed record LostJob(int Staff, Record Before, int Team, string[] Desks);

    /// <summary>Gives back the jobs that others lost to this person, unless they have found something else or the desk is taken.</summary>
    internal static void GiveBackJobs(SaveGame save, int staff)
    {
        if (!save.LostJobs.Remove(staff, out var lost)) return;
        foreach (var j in lost)
        {
            var (r, t) = (save.Staff.Get(j.Staff), save.Teams.Get(j.Team));
            if (r.Int("80") >= 0 || r.Flag("4f") || j.Desks.Any(d => t.Int(d) >= 0)) continue;
            foreach (var f in new[] { "80", "e8", "178", "2bc" }) r.Set(f, j.Before.Int(f));
            var (jobs, old) = (r.Root["list3"].Items, j.Before.Root["list3"].Items);
            if (jobs.Length == old.Length && jobs.Length >= JobEntry)
                foreach (int k in new[] { 1, 2, 3 }) r.Set(jobs[^k]["10"], j.Before.Int(old[^k]["10"]));
            save.Staff.Put(j.Staff, r);
            foreach (var d in j.Desks) t.Set(d, j.Staff);
            save.Teams.Put(j.Team, t);
        }
    }

    /// <summary>Ends someone's job without severance.</summary>
    public static void LetGo(SaveGame save, int staff)
    {
        var r = save.Staff.Get(staff);
        int team = r.Int("80");
        if (team < 0) return;
        if (r.Flag("2b8")) throw new InvalidOperationException("This is a manager played by a person. Change their job in the game.");
        LeaveDesks(save, staff, team);
        r.Set("80", -1); r.Set("e8", -1); r.Set("178", 0); r.Set("2bc", 0);
        var jobs = r.Root["list3"].Items;
        if (jobs.Length >= JobEntry && jobs.Length == r.Int("19a") * JobEntry && r.Int(jobs[^3]["10"]) < 0)
        {
            var today = save.Today;
            r.Set(jobs[^3]["10"], today.Year); r.Set(jobs[^2]["10"], today.Month); r.Set(jobs[^1]["10"], today.Day);
        }
        save.Staff.Put(staff, r);
    }

    private static void LeaveDesks(SaveGame save, int staff, int team)
    {
        var t = save.Teams.Get(team);
        foreach (var d in AllDesks.Append("70")) if (t.Int(d) == staff) t.Set(d, -1);
        save.Teams.Put(team, t);
    }

    /// <summary>Puts someone back behind the desks they had on disk, unless somebody else sits there now.</summary>
    internal static void RestoreDesks(SaveGame save, int staff)
    {
        int team = save.Staff.Get(staff).Int("80");
        if (team < 0) return;
        Record t = save.Teams.Get(team), was = new(save.Teams.Original(team).ToArray(), save.Teams.Schema);
        foreach (var d in AllDesks.Append("70")) if (was.Int(d) == staff && t.Int(d) < 0) t.Set(d, staff);
        save.Teams.Put(team, t);
    }

    public static void Retire(SaveGame save, int staff)
    {
        LetGo(save, staff);
        var r = save.Staff.Get(staff);
        r.Set("4f", 1);
        save.Staff.Put(staff, r);
    }

    public static void Return(SaveGame save, int staff)
    {
        var r = save.Staff.Get(staff);
        r.Set("4f", 0);
        save.Staff.Put(staff, r);
    }
}
