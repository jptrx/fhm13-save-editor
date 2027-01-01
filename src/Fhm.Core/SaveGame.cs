using System.Buffers.Binary;
using System.Diagnostics;

namespace Fhm.Core;

/// <summary>A loaded league folder (saved_games\NAME.lg).</summary>
public sealed class SaveGame
{
    public string Folder { get; }
    public string Name => System.IO.Path.GetFileNameWithoutExtension(Folder);
    public DateOnly Today { get; }
    public DatFile Players { get; }
    public DatFile Teams { get; }
    public DatFile Staff { get; }
    public DatFile Leagues { get; }
    public DatFile Rules { get; }
    public DatFile Trades { get; }
    public DatFile Arenas { get; }
    /// <summary>Players who retired before the league was saved. It's a big file that few edits need, so it's read when it's first asked for.</summary>
    public DatFile Retired => _retired.Value;
    private readonly Lazy<DatFile> _retired;
    /// <summary>The drafts and the playoffs of every league. Only the experimental features use them, so they're read when those are.</summary>
    public DatFile Drafts => _drafts.Value;
    public DatFile Playoffs => _playoffs.Value;
    public bool DraftsOpen => _drafts.IsValueCreated;
    public bool PlayoffsOpen => _playoffs.IsValueCreated;
    private readonly Lazy<DatFile> _drafts, _playoffs;
    public Family Family => _family.Value;
    private readonly Lazy<Family> _family;
    public Places Places { get; }
    public NamesFile Names { get; }
    public string[] Nations { get; }
    internal int[] Continents { get; }   // by nation
    /// <summary>Internal role names ("Enf Centre (1980)") and their display names.</summary>
    public (string Code, string Display)[] Roles { get; }
    public IReadOnlyDictionary<int, string> Injuries { get; }
    public Roster Roster { get; }
    /// <summary>The names of the tactics a team can choose: number, kind (see <see cref="Tactics"/>) and name.</summary>
    public (int Id, int Kind, string Name)[] TacticNames { get; }
    /// <summary>The teams managed by human players.</summary>
    public int[] ManagedTeams { get; }
    internal SideFiles Side { get; }

    private readonly Dictionary<string, (long Length, DateTime Time)> _stamps = [];

    private IEnumerable<DatFile> Files => new[] { Players, Teams, Staff, Leagues, Rules, Trades, Arenas }.Concat(new[] { _retired, _drafts, _playoffs }.Where(f => f.IsValueCreated).Select(f => f.Value));
    internal const int JulianDay = 1721426;   // day 0 of .NET's calendar, in the days the game counts
    public string Nickname(Record person) => Names[person.Int("20")];
    /// <summary>Sets the nickname of a player or a staff member; an empty one takes it away.</summary>
    public void SetNickname(Record person, string nickname) => person.Set("20", nickname.Trim() is { Length: > 0 } n ? Names.GetOrAdd(n, person.Int("18")) : -1);
    public bool IsDirty => Names.IsDirty || Files.Any(f => f.IsDirty);
    public int EditedRecords => Files.Sum(f => f.EditedCount);

    public static string DefaultRoot => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Out of the Park Developments", "Franchise Hockey Manager 13", "saved_games");
    public static string DefaultBackupRoot => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "FHM 13 Editor Backups");

    public static bool IsGameRunning()
    {
        var p = Process.GetProcessesByName("fhm13");
        foreach (var x in p) x.Dispose();
        return p.Length > 0;
    }

    public static IEnumerable<string> FindLeagues(string root) => !Directory.Exists(root) ? [] :
        Directory.EnumerateDirectories(root, "*.lg").Where(d => File.Exists(System.IO.Path.Combine(d, "players.dat")))
            .OrderByDescending(d => File.GetLastWriteTimeUtc(System.IO.Path.Combine(d, "players.dat")));

    /// <summary>Who lost a job to whom since the league was opened, so that undoing the one also undoes the other.</summary>
    internal Dictionary<int, List<StaffJobs.LostJob>> LostJobs { get; } = [];

    public SaveGame(string folder)
    {
        Folder = System.IO.Path.GetFullPath(folder);
        DatFile Open(string name) => DatFile.Load(Stamp(name + ".dat"), FileSchema.For(name));
        (Players, Teams, Staff, Leagues, Rules, Trades, Arenas) = (Open("players"), Open("teams"), Open("personal"), Open("leagues"), Open("rules"), Open("trade"), Open("arenas"));
        string retired = Stamp("retired.dat");
        _retired = new(() => DatFile.Load(retired, Players.Schema.In("retired")));
        _family = new(() => new Family(this));
        (string drafts, string playoffs) = (Stamp("draft.dat"), Stamp("tournaments.dat"));
        _drafts = new(() => DatFile.Load(drafts, FileSchema.For("draft")));
        _playoffs = new(() => DatFile.Load(playoffs, FileSchema.For("tournaments")));
        Names = new NamesFile(Stamp("names.dat"));
        Open("league_event");   // edited when a deadline moves; read here so that an unknown layout is noticed before any edits
        var nations = Open("nations");
        Nations = [.. Enumerable.Range(0, nations.Count).Select(i => nations.Get(i).Text("str1") ?? "")];
        Continents = [.. Enumerable.Range(0, nations.Count).Select(i => nations.Get(i).Int("9c"))];
        Places = new Places(DatFile.ReadAllShared(Stamp("cities.dat")), DatFile.ReadAllShared(Stamp("states.dat")), Nations);
        var roles = Open("template");
        Roles = [.. Enumerable.Range(0, roles.Count).Select(i => roles.Get(i)).Select(r => (r.Text("str1") ?? "", r.Text("str2") ?? ""))];
        Today = ReadDate(File.ReadAllBytes(Stamp("world.dat")));
        Injuries = ReadInjuries(File.ReadAllBytes(System.IO.Path.Combine(Folder, "injuries.dat")));
        TacticNames = ReadTactics(File.ReadAllBytes(System.IO.Path.Combine(Folder, "team_tactics.dat")));
        (int playerId, int staffId) = (Highest(Players, "90"), Highest(Staff, "2a4"));
        Side = new SideFiles(f => DatFile.ReadAllShared(Stamp(f)), Players.Count, playerId, staffId);
        ManagedTeams = [.. Enumerable.Range(0, Staff.Count).AsParallel().AsOrdered().Select(i => Staff.Get(i)).Where(m => m.Flag("2b8") && m.Int("80") >= 0).Select(m => m.Int("80")).Distinct()];
        Roster = new Roster(this);
    }

    private static int Highest(DatFile f, string field)
    {
        var slot = f.Slots(field);
        return Enumerable.Range(0, f.Count).AsParallel().Max(i =>
        {
            Span<int> at = stackalloc int[1];
            f.Locate(i, slot, at);
            return BinaryPrimitives.ReadInt32BigEndian(f.Raw(i)[at[0]..]);
        });
    }

    private static (int, int, string)[] ReadTactics(byte[] d)
    {
        var all = new List<(int, int, string)>();
        try
        {
            int o = 8;
            for (int n = BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(4)); n > 0; n--)
            {
                int length = BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(o + 8));
                all.Add((BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(o)), BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(o + 4)), Walker.ReadString(d, o + 8) ?? ""));
                o += 12 + Math.Max(0, length) + 8;
            }
            return o == d.Length ? [.. all] : [];
        }
        catch (ArgumentException) { return []; }
    }

    private string Stamp(string file)
    {
        string p = System.IO.Path.Combine(Folder, file);
        if (!File.Exists(p)) throw new SaveFormatException($"{file} is missing from {Folder}.");
        var i = new FileInfo(p);
        _stamps[file] = (i.Length, i.LastWriteTimeUtc);
        return p;
    }

    private static DateOnly ReadDate(byte[] world)
    {
        // i32 version, i32 n, n x i32, then the current date as a Julian day.
        int o = 8 + 4 * BinaryPrimitives.ReadInt32BigEndian(world.AsSpan(4));
        long jd = BinaryPrimitives.ReadInt64BigEndian(world.AsSpan(o));
        if (jd is < 2360000 or > 2600000) throw new SaveFormatException("world.dat: the current game date could not be read.");
        return DateOnly.FromDayNumber((int)(jd - 1721426));
    }

    /// <summary>Names of the injury types. They are only shown, so an unknown layout just leaves them out.</summary>
    private static Dictionary<int, string> ReadInjuries(byte[] d)
    {
        var names = new Dictionary<int, string>();
        try
        {
            int o = 8;
            for (int n = BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(4)); n > 0; n--)
            {
                int id = BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(o));
                string name = Walker.ReadString(d, o += 6) ?? "";
                for (int s = 0; s < 2; s++) o += 4 + BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(o));
                names[id] = name;
                o += 20;
            }
            return o == d.Length ? names : [];
        }
        catch (ArgumentException) { return []; }
    }

    /// <summary>Runs a write with the teams tidied up for players who left them; the tidying is redone on every save.</summary>
    private T WithRosterChanges<T>(Func<T> write)
    {
        var before = Roster.TidyTeams();
        try { return write(); }
        finally { foreach (var (i, r) in before) Teams.Put(i, r); }
    }

    /// <summary>True if the game (or anything else) has rewritten the save since it was opened here.</summary>
    public bool ChangedOnDisk() => _stamps.Any(s =>
    {
        var i = new FileInfo(System.IO.Path.Combine(Folder, s.Key));
        return !i.Exists || i.Length != s.Value.Length || i.LastWriteTimeUtc != s.Value.Time;
    });

    private sealed record PendingFile(string File, Action<Stream> Write, Action<string> Check);

    private List<PendingFile> Pending()
    {
        var l = Files.Where(f => f.IsDirty).Select(f => new PendingFile(f.Schema.FileName, f.WriteTo, t => DatFile.Load(t, f.Schema))).ToList();
        if (Names.IsDirty) l.Add(new("names.dat", Names.WriteTo, t => _ = new NamesFile(t)));
        if (LeagueRules.Calendar(this, () => DatFile.Load(System.IO.Path.Combine(Folder, "league_event.dat"), FileSchema.For("league_event"))) is { } calendar)
            l.Add(new("league_event.dat", calendar.WriteTo, t => DatFile.Load(t, calendar.Schema)));
        l.AddRange(Side.Pending(Players.AddedCount, Staff.AddedCount).Select(f => new PendingFile(f.File, f.Write, t => _ = new FileInfo(t).Length > 8 ? 0 : throw new SaveFormatException($"{f.File} could not be written."))));
        return l;
    }

    /// <summary>Overwrites this league. The originals of every changed file are copied to a backup folder first.</summary>
    /// <returns>The backup folder.</returns>
    public string Save(string? backupRoot = null) => WithRosterChanges(() => WriteOver(backupRoot));
    private string WriteOver(string? backupRoot)
    {
        if (ChangedOnDisk()) throw new IOException("This league was saved again by the game after you opened it here. Reopen it so your edits go on top of the latest save.");
        var pending = Pending();
        string backup = System.IO.Path.Combine(backupRoot ?? DefaultBackupRoot, Name, DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss.fff"));
        Directory.CreateDirectory(backup);
        var temps = WriteTemps(pending, Folder);
        var replaced = new List<string>();
        try
        {
            foreach (var (file, _, _) in pending) File.Copy(System.IO.Path.Combine(Folder, file), System.IO.Path.Combine(backup, file));
            foreach (var (file, _, _) in pending)
            {
                File.Move(temps[file], System.IO.Path.Combine(Folder, file), overwrite: true);
                replaced.Add(file);
            }
        }
        catch
        {
            // The files refer to each other, so never leave a half-updated league behind.
            foreach (var file in replaced) File.Copy(System.IO.Path.Combine(backup, file), System.IO.Path.Combine(Folder, file), overwrite: true);
            foreach (var t in temps.Values) File.Delete(t);
            throw;
        }
        return backup;
    }

    /// <summary>Writes the edited league as a new league folder next to this one; the original is not touched.</summary>
    public string SaveAsNewLeague(string name, string? root = null) => WithRosterChanges(() => WriteCopy(name, root));
    private string WriteCopy(string name, string? root)
    {
        name = name.Trim();
        if (name.Length == 0 || name.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0 || name.EndsWith('.')) throw new ArgumentException("That name can't be used for a league folder.");
        if (ChangedOnDisk()) throw new IOException("This league was saved again by the game after you opened it here. Reopen it first.");
        string target = System.IO.Path.Combine(root ?? System.IO.Path.GetDirectoryName(Folder)!, name + ".lg");
        if (Directory.Exists(target)) throw new IOException($"A league called \"{name}\" already exists.");
        var pending = Pending();
        try
        {
            CopyFolder(Folder, target);
            var temps = WriteTemps(pending, target);
            foreach (var (file, t) in temps) File.Move(t, System.IO.Path.Combine(target, file), overwrite: true);
        }
        catch { if (Directory.Exists(target)) Directory.Delete(target, true); throw; }
        return target;
    }

    private static Dictionary<string, string> WriteTemps(List<PendingFile> pending, string folder)
    {
        var temps = new Dictionary<string, string>();
        try
        {
            foreach (var (file, write, check) in pending)
            {
                string t = temps[file] = System.IO.Path.Combine(folder, file + ".editor-tmp");
                using (var s = File.Create(t)) { write(s); s.Flush(true); }
                // Read it back completely before it may replace anything.
                check(t);
            }
            return temps;
        }
        catch { foreach (var t in temps.Values) File.Delete(t); throw; }
    }

    private static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.EnumerateFiles(from)) File.Copy(f, System.IO.Path.Combine(to, System.IO.Path.GetFileName(f)));
        foreach (var d in Directory.EnumerateDirectories(from)) CopyFolder(d, System.IO.Path.Combine(to, System.IO.Path.GetFileName(d)));
    }
}
