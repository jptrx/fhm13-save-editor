using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Fhm.Core;

namespace Fhm.Editor;

/// <summary>Asks for the basics of a new player or staff member. Everything else is edited afterwards like for anyone else.</summary>
public sealed class PersonDialog : Window
{
    private readonly Lookup _x;
    private readonly bool _player;
    private readonly int _like = -1;
    private readonly TextBox _first = new() { MaxLength = 30 }, _last = new() { MaxLength = 30 };
    private readonly ComboBox _nation = new(), _role = new();
    private readonly DatePicker _born = new();
    private readonly Button _home = new() { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left };
    private int _city = -1;
    private readonly CheckBox? _copy, _join;
    private bool _picked;
    private readonly TextBlock _note = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), Opacity = 0.75 };

    public PersonDialog(Lookup x, bool player, Row? selected)
    {
        (_x, _player) = (x, player);
        (Title, Width, SizeToContent, ResizeMode, WindowStartupLocation, ShowInTaskbar) = (player ? "New player" : "New staff member", 460, SizeToContent.Height, ResizeMode.NoResize, WindowStartupLocation.CenterOwner, false);
        var today = x.Save.Today;
        int home = x.MyTeam >= 0 && x.TeamLeague[x.MyTeam] is >= 0 and var l ? x.Save.Leagues.Get(l).Int("662") : 0;
        var nations = Enumerable.Range(0, x.Save.Nations.Length).Where(i => x.Nation(i) != "").OrderBy(i => x.Nation(i), StringComparer.CurrentCulture).Select(i => new Choice(i, x.Nation(i))).ToList();
        _nation.ItemsSource = nations;
        _nation.SelectedItem = nations.FirstOrDefault(n => n.Id == home) ?? nations[0];
        _role.ItemsSource = player ? PlayerEdit.Positions.Select((n, i) => new Choice(i, PositionNames[i])).ToList() : NewPeople.StaffRoles.Select(r => new Choice(r.Role, StaffRow.Jobs[r.Role])).ToList();
        _role.SelectedIndex = player ? 4 : 0;
        (int youngest, int oldest) = player ? (15, 50) : (18, 80);
        _born.DisplayDateStart = today.AddYears(-oldest).ToDateTime(default);
        _born.DisplayDateEnd = today.AddYears(-youngest).ToDateTime(default);
        _born.SelectedDate = today.AddYears(player ? -18 : -45).ToDateTime(default);

        var form = new StackPanel { Margin = new Thickness(20) };
        void Add(string label, Control c)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 8), ColumnDefinitions = { new() { Width = new(120) }, new() } };
            g.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(c, 1);
            AutomationProperties.SetName(c, label);
            g.Children.Add(c);
            form.Children.Add(g);
        }
        Add("First name", _first); Add("Last name", _last); Add("Nation", _nation); Add("Hometown", _home); Add(player ? "Position" : "Job", _role); Add("Born", _born);
        if (selected is not null && (selected as StaffRow)?.Job is not ("Owner" or "Other" or ""))
        {
            _like = selected.Index;
            form.Children.Add(_copy = new CheckBox { Content = new TextBlock { Text = $"Same ratings as {selected.Name}", TextTrimming = TextTrimming.CharacterEllipsis } });
            // The copy plays the same position, unless another one has been picked.
            if (player) _copy.Click += (_, _) =>
            {
                if (_copy.IsChecked != true || _picked || x.Save.Players.Get(_like).Int("38") is not (>= 0 and var position)) return;
                _role.SelectedIndex = position;
                _picked = false;
            };
        }
        if (x.MyTeam >= 0) form.Children.Add(_join = new CheckBox { Content = new TextBlock { Text = $"{(player ? "Sign with" : "Hire for")} {x.Team(x.MyTeam)}", TextTrimming = TextTrimming.CharacterEllipsis }, IsChecked = true });
        form.Children.Add(_note);
        void ShowHome() => _home.Content = new TextBlock { Text = _city < 0 ? "Any in the country" : x.Save.Places.Name(_city), TextTrimming = TextTrimming.CharacterEllipsis };
        ShowHome();
        _home.Click += (_, _) => { if (Relations.PickCity(x, ((Choice)_nation.SelectedItem).Id, this) is >= 0 and var c) { _city = c; ShowHome(); } };
        _role.SelectionChanged += (_, _) => { _picked = true; Update(); };
        if (_join is not null) _join.Click += (_, _) => Update();
        var ok = new Button { Content = "Create", IsDefault = true, MinWidth = 90 };
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 90, Margin = new Thickness(8, 0, 0, 0) };
        ok.Click += (_, _) =>
        {
            if (_first.Text.Trim() == "") _first.Focus(); else if (_last.Text.Trim() == "") _last.Focus(); else if (_born.SelectedDate is null) _born.Focus(); else DialogResult = true;
        };
        form.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0), Children = { ok, cancel } });
        Content = form;
        Update();
        Loaded += (_, _) => _first.Focus();
    }

    private static readonly string[] PositionNames = ["Goalie", "Left defence", "Right defence", "Left wing", "Centre", "Right wing"];
    private sealed record Choice(int Id, string Name) { public override string ToString() => Name; }
    private int Role => ((Choice)_role.SelectedItem).Id;
    private bool DeskTaken => !_player && _x.MyTeam >= 0 && Role is 1 or 2 && _x.Save.Teams.Get(_x.MyTeam).Int(Role == 2 ? "68" : "6c") >= 0;

    private void Update()
    {
        if (_join is not null) _join.IsEnabled = !DeskTaken;
        if (_player && _copy is not null)
        {
            _copy.IsEnabled = !_picked || NewPeople.CanCopy(_x.Save.Players.Get(_like), Role);
            if (!_copy.IsEnabled) _copy.IsChecked = false;
        }
        _note.Text = (_copy is { IsEnabled: false } ? "Goalies and skaters can't have each other's ratings. " : "") + (DeskTaken ? $"{_x.Team(_x.MyTeam)} already has someone in this job, so the new one will be unemployed."
            : _join?.IsChecked == true ? "You can change the ratings, contract and everything else afterwards."
            : _player ? "The new player will be a free agent. You can change everything else afterwards." : "The new staff member will be unemployed. You can change everything else afterwards.");
    }

    private void SetHome(DatFile file, int index)
    {
        if (_city < 0) return;
        var r = file.Get(index);
        r.Set("70", _city);
        file.Put(index, r);
    }

    /// <summary>Creates the person and returns their index.</summary>
    public int Create()
    {
        var born = DateOnly.FromDateTime(_born.SelectedDate!.Value);
        int nation = ((Choice)_nation.SelectedItem).Id, like = _copy?.IsChecked == true ? _like : -1;
        bool join = _join is { IsChecked: true, IsEnabled: true };
        if (_player)
        {
            int p = NewPeople.Player(_x.Save, _first.Text, _last.Text, nation, Role, born, like);
            SetHome(_x.Save.Players, p);
            if (join) _x.Save.Roster.Sign(new PlayerEdit(_x.Save, p), _x.MyTeam, 2);
            return p;
        }
        int s = NewPeople.StaffMember(_x.Save, _first.Text, _last.Text, nation, Role, born, like);
        SetHome(_x.Save.Staff, s);
        if (join) NewPeople.Hire(_x.Save, s, _x.MyTeam, NewPeople.UsualSalary(_x.Save, Role, _x.MyTeam));
        return s;
    }
}
