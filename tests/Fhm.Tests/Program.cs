// Runs against a COPY of a real league folder: Fhm.Tests <folder.lg> <work folder>
using System.Diagnostics;
using System.Security.Cryptography;
using Fhm.Core;

if (args.Length != 2) { Console.WriteLine("usage: Fhm.Tests <copy of a .lg folder> <empty work folder>"); return 2; }
string source = Path.GetFullPath(args[0]), work = Path.GetFullPath(args[1]);
if (source.StartsWith(SaveGame.DefaultRoot, StringComparison.OrdinalIgnoreCase)) { Console.WriteLine("Refusing to test inside the game's own save folder."); return 2; }
Directory.CreateDirectory(work);
int failed = 0;
void Check(string what, bool ok, string detail = "") { if (!ok) failed++; Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}{(detail == "" ? "" : "  - " + detail)}"); }
static string Hash(string f) { using var s = File.OpenRead(f); return Convert.ToHexString(SHA256.HashData(s)); }
static Dictionary<string, string> HashAll(string dir) => Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).ToDictionary(f => Path.GetRelativePath(dir, f), Hash);
static List<int> Diff(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b) { var l = new List<int>(); for (int i = 0; i < Math.Min(a.Length, b.Length); i++) if (a[i] != b[i]) l.Add(i); return l; }

var before = HashAll(source);
var sw = Stopwatch.StartNew();
var save = new SaveGame(source);
Console.WriteLine($"loaded {save.Name}, game date {save.Today}, {save.Players.Count} players, {save.Teams.Count} teams, {save.Staff.Count} staff in {sw.ElapsedMilliseconds} ms");

foreach (var f in new[] { save.Players, save.Teams, save.Staff, save.Leagues, save.Rules, save.Trades, save.Retired })
{
    string t = Path.Combine(work, f.Schema.FileName);
    using (var s = File.Create(t)) f.WriteTo(s);
    Check($"round trip {f.Schema.FileName}", Hash(t) == Hash(f.Path));
    for (int i = 0; i < f.Count; i += Math.Max(1, f.Count / 300)) f.Put(i, f.Get(i));
    Check($"re-storing unedited {f.Schema.FileName} records is not an edit", !f.IsDirty);
}
{
    string t = Path.Combine(work, "names.dat");
    using (var s = File.Create(t)) save.Names.WriteTo(s);
    Check("round trip names.dat", Hash(t) == Hash(save.Names.Path));
}

// The rating formulas against the values the game itself stored.
{
    int n = 0, abilityOk = 0, potN = 0, potOk = 0, potClose = 0, goalie = 0, goalieOk = 0; double worst = 0;
    for (int i = 0; i < save.Players.Count; i++)
    {
        var r = save.Players.Get(i);
        if (r.Flag("4f")) continue;
        var (a, p) = PlayerEdit.Calculate(save, i);
        n++; if (Math.Abs(a - r.Number("670")) < 0.005) abilityOk++;
        if (PlayerEdit.AgeOn(PlayerEdit.Birthday(r), save.Today) > 45) continue;
        double d = Math.Abs(p - r.Number("678"));
        if (r.Int("38") == 0) { goalie++; if (d < 0.005) goalieOk++; } else { potN++; if (d < 0.005) potOk++; if (d < 0.15) potClose++; }
        worst = Math.Max(worst, d);
    }
    Check("ability formula matches the game", abilityOk > n * 0.98, $"{abilityOk}/{n} exact");
    Check("potential formula is close to the game", potClose + goalieOk > (potN + goalie) * 0.95, $"skaters {potOk}/{potN} exact, {potClose} within 0.15; goalies {goalieOk}/{goalie} exact; worst {worst:0.00}");
}

int Find(string first, string last) => Enumerable.Range(0, save.Players.Count).First(i => { var r = save.Players.Get(i); return save.Names[r.Int("18")] == first && save.Names[r.Int("1c")] == last && !r.Flag("4f"); });
int carlson = Find("John", "Carlson"), michkov = Find("Matvei", "Michkov"), bob = Find("Sergei", "Bobrovsky");

// A single attribute edit must touch that byte and the derived ratings, nothing else.
{
    var e = new PlayerEdit(save, michkov);
    var orig = e.Rec.Data.ToArray();
    int old = e.Rec.Int("2c4");
    e.Set("2c4", 20);
    var allowed = new[] { "2c4", "300", "670", "678", "8a4", "8a6" }.SelectMany(f => Enumerable.Range(e.Rec.Root[f].Offset, e.Rec.Root[f].Node.Size)).ToHashSet();
    var diff = Diff(orig, e.Rec.Data);
    Check("attribute edit changes only the attribute and derived ratings", orig.Length == e.Rec.Data.Length && diff.All(allowed.Contains) && diff.Contains(e.Rec.Root["2c4"].Offset), $"shooting accuracy {old} -> 20, ability {save.Players.Original(michkov).Length} bytes, {diff.Count} changed");
    e.Set("2c4", old);
    Check("setting the value back is not an edit", !save.Players.IsEdited(michkov));
    for (int f = 0x2c0; f <= 0x2e8; f++) e.Set(f.ToString("x"), 20);
    var fresh = save.Players.Schema;
    var o = new Record(save.Players.Original(michkov).ToArray(), fresh);
    for (int f = 0x2c0; f <= 0x2e8; f++) e.Set(f.ToString("x"), o.Int(f.ToString("x")));
    Check("maxing everything and undoing it by hand restores the player exactly", !save.Players.IsEdited(michkov));
    e.Set("2c4", 20);
    e.Revert();
    Check("revert", !save.Players.IsDirty);
    double pot0 = e.Rec.Number("678");
    e.Set("300", 1000); e.Set("2fc", 1000);
    Check("raising potential raises the cached potential only", e.Rec.Number("678") > pot0 && e.Rec.Number("670") == save.Players.Get(michkov).Number("670"), $"{pot0:0.00} -> {e.Rec.Number("678"):0.00}");
}
{
    var e = new PlayerEdit(save, carlson);
    var c = e.Contract!;
    int year = e.Rec.Int(c["6a"]);
    Check("current contract year matches the cap hit", e.Rec.Int(PlayerEdit.SalarySlots(c)[year * 2]["v1"]) == e.Rec.Int(c["20"]), $"year {year + 1}, {e.Rec.Int(c["20"]):N0}");
    e.Set(PlayerEdit.SalarySlots(c)[year * 2]["v1"], 1_000_000);
    e.Set(e.Contract!["20"], 1_000_000);
    e.SetName(true, "Johnathan-Test");
    Check("renamed player", e.FirstName == "Johnathan-Test" && save.Names.IsDirty);
}
{
    var e = new PlayerEdit(save, bob);
    double a0 = e.Rec.Number("670");
    for (int f = 0x2ce; f <= 0x2d8; f++) e.Set(f.ToString("x"), 20);
    Check("maxed goalie", e.Rec.Number("670") > a0 && e.Rec.Int("304") == 1000, $"ability {a0:0.00} -> {e.Rec.Number("670"):0.00}");
}
{
    var t = save.Teams.Get(0);
    t.Set("874", 200_000_000); t.SetText("str4", "Habitants Test Longer Name");
    save.Teams.Put(0, t);
}

// Save as new league, reload, compare.
string newRoot = Path.Combine(work, "new"); if (Directory.Exists(newRoot)) Directory.Delete(newRoot, true); Directory.CreateDirectory(newRoot);
string created = save.SaveAsNewLeague("Edited", newRoot);
Check("saving as a new league leaves the source untouched", HashAll(source).OrderBy(k => k.Key).SequenceEqual(before.OrderBy(k => k.Key)));
var after = HashAll(created);
Check("only the edited files differ in the new league", after.Keys.ToHashSet().SetEquals(before.Keys) && after.Where(k => before[k.Key] != k.Value).Select(k => k.Key).ToHashSet().SetEquals(["players.dat", "teams.dat", "names.dat"]), string.Join(", ", after.Where(k => before[k.Key] != k.Value).Select(k => k.Key)));
var re = new SaveGame(created);
int otherDiffs = 0;
for (int i = 0; i < save.Players.Count; i++) if (i != carlson && i != bob && i != michkov && !re.Players.Raw(i).SequenceEqual(save.Players.Original(i))) otherDiffs++;
for (int i = 1; i < save.Teams.Count; i++) if (!re.Teams.Raw(i).SequenceEqual(save.Teams.Original(i))) otherDiffs++;
Check("every other player and team is byte-identical", otherDiffs == 0);
Check("edits survive a reload", new PlayerEdit(re, carlson).FirstName == "Johnathan-Test" && re.Teams.Get(0).Text("str4") == "Habitants Test Longer Name" && re.Teams.Get(0).Int("874") == 200_000_000 && re.Players.Get(bob).Int("2d2") == 20);

// Overwriting save with backup, on the copy we just made.
{
    var e = new PlayerEdit(re, bob); e.Set("2ce", 5);
    string h = Hash(Path.Combine(created, "players.dat"));
    string backup = re.Save(Path.Combine(work, "backups"));
    Check("save makes a backup of the original", Hash(Path.Combine(backup, "players.dat")) == h && Hash(Path.Combine(created, "players.dat")) != h);
    Check("no temporary files left", !Directory.EnumerateFiles(created, "*.editor-tmp").Any());
    var stale = new SaveGame(created); new PlayerEdit(stale, bob).Set("2ce", 6);
    File.SetLastWriteTimeUtc(Path.Combine(created, "players.dat"), DateTime.UtcNow.AddSeconds(5));
    bool refused = false; try { stale.Save(Path.Combine(work, "backups")); } catch (IOException) { refused = true; }
    Check("refuses to overwrite a league the game has saved since", refused);
}
{
    string p = Path.Combine(work, "bad.dat"); var b = File.ReadAllBytes(save.Teams.Path); b[3] = 64; File.WriteAllBytes(p, b);
    bool refused = false; try { DatFile.Load(p, FileSchema.For("teams")); } catch (SaveFormatException) { refused = true; }
    Check("refuses an unknown format version", refused);
    File.WriteAllBytes(p, File.ReadAllBytes(save.Teams.Path)[..^3]);
    refused = false; try { DatFile.Load(p, FileSchema.For("teams")); } catch (SaveFormatException) { refused = true; }
    Check("refuses a truncated file", refused);
}
RosterTests.Run(source, work, Check);
ReleaseTests.Run(source, work, Check);
NewFeatureTests.Run(source, work, Check);
LimitTests.Run(source, work, Check);
FamilyTests.Run(source, work, Check);
StaffTests.Run(source, work, Check);
DetailTests.Run(source, work, Check);
RulesTests.Run(source, work, Check);
ExperimentalTests.Run(source, work, Check);
NationalTests.Run(source, work, Check);
Console.WriteLine(failed == 0 ? "ALL PASSED" : $"{failed} FAILED");
return failed == 0 ? 0 : 1;
