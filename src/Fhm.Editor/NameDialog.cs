using System.Windows;
using System.Windows.Controls;

namespace Fhm.Editor;

/// <summary>Asks for the name of a new league.</summary>
public sealed class NameDialog : Window
{
    private readonly TextBox _box;
    public string Value => _box.Text.Trim();

    public NameDialog(string suggestion)
    {
        (Title, Width, SizeToContent, ResizeMode, WindowStartupLocation, ShowInTaskbar) = ("Save as new league", 420, SizeToContent.Height, ResizeMode.NoResize, WindowStartupLocation.CenterOwner, false);
        _box = new TextBox { Text = suggestion, MaxLength = 60, Margin = new Thickness(0, 6, 0, 16) };
        var ok = new Button { Content = "Save", IsDefault = true, MinWidth = 90 };
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 90, Margin = new Thickness(8, 0, 0, 0) };
        ok.Click += (_, _) => { if (Value != "") DialogResult = true; };
        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Children = { new TextBlock { Text = "League name" }, _box, new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, cancel } } },
        };
        Loaded += (_, _) => { _box.Focus(); _box.SelectAll(); };
    }
}
