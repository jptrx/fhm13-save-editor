namespace Fhm.Core;

/// <summary>Experimental: the settings of one of a league's drafts. Three junior leagues share one of theirs.</summary>
public sealed class LeagueDraft
{
    public const int MostRounds = 99, MostAge = 99;
    // The league's field for each of its drafts, and the teams' list with the picks for it. The third kind is left alone: teams store thousands of old picks for it.
    private static readonly (string Draft, string Picks)[] Kinds = [("678", "list21"), ("67c", "list22")];

    private readonly SaveGame _save;
    public int Index { get; }
    public Record Draft { get; }

    private LeagueDraft(SaveGame save, int index) => (_save, Index, Draft) = (save, index, save.Drafts.Get(index));

    public static List<LeagueDraft> Of(SaveGame save, Record league) =>
        [.. Kinds.Select(k => league.Int(k.Draft)).Where(i => i >= 0 && i < save.Drafts.Count).Distinct().Select(i => new LeagueDraft(save, i))];

    public string Name => Draft.Text("str1") ?? "";
    public string? Date => Draft.Int("year") > 0 ? new DateOnly(Draft.Int("year"), Draft.Int("month"), Draft.Int("day")).ToString("d MMMM yyyy") : null;
    /// <summary>The leagues that hold this draft together.</summary>
    public List<int> Leagues => LeaguesOf(_save, Index);
    private static List<int> LeaguesOf(SaveGame save, int draft) => [.. Enumerable.Range(0, save.Leagues.Count).Where(i => save.Leagues.Get(i) is var l && Kinds.Any(k => l.Int(k.Draft) == draft))];

    private void Set(string field, double value) { Draft.Set(field, value); _save.Drafts.Put(Index, Draft); }

    public int Rounds
    {
        get => Draft.Int("e8");
        set
        {
            if (value == Rounds) return;
            Set("e8", value);
            foreach (int l in Leagues) SharePicks(_save, l);
        }
    }
    public int YoungestAge { get => Draft.Int("fc"); set { Set("fc", value); if (OldestAge < value) Set("100", value); } }
    public int OldestAge { get => Draft.Int("100"); set { Set("100", value); if (YoungestAge > value) Set("fc", value); } }
    /// <summary>The team that picks last in one round picks first in the next.</summary>
    public bool Serpentine { get => Draft.Flag("3a"); set => Set("3a", value ? 1 : 0); }
    public static readonly string[] PickTrading = ["All picks", "No picks", "All but the first round"];
    public int TradablePicks { get => Draft.Int("78"); set => Set("78", value); }

    public void Undo() { Rounds = new Record(_save.Drafts.Original(Index).ToArray(), _save.Drafts.Schema).Int("e8"); _save.Drafts.Revert(Index); }

    /// <summary>
    /// Every team has its picks for the coming years. When a draft gets more rounds, each team gets its own picks in them, and with fewer rounds the extra picks go.
    /// Picks that were in the save come back as they were, whoever owns them.
    /// </summary>
    internal static void SharePicks(SaveGame save, int league, int onlyTeam = -1)
    {
        if (!save.DraftsOpen) return;
        var l = save.Leagues.Get(league);
        foreach (var (kind, field) in Kinds)
        {
            int draft = l.Int(kind);
            if (draft < 0 || draft >= save.Drafts.Count) continue;
            var d = save.Drafts.Get(draft);
            int rounds = d.Int("e8"), before = new Record(save.Drafts.Original(draft).ToArray(), save.Drafts.Schema).Int("e8");
            var teams = (onlyTeam < 0 ? Enumerable.Range(0, save.Teams.Count) : [onlyTeam]).Where(t => save.Teams.Get(t).Int("824") == league).ToList();
            int first = d.Int("year");
            foreach (int i in teams)
            {
                var t = save.Teams.Get(i);
                var had = new Record(save.Teams.Original(i).ToArray(), save.Teams.Schema);
                (int Round, int Year, byte[] Bytes)[] Picks(Record r) => [.. r.Root[field].Items.Zip(r.ItemBytes(r.Root[field]), (g, b) => (r.Int(g.Values.First()), r.Int(g.Values.ElementAt(1)), b))];
                var now = Picks(t);
                var old = Picks(had);
                var wanted = now.Where(p => p.Round <= Math.Min(rounds, before)).ToList();
                wanted.AddRange(old.Where(p => p.Round <= Math.Min(rounds, before) && !now.Any(n => n.Round == p.Round)));   // rounds that were taken away and are back
                foreach (int year in Enumerable.Range(first, 4))   // as far ahead as the game keeps picks
                    for (int round = before + 1; round <= rounds; round++)
                    {
                        var item = Record.NewItem(t.Root[field]);
                        var v = item.Root.Values.ToArray();
                        item.Set(v[0], round); item.Set(v[1], year); item.Set(v[2], i);
                        wanted.Add((round, year, item.Data));
                    }
                static IEnumerable<string> Keys(IEnumerable<(int, int, byte[] Bytes)> p) => p.Select(x => Convert.ToHexString(x.Bytes)).Order();
                var list = Keys(wanted).SequenceEqual(Keys(old)) ? old.ToList() : rounds == before ? wanted : [.. wanted.OrderBy(p => p.Year).ThenBy(p => p.Round)];
                if (list.Select(p => p.Bytes).SequenceEqual(now.Select(p => p.Bytes), ByteRows.Same)) continue;
                t.SetItems(t.Root[field], [.. list.Select(p => p.Bytes)]);
                save.Teams.Put(i, t);
            }
        }
    }

    private sealed class ByteRows : IEqualityComparer<byte[]>
    {
        public static readonly ByteRows Same = new();
        public bool Equals(byte[]? a, byte[]? b) => a.AsSpan().SequenceEqual(b);
        public int GetHashCode(byte[] b) => b.Length;
    }
}
