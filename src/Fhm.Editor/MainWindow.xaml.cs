using System.Collections;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using Fhm.Core;
using Microsoft.Win32;

namespace Fhm.Editor;

public partial class MainWindow : Window
{
    private sealed record FolderItem(string Path) { public override string ToString() => System.IO.Path.GetFileNameWithoutExtension(Path); }

    private const string AllLeagues = "All leagues", NoTeam = "Free agents", KeptHome = "No call-ups", AnyPosition = "Any position";
    private readonly string _root, _backups;
    private readonly DispatcherTimer _search = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer _gameCheck = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly Options _options;
    private SaveGame? _save;
    private Lookup? _lookup;
    private readonly IList[] _rows = new IList[5];
    private Dictionary<int, Row>[] _byIndex = [[], [], []];   // players, teams, staff
    private readonly HashSet<Row> _stale = [];
    private PlayerEdit? _player;
    private bool _busy;

    public MainWindow(string? root, string? backups, Options options)
    {
        InitializeComponent();
        _options = options;
        _root = root ?? SaveGame.DefaultRoot;
        _backups = backups ?? SaveGame.DefaultBackupRoot;
        PositionFilter.ItemsSource = new[] { AnyPosition, "Forwards", "Defence" }.Concat(PlayerEdit.Positions).ToList();
        PositionFilter.SelectedIndex = 0;
        _search.Tick += (_, _) => { _search.Stop(); ApplyFilter(); };
        _gameCheck.Tick += (_, _) => CheckGame();
        _gameCheck.Start();
        CheckGame();
        ListFolders(null);
        Loaded += async (_, _) => { if (LeagueFolders.Items.Count > 0) await Open(((FolderItem)LeagueFolders.Items[0]!).Path); else StatusText.Text = $"No FHM 13 leagues found in {_root}. Use “Open folder…” to pick a .lg folder."; };
    }

    private void CheckGame() => GameBanner.Visibility = SaveGame.IsGameRunning() ? Visibility.Visible : Visibility.Collapsed;

    private void ListFolders(string? select)
    {
        var items = SaveGame.FindLeagues(_root).Select(p => new FolderItem(p)).ToList();
        if (select is not null && !items.Any(i => i.Path == select)) items.Insert(0, new(select));
        _busy = true;
        LeagueFolders.ItemsSource = items;
        LeagueFolders.SelectedItem = items.FirstOrDefault(i => i.Path == select);
        _busy = false;
    }

    private async Task Open(string folder)
    {
        IsEnabled = false;
        StatusText.Text = "Loading…";
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            var (save, lookup, rows) = await Task.Run(() =>
            {
                var s = new SaveGame(folder);
                var x = new Lookup(s);
                var deals = new List<DealRow>();
                deals.AddRange(s.ManagedTeams.SelectMany(t => ContractTalk.All(s, t).Select(p => new TalkRow(x, p, t))));
                deals.AddRange(Offer.All(s).Where(o => o.IsOpen && o.TeamA >= 0 && o.TeamB >= 0).OrderByDescending(o => s.ManagedTeams.Contains(o.TeamA) || s.ManagedTeams.Contains(o.TeamB)).Select(o => new OfferRow(x, o.Index)));
                return (s, x, new IList[]
                {
                    Enumerable.Range(0, s.Players.Count).AsParallel().AsOrdered().Select(i => new PlayerRow(x, i)).OrderByDescending(r => r.Ability).ToList(),
                    Enumerable.Range(0, s.Teams.Count).Select(i => new TeamRow(x, i)).OrderByDescending(r => r.Mine).ThenByDescending(r => r.Budget).ToList(),
                    Enumerable.Range(0, s.Staff.Count).AsParallel().AsOrdered().Select(i => new StaffRow(x, i)).OrderByDescending(r => r.Reputation).ToList(),
                    Enumerable.Range(0, s.Leagues.Count).Select(i => new LeagueRow(x, i)).ToList(),
                    deals,
                });
            });
            (_save, _lookup) = (save, lookup);
            rows.CopyTo(_rows, 0);
            _byIndex = [.. rows.Take(3).Select(l => l.Cast<Row>().ToDictionary(r => r.Index))];
            _stale.Clear();
            foreach (var (file, k) in new[] { (save.Players, 0), (save.Teams, 1), (save.Staff, 2) }) file.Changed += i => Touched(save, k, i);
            _busy = true;
            LeagueFilter.ItemsSource = new[] { AllLeagues, NoTeam, KeptHome }.Concat(((List<LeagueRow>)rows[3]).Where(l => l.Teams > 0 && l.Name != "").Select(l => l.Name).Distinct()).ToList();
            LeagueFilter.SelectedIndex = 0;
            SearchBox.Text = "";
            _busy = false;
            ListFolders(save.Folder);
            DateText.Text = $"Game date {save.Today:d MMMM yyyy}";
            Tabs.IsEnabled = Body.IsEnabled = ReloadButton.IsEnabled = true;
            ShowTab();
        }
        catch (Exception e) when (e is SaveFormatException or IOException or UnauthorizedAccessException)
        {
            ListFolders(_save?.Folder);
            StatusText.Text = "Could not open that league.";
            MessageBox.Show(this, e.Message, "Could not open the league", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { IsEnabled = true; Mouse.OverrideCursor = null; UpdateDirty(); }
    }

    /// <summary>One action can change several records, such as both teams' players in a trade; their rows are brought up to date when it's done.</summary>
    private void Touched(SaveGame save, int kind, int index)
    {
        if (!Dispatcher.CheckAccess() || save != _save || !_byIndex[kind].TryGetValue(index, out var row)) return;
        if (_stale.Count == 0) Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { foreach (var r in _stale) r.Refresh(); _stale.Clear(); });
        _stale.Add(row);
    }

    // ---- list ----

    private static DataGridColumn Col(string header, string path, double width, string? format = null, bool right = false)
    {
        var c = new DataGridTextColumn { Header = header, Binding = new Binding(path) { StringFormat = format }, Width = width < 0 ? new DataGridLength(-width, DataGridLengthUnitType.Star) : width };
        if (right) { c.ElementStyle = new Style(typeof(TextBlock)); c.ElementStyle.Setters.Add(new Setter(HorizontalAlignmentProperty, HorizontalAlignment.Right)); c.ElementStyle.Setters.Add(new Setter(MarginProperty, new Thickness(0, 0, 12, 0))); }
        else { c.ElementStyle = new Style(typeof(TextBlock)); c.ElementStyle.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis)); }
        c.ElementStyle.Setters.Add(new Setter(VerticalAlignmentProperty, VerticalAlignment.Center));
        return c;
    }

    private void ShowTab()
    {
        if (_save is null) return;
        int t = Tabs.SelectedIndex;
        CloseEditor();
        List.ItemsSource = null;
        List.Columns.Clear();
        DataGridColumn[] cols = t switch
        {
            0 => [Col("", "Mark", 24), Col("Name", "Name", -3), Col("Pos", "Position", 50), Col("Age", "Age", 54, right: true), Col("Team", "Team", -3), Col("Ability", "Ability", 72, "0.0", true), Col("Potential", "Potential", 84, "0.0", true)],
            1 => [Col("", "Mark", 24), Col("", "Whose", 28), Col("Team", "Name", -3), Col("Abbr.", "Abbreviation", 64), Col("League", "League", -3), Col("Budget", "Budget", 120, "N0", true)],
            2 => [Col("", "Mark", 24), Col("Name", "Name", -3), Col("Job", "Job", 130), Col("Age", "Age", 54, right: true), Col("Team", "Team", -3), Col("Rep.", "Reputation", 60, right: true)],
            4 => [Col("", "Mark", 24), Col("Kind", "Kind", 78), Col("Players", "Name", -4), Col("From", "From", -3), Col("To", "To", -3), Col("Money", "Money", 90, "N0", true), Col("Status", "Status", 84)],
            _ => [Col("", "Mark", 24), Col("League", "Name", -3), Col("Abbr.", "Abbreviation", 80), Col("Teams", "Teams", 68, right: true), Col("Salary cap", "Cap", 120, "N0", true)],
        };
        foreach (var c in cols) List.Columns.Add(c);
        PositionFilter.Visibility = t == 0 ? Visibility.Visible : Visibility.Collapsed;
        RetiredBox.Visibility = t is 0 or 2 ? Visibility.Visible : Visibility.Collapsed;
        LeagueFilter.Visibility = t >= 3 ? Visibility.Collapsed : Visibility.Visible;
        NewButton.Visibility = t is 0 or 2 ? Visibility.Visible : Visibility.Collapsed;
        NewButton.Content = t == 0 ? "New player…" : "New staff…";
        EmptyText.Text = t == 4 && _rows[4].Count == 0 ? "There are no open trades, transfers or contract offers in this league. They show up here when you or another team has made one in the game and it hasn't been answered yet." : "Pick a row on the left to edit it.";
        ApplyFilter();
        List.ItemsSource = CollectionViewSource.GetDefaultView(_rows[t]);
        UpdateStatus();
    }

    private void ApplyFilter()
    {
        if (_save is null) return;
        string[] words = SearchBox.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool keptHome = LeagueFilter.SelectedItem as string == KeptHome && Tabs.SelectedIndex == 0;
        string? league = LeagueFilter.SelectedIndex > 0 && LeagueFilter.SelectedItem as string != KeptHome ? (string)LeagueFilter.SelectedItem is var l && l == NoTeam ? "" : l : null, pos = PositionFilter.SelectedIndex > 0 ? (string)PositionFilter.SelectedItem : null;
        bool retired = RetiredBox.IsChecked == true;
        bool Match(string a, string b = "", string c = "") => words.All(w => a.Contains(w, StringComparison.CurrentCultureIgnoreCase) || b.Contains(w, StringComparison.CurrentCultureIgnoreCase) || c.Contains(w, StringComparison.CurrentCultureIgnoreCase));
        CollectionViewSource.GetDefaultView(_rows[Tabs.SelectedIndex]).Filter = o => o switch
        {
            PlayerRow p => (retired || !p.Retired) && (!keptHome || p.KeptHome) && (league is null || p.League == league) && Match(p.Name, p.Team) &&
                (pos is null || p.Position == pos || (pos == "Forwards" && p.Position is "LW" or "C" or "RW" && pos == "Forwards") || (pos == "Defence" && p.Position is "LD" or "RD" && pos == "Defence")),
            TeamRow t => t.Name != "" && (league is null || t.League == league) && Match(t.Name, t.Abbreviation, t.League),
            StaffRow s => (retired || !s.Retired) && (league is null || s.League == league) && Match(s.Name, s.Team, s.Job),
            LeagueRow l => l.Name != "" && Match(l.Name, l.Abbreviation),
            DealRow d => Match(d.Name, d.From, d.To),
            _ => false,
        };
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        if (_save is null) return;
        int n = CollectionViewSource.GetDefaultView(_rows[Tabs.SelectedIndex]).Cast<object>().Count();
        StatusText.Text = $"{n:N0} {(Tabs.SelectedIndex switch { 0 => n == 1 ? "player" : "players", 1 => n == 1 ? "team" : "teams", 2 => "staff", 4 => n == 1 ? "offer" : "offers", _ => n == 1 ? "league" : "leagues" })} shown   ·   {_save.Folder}";
    }

    private void UpdateDirty()
    {
        bool dirty = _save?.IsDirty == true;
        SaveButton.IsEnabled = SaveAsButton.IsEnabled = dirty;
        int n = _save?.EditedRecords ?? 0;
        DirtyText.Text = dirty ? $"{n:N0} edited {(n == 1 ? "record" : "records")}, not saved" : "";
    }

    // ---- editor ----

    private void CloseEditor() { EditorPane.Visibility = Visibility.Hidden; EmptyText.Visibility = Visibility.Visible; PageTabs.ItemsSource = null; _player = null; }

    private void OnRowChosen(object sender, SelectionChangedEventArgs e)
    {
        if (e.OriginalSource == List && List.SelectedItem is Row row) ShowEditor(row); else if (List.SelectedItem is null) CloseEditor();
    }

    private void ShowEditor(Row row, int page = 0)
    {
        _player = row is PlayerRow ? new PlayerEdit(_save!, row.Index) : null;
        var pages = row switch
        {
            PlayerRow => Pages.Player(_lookup!, _player!),
            TeamRow => Pages.Team(_lookup!, row.Index),
            StaffRow => Pages.Staff(_lookup!, row.Index),
            OfferRow o => Pages.Offer(_lookup!, o),
            TalkRow t => Pages.Talk(_lookup!, t),
            LeagueRow l => Pages.League(_lookup!, l, _options.Experimental),
            _ => throw new InvalidOperationException(),
        };
        bool goalieForm = _player?.Rec.Int("38") == 0;
        foreach (var p in pages) p.Shown = shown => { foreach (var f in shown.Fields) f.Changed = () => FieldChanged(row, shown, f, goalieForm); };
        double scroll = page >= 0 && EditorPane.Visibility == Visibility.Visible && row == _shown ? PageScroll()?.VerticalOffset ?? 0 : 0;
        _shown = row;
        PageTabs.ItemsSource = pages;
        PageTabs.SelectedIndex = Math.Clamp(page, 0, pages.Count - 1);
        // Stay where the user was when the same page is only built again.
        if (scroll > 0) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => PageScroll()?.ScrollToVerticalOffset(scroll));
        MaxButton.Visibility = row is PlayerRow ? Visibility.Visible : Visibility.Collapsed;
        UpdateTitle(row);
        EditorPane.Visibility = Visibility.Visible;
        EmptyText.Visibility = Visibility.Collapsed;
    }

    private Row? _shown;
    private ScrollViewer? PageScroll()
    {
        static ScrollViewer? Find(DependencyObject o)
        {
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(o); i++)
            {
                var c = System.Windows.Media.VisualTreeHelper.GetChild(o, i);
                if (c is ScrollViewer s && System.Windows.Automation.AutomationProperties.GetAutomationId(s) == "PageScroll") return s;
                if (Find(c) is { } found) return found;
            }
            return null;
        }
        return Find(PageTabs);
    }

    private void FieldChanged(Row row, FieldPage page, Field f, bool goalieForm)
    {
        row.Refresh();
        UpdateTitle(row);
        UpdateDirty();
        // A change of position, team or contract length changes which fields are shown.
        bool rebuild = f.Hint == "rebuild" || (_player is not null && f is NumberField && goalieForm != (_player.Rec.Int("38") == 0));
        if (rebuild) Dispatcher.BeginInvoke(() => { if (List.SelectedItem == row) ShowEditor(row, PageTabs.SelectedIndex); });
        else
        {
            foreach (var other in page.Fields) other.Refresh();
            // The control that was just used ignores changes to its own value until it's done.
            Dispatcher.BeginInvoke(() => { if (f is ChoiceField c) c.ShowStored(); else f.Refresh(); CommandManager.InvalidateRequerySuggested(); });
        }
    }

    private void UpdateTitle(Row row)
    {
        TitleText.Text = row.Name;
        SubtitleText.Text = row switch
        {
            PlayerRow p => string.Join("   ·   ", new[] { $"Ability {p.Ability:0.00}", $"Potential {p.Potential:0.00}", p.Position, $"{p.Age} years", p.Team, p.Nation }.Where(s => s != "")),
            TeamRow t => t.League,
            StaffRow s => string.Join("   ·   ", new[] { s.Job, $"{s.Age} years", s.Team }.Where(x => x != "")),
            OfferRow o => $"{o.Kind} offer from {o.From} to {o.To}   ·   {o.Status}",
            TalkRow t => $"Contract offer from {t.From}   ·   {t.Status}",
            LeagueRow l => $"{l.Teams} {(l.Teams == 1 ? "team" : "teams")}",
            _ => "",
        };
        RevertButton.IsEnabled = row.Edited;
        RevertButton.Content = Removable(row) ? "Remove" : "Undo changes";
    }

    private void OnMaxSkills(object sender, RoutedEventArgs e)
    {
        if (_player is null || List.SelectedItem is not PlayerRow row) return;
        foreach (var f in Pages.SkillFields(_player.Rec.Int("38") == 0)) if (_player.Rec.Int(f) < PlayerEdit.MaxAttribute) _player.Set(f, PlayerEdit.MaxAttribute);
        AfterBulkChange(row);
    }

    private bool Removable(Row row) => row switch { PlayerRow => NewPeople.CanRemove(_save!.Players, row.Index), StaffRow => NewPeople.CanRemove(_save!.Staff, row.Index), _ => false };

    private void OnNewPerson(object sender, RoutedEventArgs e)
    {
        if (_save is null || _lookup is null) return;
        CommitFocusedBox();
        bool player = Tabs.SelectedIndex == 0;
        var d = new PersonDialog(_lookup, player, List.SelectedItem as Row) { Owner = this };
        if (d.ShowDialog() != true) return;
        Row row;
        try { row = player ? new PlayerRow(_lookup, d.Create()) : new StaffRow(_lookup, d.Create()); }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            MessageBox.Show(this, ex.Message, player ? "New player" : "New staff member", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        int t = Tabs.SelectedIndex;
        _rows[t].Insert(0, row);
        _byIndex[t][row.Index] = row;
        // Drop filters that would hide the new person.
        _busy = true; SearchBox.Text = ""; LeagueFilter.SelectedIndex = 0; PositionFilter.SelectedIndex = 0; _busy = false;
        ApplyFilter();
        CollectionViewSource.GetDefaultView(_rows[t]).Refresh();
        List.SelectedItem = row;
        List.ScrollIntoView(row);
        UpdateStatus();
        UpdateDirty();
    }

    private void Remove(Row row)
    {
        if (row is PlayerRow) NewPeople.RemovePlayer(_save!); else NewPeople.RemoveStaff(_save!);
        int t = Tabs.SelectedIndex;
        List.SelectedItem = null;
        _byIndex[t].Remove(row.Index);
        _stale.Remove(row);
        _rows[t].Remove(row);
        CollectionViewSource.GetDefaultView(_rows[t]).Refresh();
        CloseEditor();
        UpdateStatus();
        UpdateDirty();
    }

    private void OnRevert(object sender, RoutedEventArgs e)
    {
        if (List.SelectedItem is not Row row) return;
        if (Removable(row)) { Remove(row); return; }
        switch (row)
        {
            case PlayerRow: _save!.Players.Revert(row.Index); break;
            case TeamRow: NewPeople.RevertTeam(_save!, row.Index); break;
            case StaffRow: NewPeople.RevertStaff(_save!, row.Index); break;
            case OfferRow o: o.Offer.Undo(); break;
            case TalkRow: _save!.Players.Revert(row.Index); break;
            case LeagueRow l:
                _save!.Leagues.Revert(row.Index);
                if (l.RulesIndex >= 0 && _save.Rules.IsEdited(l.RulesIndex)) { _save.Rules.Revert(l.RulesIndex); LeagueRules.ShareCap(_save, row.Index); }
                LeagueStructure.UndoAll(_save, row.Index);
                break;
        }
        AfterBulkChange(row);
    }

    private void AfterBulkChange(Row row) { row.Refresh(); ShowEditor(row, PageTabs.SelectedIndex); UpdateDirty(); }

    /// <summary>Makes a text box that still has the focus hand over its value.</summary>
    private static void CommitFocusedBox() => (Keyboard.FocusedElement as TextBox)?.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
    private void OnBoxKeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) ((TextBox)sender).GetBindingExpression(TextBox.TextProperty)?.UpdateSource(); }

    // ---- commands ----

    private bool ConfirmDiscard() => _save?.IsDirty != true ||
        MessageBox.Show(this, "You have changes that aren't saved. Discard them?", "Unsaved changes", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    private async void OnLeagueChosen(object sender, SelectionChangedEventArgs e)
    {
        if (_busy || LeagueFolders.SelectedItem is not FolderItem f) return;
        if (ConfirmDiscard()) await Open(f.Path); else ListFolders(_save!.Folder);
    }

    private async void OnBrowse(object sender, RoutedEventArgs e)
    {
        var d = new OpenFolderDialog { Title = "Choose a league folder (NAME.lg)", InitialDirectory = Directory.Exists(_root) ? _root : "" };
        if (d.ShowDialog(this) == true && ConfirmDiscard()) await Open(d.FolderName);
    }

    private async void OnReload(object sender, RoutedEventArgs e) { if (_save is not null && ConfirmDiscard()) await Open(_save.Folder); }

    /// <summary>Tells about league limits that the edits break. The game doesn't refuse such a save, but it will make the user fix it.</summary>
    private bool ConfirmRules()
    {
        var problems = TeamStatus.NewProblems(_save!);
        if (problems.Count == 0) return true;
        const int most = 12;
        string list = string.Join("\n", problems.Take(most).Select(p => $"•  {_lookup!.Team(p.Team)}: {p.Check.Text}")) + (problems.Count > most ? $"\n…and {problems.Count - most} more" : "");
        return MessageBox.Show(this, $"Your changes break these league rules:\n\n{list}\n\nSave anyway?", "League rules", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
    }

    private bool ConfirmExperimental()
    {
        if (Experimental.IsSafeDay(_save!.Today)) return true;
        var leagues = Enumerable.Range(0, _save.Leagues.Count).Where(i => LeagueStructure.IsEdited(_save, i)).Select(i => _save.Leagues.Get(i).Text("str1")).ToList();
        return leagues.Count == 0 || MessageBox.Show(this, $"You used experimental features in {string.Join(", ", leagues)}, and this save is on {_save.Today:d MMMM yyyy}.\n\nOn any other day than 1 July they can break the save. “Save as new league” keeps the one you have as it is.\n\nSave anyway?",
            "Experimental features", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
    }

    private void OnOptions(object sender, RoutedEventArgs e)
    {
        CommitFocusedBox();
        var d = new OptionsDialog(_options) { Owner = this };
        if (d.ShowDialog() != true || d.Experimental == _options.Experimental) return;
        _options.Experimental = d.Experimental;
        if (!_options.Store()) MessageBox.Show(this, "The choice is used now, but it couldn't be saved for the next time.", "Options", MessageBoxButton.OK, MessageBoxImage.Warning);
        if (List.SelectedItem is LeagueRow row) ShowEditor(row, PageTabs.SelectedIndex);
    }

    private async void OnSave(object sender, RoutedEventArgs e)
    {
        CommitFocusedBox();
        if (_save?.IsDirty != true || !ConfirmRules() || !ConfirmExperimental()) return;
        if (SaveGame.IsGameRunning() && MessageBox.Show(this, $"FHM 13 is running. If “{_save.Name}” is open in the game, saving there later will overwrite your edits.\n\nSave to “{_save.Name}” anyway?",
            "The game is running", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        var save = _save;
        string? backup = await Run("Saving…", () => save.Save(_backups));
        if (backup is null) return;
        await Open(save.Folder);
        StatusText.Text = $"Saved. The original files are in {backup}";
    }

    private async void OnSaveAs(object sender, RoutedEventArgs e)
    {
        CommitFocusedBox();
        if (_save?.IsDirty != true || !ConfirmRules()) return;
        var d = new NameDialog(_save.Name + " edited") { Owner = this };
        if (d.ShowDialog() != true) return;
        var save = _save;
        string name = d.Value;   // read here: the work below runs on another thread
        string? made = await Run("Saving a copy…", () => save.SaveAsNewLeague(name));
        if (made is null) return;
        await Open(made);
        StatusText.Text = $"Saved as a new league in {made}. The original league was not changed.";
    }

    private async Task<string?> Run(string status, Func<string> work)
    {
        IsEnabled = false; StatusText.Text = status; Mouse.OverrideCursor = Cursors.Wait;
        try { return await Task.Run(work); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SaveFormatException or ArgumentException)
        {
            Mouse.OverrideCursor = null;
            StatusText.Text = "Not saved.";
            MessageBox.Show(this, e.Message, "Not saved", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
        finally { IsEnabled = true; Mouse.OverrideCursor = null; }
    }

    private void OnTabChanged(object sender, SelectionChangedEventArgs e) { if (e.OriginalSource == Tabs) ShowTab(); }
    private void OnFilterChanged(object sender, RoutedEventArgs e) { if (!_busy) ApplyFilter(); }
    private void OnSearchTyped(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = SearchBox.Text == "" ? Visibility.Visible : Visibility.Collapsed;
        if (_busy) return;
        _search.Stop(); _search.Start();
    }
    private void OnClosing(object? sender, CancelEventArgs e) { CommitFocusedBox(); if (!ConfirmDiscard()) e.Cancel = true; }
}
