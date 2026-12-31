using Fhm.Core;

/// <summary>New staff in a league where nobody with the job is out of work.</summary>
static class StaffTests
{
    public static void Run(string source, string work, Action<string, bool, string> check)
    {
        var s = new SaveGame(source);
        int mine = s.ManagedTeams[0], count = s.Staff.Count;
        var all = Enumerable.Range(0, count).ToList();
        // Give every unemployed scout a job.
        int team = s.Staff.Get(all.First(i => s.Staff.Get(i) is var r && r.Int("88") == 4 && r.Int("80") >= 0)).Int("80"), hired = 0;
        foreach (int i in all)
            if (s.Staff.Get(i) is var r && r.Int("88") == 4 && r.Int("80") == -1 && !r.Flag("4f") && !r.Flag("2b8")) { r.Set("80", team); r.Set("2bc", 5000); r.Set("178", 2); s.Staff.Put(i, r); hired++; }
        // Templates are looked for in the file, so save that first.
        string root = Path.Combine(work, "staff");
        if (Directory.Exists(root)) Directory.Delete(root, true);
        Directory.CreateDirectory(root);
        if (s.IsDirty) s = new SaveGame(s.SaveAsNewLeague("Busy", root));
        var made = NewPeople.StaffRoles.Select(r => (r.Role, r.Name, Index: NewPeople.StaffMember(s, "Uusi", "Tarkkailija", 121, r.Role, new DateOnly(1980, 5, 5)))).ToList();
        foreach (var m in made)
        {
            var r = s.Staff.Get(m.Index);
            check($"staff: a new {m.Name} is out of work", r.Int("88") == m.Role && r.Int("80") == -1 && new[] { "2bc", "178", "18e", "190", "26c", "1b4" }.All(f => r.Number(f) == 0) && r.Int("1a8") == -1 && r.Int("1ac") == -1 && s.Places.States.Any(p => p.Number == r.Int("1b0") && p.Nation == 121), m.Role == 4 ? $"{hired} scouts were given jobs first" : "");
        }
        int scout = made.First(m => m.Role == 4).Index;
        check("staff: the new scout can be hired", NewPeople.CantHire(s, scout, mine) is null, "");
        NewPeople.Hire(s, scout, mine, NewPeople.UsualSalary(s, 4, mine));
        // A field that isn't a rating should have a value that unemployed staff have too.
        var idle = Enumerable.Range(0, count).Select(i => s.Staff.Get(i)).Where(r => r.Int("80") == -1 && !r.Flag("4f") && !r.Flag("2b8")).ToList();
        var fresh = new SaveGame(s.SaveAsNewLeague("Scouted", root)).Staff.Get(scout);
        check("saved: the scout works for the team", fresh.Int("80") == mine && fresh.Int("2bc") > 0 && fresh.Int("178") == 2 && fresh.Int("5c") == scout, "");
        var odd = s.Staff.Schema.Fields.Where(f => f.Kind == NodeKind.List && !idle.Any(r => r.Root[f.Name].Items.Length == fresh.Root[f.Name].Items.Length)).Select(f => f.Name).ToList();
        check("saved: nothing else is left of the old job", odd.Count == 0, string.Join(", ", odd));
        Directory.Delete(root, true);
    }
}
