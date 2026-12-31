using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Fhm.Editor;

/// <summary>Asks for the name and birth date of a father who isn't in the game yet.</summary>
public sealed class FatherDialog : Window
{
    private readonly TextBox _first = new() { MaxLength = 30 }, _last = new() { MaxLength = 30 };
    private readonly DatePicker _born = new();
    public string First => _first.Text.Trim();
    public string Last => _last.Text.Trim();
    public DateOnly Born => DateOnly.FromDateTime(_born.SelectedDate!.Value);

    public FatherDialog(string why, string last, DateOnly son)
    {
        (Title, Width, SizeToContent, ResizeMode, WindowStartupLocation, ShowInTaskbar) = ("New father", 440, SizeToContent.Height, ResizeMode.NoResize, WindowStartupLocation.CenterOwner, false);
        _last.Text = last;
        _born.DisplayDateStart = son.AddYears(-80).ToDateTime(default);
        _born.DisplayDateEnd = son.AddYears(-Core.Family.MinGap).ToDateTime(default);
        _born.SelectedDate = son.AddYears(-30).ToDateTime(default);
        var form = new StackPanel { Margin = new Thickness(20), Children = { new TextBlock { Text = why, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) } } };
        foreach (var (label, c) in new (string, Control)[] { ("First name", _first), ("Last name", _last), ("Born", _born) })
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 8), ColumnDefinitions = { new() { Width = new(120) }, new() } };
            g.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(c, 1);
            AutomationProperties.SetName(c, label);
            g.Children.Add(c);
            form.Children.Add(g);
        }
        var ok = new Button { Content = "Create", IsDefault = true, MinWidth = 90 };
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 90, Margin = new Thickness(8, 0, 0, 0) };
        ok.Click += (_, _) => { if (First == "") _first.Focus(); else if (Last == "") _last.Focus(); else if (_born.SelectedDate is null) _born.Focus(); else DialogResult = true; };
        form.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0), Children = { ok, cancel } });
        Content = form;
        Loaded += (_, _) => _first.Focus();
    }
}
