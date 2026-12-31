using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Fhm.Core;

namespace Fhm.Editor;

/// <summary>Asks for a retired number and its year, or changes one.</summary>
public sealed class NumberDialog : Window
{
    private readonly TextBox _number = new() { MaxLength = 2 }, _year = new() { MaxLength = 4 };
    private readonly CheckBox _honoured = new() { Content = "Only honoured: players can still wear it", Margin = new Thickness(0, 4, 0, 0) };
    private readonly TextBlock _wrong = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    public RetiredNumber Result { get; private set; }
    public bool Remove { get; private set; }

    public NumberDialog(string who, RetiredNumber now, bool isNew, int thisYear)
    {
        (Title, Width, SizeToContent, ResizeMode, WindowStartupLocation, ShowInTaskbar) = ("Retired number", 420, SizeToContent.Height, ResizeMode.NoResize, WindowStartupLocation.CenterOwner, false);
        (_number.Text, _year.Text, _honoured.IsChecked) = (isNew && now.Number == 0 ? "" : now.Number.ToString(), now.Year.ToString(), now.Honoured);
        var form = new StackPanel { Margin = new Thickness(20), Children = { new TextBlock { Text = who, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12) } } };
        foreach (var (label, c) in new[] { ("Number", _number), ("Year", _year) })
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 8), ColumnDefinitions = { new() { Width = new(120) }, new() } };
            g.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(c, 1);
            AutomationProperties.SetName(c, label);
            g.Children.Add(c);
            form.Children.Add(g);
        }
        form.Children.Add(_honoured);
        form.Children.Add(_wrong);
        var ok = new Button { Content = isNew ? "Add" : "Change", IsDefault = true, MinWidth = 90 };
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 90, Margin = new Thickness(8, 0, 0, 0) };
        ok.Click += (_, _) =>
        {
            if (!int.TryParse(_number.Text, out int n) || n is < 1 or > 99) { _wrong.Text = "Enter a number from 1 to 99."; _number.Focus(); return; }
            if (!int.TryParse(_year.Text, out int y) || y < 1880 || y > thisYear) { _wrong.Text = $"Enter a year from 1880 to {thisYear}."; _year.Focus(); return; }
            Result = now with { Number = n, Year = y, Honoured = _honoured.IsChecked == true };
            DialogResult = true;
        };
        var buttons = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
        if (!isNew)
        {
            var remove = new Button { Content = "Remove", MinWidth = 90 };
            remove.Click += (_, _) => { Remove = true; DialogResult = true; };
            DockPanel.SetDock(remove, Dock.Left);
            buttons.Children.Add(remove);
        }
        buttons.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, cancel } });
        form.Children.Add(buttons);
        Content = form;
        Loaded += (_, _) => { _number.Focus(); _number.SelectAll(); };
    }
}
