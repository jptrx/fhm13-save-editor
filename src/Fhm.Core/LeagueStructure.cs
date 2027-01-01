namespace Fhm.Core;

/// <summary>Experimental: a league's conferences and divisions, and how many teams change places with the league under it.</summary>
public sealed class LeagueStructure(SaveGame save, int league, Record record)
{
    public const int MostMoving = 3;
    public sealed record Division(string Name, string Abbreviation, int[] Teams);
    public sealed record Conference(string Name, string Abbreviation, List<Division> Divisions);

    private static Group Inside(Group item) => item.Values.First() is { Node.Kind: NodeKind.Struct } s ? s.Items[0] : item;
    private Group ConferenceAt(int c) => Inside(record.Root["list20"].Items[c]);
    private Group DivisionAt(int c, int d) => Inside(ConferenceAt(c)["list1"].Items[d]);
    private void Put() => save.Leagues.Put(league, record);

    public List<Conference> Conferences => Read(record);
    private static List<Conference> Read(Record r) => [.. r.Root["list20"].Items.Select(Inside).Select(c => new Conference(Text(r, c["str1"]), Text(r, c["str2"]),
        [.. c["list1"].Items.Select(Inside).Select(d => new Division(Text(r, d["str1"]), Text(r, d["str2"]), [.. d["list1"].Items.Select(t => r.Int(t.Values.First()))]))]))];
    private static string Text(Record r, Val v) => Walker.ReadString(r.Data, v.Offset) ?? "";

    /// <summary>The game treats a league with one unnamed division as one that has none.</summary>
    public bool HasDivisions => Conferences is var c && (c.Count > 1 || c.Sum(x => x.Divisions.Count) > 1);

    public void Rename(int conference, int division, string name) { record.SetText((division < 0 ? ConferenceAt(conference) : DivisionAt(conference, division))["str1"], name); Put(); }
    public void Abbreviate(int conference, int division, string name) { record.SetText((division < 0 ? ConferenceAt(conference) : DivisionAt(conference, division))["str2"], name); Put(); }

    public static (int Conference, int Division) Find(Record league, int team)
    {
        var all = Read(league);
        for (int c = 0; c < all.Count; c++)
            for (int d = 0; d < all[c].Divisions.Count; d++)
                if (all[c].Divisions[d].Teams.Contains(team)) return (c, d);
        return (-1, -1);
    }

    /// <summary>Puts a team in another division of its league.</summary>
    public void Move(int team, int conference, int division)
    {
        var (c, d) = Find(record, team);
        if (c < 0 || (c, d) == (conference, division)) return;
        if (DivisionAt(c, d)["list1"].Items.Length <= 2) throw new InvalidOperationException("A division needs at least two teams. Move another team to this one first.");
        var before = new LeagueStructure(save, league, record).Playoffs;
        bool fitted = before?.FormatFits == true;
        byte[] old = [.. record.Data];
        var from = DivisionAt(c, d)["list1"];
        var items = record.ItemBytes(from);
        int at = Array.FindIndex(from.Items, t => record.Int(t.Values.First()) == team);
        var moved = items[at];
        items.RemoveAt(at);
        record.SetItems(from, items);
        var to = DivisionAt(conference, division)["list1"];
        record.SetItems(to, [.. record.ItemBytes(to), moved]);
        if (fitted && !Playoffs!.FormatFits)
        {
            record.Restore(old);
            throw new InvalidOperationException("The league's playoff format needs more teams than that in every conference or division. Choose another format on the Playoffs page first, or move another team in before this one.");
        }
        Put();
        Place(save, league, team);
    }
    private LeaguePlayoffs? Playoffs => LeaguePlayoffs.Of(save, league, record);

    /// <summary>A team stores where it is, too.</summary>
    internal static void Place(SaveGame save, int league, int team)
    {
        if (!save.Leagues.IsEdited(league)) return;
        var (c, d) = Find(save.Leagues.Get(league), team);
        var t = save.Teams.Get(team);
        if (c < 0 || (t.Int("828"), t.Int("82c")) == (c, d)) return;
        t.Set("828", c); t.Set("82c", d);
        save.Teams.Put(team, t);
    }

    // ---- promotion and relegation ----
    private int RulesIndex => LeagueRules.Find(save, record);
    /// <summary>The league under this one that it changes teams with, or -1 when that league isn't played.</summary>
    public int LeagueBelow => RulesIndex is >= 0 and var id && save.Rules.Get(id).Int("224") is >= 0 and var i && i < save.Leagues.Count && save.Leagues.Get(i).Flag("60c") ? i : -1;

    /// <summary>Takes back every change to the league's structure, playoffs and drafts. The league's own record is the caller's to revert, before this.</summary>
    public static void UndoAll(SaveGame save, int league)
    {
        var r = save.Leagues.Get(league);
        if (save.PlayoffsOpen) LeaguePlayoffs.Of(save, league, r)?.Undo();
        if (save.DraftsOpen) foreach (var d in LeagueDraft.Of(save, r)) d.Undo();
        foreach (int i in save.Teams.EditedIndexes)
        {
            Record t = save.Teams.Get(i), was = new(save.Teams.Original(i).ToArray(), save.Teams.Schema);
            if (t.Int("824") != league || (t.Int("828"), t.Int("82c")) == (was.Int("828"), was.Int("82c"))) continue;
            t.Set("828", was.Int("828")); t.Set("82c", was.Int("82c"));
            save.Teams.Put(i, t);
        }
    }

    /// <summary>True when something that only the experimental features change was changed in the league.</summary>
    public static bool IsEdited(SaveGame save, int league)
    {
        if (!save.PlayoffsOpen && !save.DraftsOpen && !save.Leagues.IsEdited(league) && !save.Rules.IsDirty) return false;
        var r = save.Leagues.Get(league);
        if (save.PlayoffsOpen && LeaguePlayoffs.Of(save, league, r)?.IsEdited == true) return true;
        if (save.DraftsOpen && LeagueDraft.Of(save, r).Any(d => save.Drafts.IsEdited(d.Index))) return true;
        if (save.Leagues.IsEdited(league))
        {
            var was = new Record(save.Leagues.Original(league).ToArray(), save.Leagues.Schema);
            if (r.Number("26e") != was.Number("26e") || r.Number("26f") != was.Number("26f") || !r.ItemBytes(r.Root["list20"]).SelectMany(b => b).SequenceEqual(was.ItemBytes(was.Root["list20"]).SelectMany(b => b))) return true;
        }
        int id = LeagueRules.Find(save, r);
        if (id < 0 || !save.Rules.IsEdited(id)) return false;
        Record now = save.Rules.Get(id), old = new(save.Rules.Original(id).ToArray(), save.Rules.Schema);
        return now.Number("1ec") > 0 != old.Number("1ec") > 0 || new[] { "1bc", "158", "15a", "228" }.Any(f => now.Number(f) != old.Number(f));
    }
}
