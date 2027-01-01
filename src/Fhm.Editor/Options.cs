using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace Fhm.Editor;

/// <summary>What the user chose in the options window; kept for the next time the editor is started.</summary>
public sealed class Options
{
    public bool Experimental { get; set; }

    private string _path = "";
    public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FHM 13 Save Editor", "options.json");

    public static Options Load(string path)
    {
        Options? o = null;
        try { o = JsonSerializer.Deserialize<Options>(File.ReadAllText(path)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }   // none yet, or damaged: everything is off
        o ??= new();
        o._path = path;
        return o;
    }

    /// <returns>False if the choice can't be remembered. It still counts until the editor is closed.</returns>
    public bool Store()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(this));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}

public sealed class OptionsDialog : Window
{
    private readonly CheckBox _experimental;
    public bool Experimental => _experimental.IsChecked == true;

    public OptionsDialog(Options now)
    {
        (Title, Width, SizeToContent, ResizeMode, WindowStartupLocation, ShowInTaskbar) = ("Options", 520, SizeToContent.Height, ResizeMode.NoResize, WindowStartupLocation.CenterOwner, false);
        _experimental = new CheckBox { Content = "Enable experimental features", IsChecked = now.Experimental };
        static TextBlock Text(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(28, 6, 0, 0), Opacity = 0.85 };
        var caution = new Border
        {
            CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(28, 12, 0, 20),
            Child = new TextBlock { TextWrapping = TextWrapping.Wrap, Text = "Caution: these can break your save if they're used on any other day than 1 July, when the game changes seasons. Use “Save as new league” and try the copy in the game first." },
        };
        caution.SetResourceReference(Border.BackgroundProperty, "SystemFillColorCautionBackgroundBrush");
        var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 90 };
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 90, Margin = new Thickness(8, 0, 0, 0) };
        ok.Click += (_, _) => DialogResult = true;
        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Children =
            {
                _experimental,
                Text("Adds these to the leagues that are played: drafts, playoffs, schedule settings, conferences and divisions, promotion and relegation, and turning a salary cap on or off."),
                caution,
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, cancel } },
            },
        };
    }
}
