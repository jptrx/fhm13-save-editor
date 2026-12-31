using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Fhm.Editor;

/// <summary>One line in a <see cref="PickDialog"/>. The higher the weight, the earlier it's listed among equally good matches.</summary>
public sealed class PickItem(int id, string name, string detail, double weight)
{
    public int Id => id;
    public string Name => name;
    public string Detail => detail;
    public double Weight => weight;
    /// <summary>What the search looks at: no capitals and no accents, so "raty" finds Räty.</summary>
    public string Key { get; } = Plain(name + " " + detail);
    public override string ToString() => $"{name}, {detail}";

    public static string Plain(string s)
    {
        s = s.ToLowerInvariant();
        if (s.All(char.IsAscii)) return s;
        var b = new StringBuilder(s.Length);
        foreach (char c in s.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(c switch { 'ø' => 'o', 'ł' => 'l', 'đ' => 'd', 'ı' => 'i', _ => c });
        return b.Replace("æ", "ae").Replace("ß", "ss").ToString();
    }
}

/// <summary>Searches a list that is too long for a drop-down, such as cities or retired players.</summary>
public sealed class PickDialog : Window
{
    private const int Most = 200;
    private readonly IReadOnlyList<PickItem> _items;
    private readonly TextBox _search = new() { MaxLength = 60 };
    private readonly ListBox _list = new() { Height = 340, Margin = new Thickness(0, 10, 0, 6) };
    private readonly TextBlock _count = new() { Opacity = 0.75 };
    private readonly Button _ok = new() { Content = "Choose", IsDefault = true, MinWidth = 90, IsEnabled = false };
    private readonly DispatcherTimer _wait = new() { Interval = TimeSpan.FromMilliseconds(200) };

    private bool _typed;   // nothing is selected until the user has searched, so Enter can't pick someone by accident

    public PickItem? Picked { get; private set; }
    /// <summary>The number of the extra button that closed the dialog, or -1.</summary>
    public int Extra { get; private set; } = -1;

    public PickDialog(string title, string hint, IReadOnlyList<PickItem> items, string search = "", params string[] extras)
    {
        _items = items;
        (Title, Width, SizeToContent, ResizeMode, WindowStartupLocation, ShowInTaskbar) = (title, 520, SizeToContent.Height, ResizeMode.NoResize, WindowStartupLocation.CenterOwner, false);
        AutomationProperties.SetName(_search, "Search");
        AutomationProperties.SetName(_list, "Matches");
        var line = new FrameworkElementFactory(typeof(TextBlock));
        line.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        foreach (var (path, faint) in new[] { ("Name", false), ("Detail", true) })
        {
            var run = new FrameworkElementFactory(typeof(TextBlock));
            run.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(path));
            if (faint) { run.SetValue(OpacityProperty, 0.7); run.SetValue(MarginProperty, new Thickness(10, 0, 0, 0)); }
            var holder = new FrameworkElementFactory(typeof(System.Windows.Documents.InlineUIContainer));
            holder.AppendChild(run);
            line.AppendChild(holder);
        }
        _list.ItemTemplate = new DataTemplate { VisualTree = line };
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);

        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 90, Margin = new Thickness(8, 0, 0, 0) };
        var left = new StackPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < extras.Length; i++)
        {
            int n = i;
            var b = new Button { Content = extras[i], Margin = new Thickness(0, 0, 8, 0) };
            b.Click += (_, _) => { Extra = n; DialogResult = true; };
            left.Children.Add(b);
        }
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { _ok, cancel } };
        DockPanel.SetDock(left, Dock.Left);
        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Children =
            {
                new TextBlock { Text = hint, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) }, _search, _list, _count,
                new DockPanel { Margin = new Thickness(0, 14, 0, 0), Children = { left, right } },
            },
        };
        _ok.Click += (_, _) => Choose();
        _list.SelectionChanged += (_, _) => _ok.IsEnabled = _list.SelectedItem is not null;
        _list.MouseDoubleClick += (_, e) => { if (ItemsControl.ContainerFromElement(_list, (DependencyObject)e.OriginalSource) is ListBoxItem) Choose(); };
        _wait.Tick += (_, _) => Search();
                _search.PreviewKeyDown += (_, e) =>
        {
            if (_wait.IsEnabled && e.Key is Key.Enter or Key.Down) Search();
            if (e.Key == Key.Down && _list.Items.Count > 0)
            {
                _list.SelectedIndex = Math.Max(0, _list.SelectedIndex);
                (_list.ItemContainerGenerator.ContainerFromIndex(_list.SelectedIndex) as ListBoxItem)?.Focus();
                e.Handled = true;
            }
        };
        Closed += (_, _) => _wait.Stop();
        _search.Text = search;
        Search();
        _search.TextChanged += (_, _) => { _typed = true; _wait.Stop(); _wait.Start(); };
        Loaded += (_, _) => { _search.Focus(); _search.SelectAll(); };
    }

    private void Choose()
    {
        if (_list.SelectedItem is not PickItem p) return;
        Picked = p;
        DialogResult = true;
    }

    private void Search()
    {
        _wait.Stop();
        string text = PickItem.Plain(_search.Text.Trim());
        string[] words = text.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);
        var found = _items.AsParallel().Where(i => words.All(w => i.Key.Contains(w, StringComparison.Ordinal))).ToList();
        // First those whose name starts with what was typed, then those with a word in the name that does.
        int Rank(PickItem i) => words.Length == 0 || i.Key.StartsWith(text, StringComparison.Ordinal) ? 0 : i.Key.StartsWith(words[0], StringComparison.Ordinal) ? 1 : i.Key.Contains(" " + words[0], StringComparison.Ordinal) ? 2 : 3;
        _list.ItemsSource = found.OrderBy(Rank).ThenByDescending(i => i.Weight).ThenBy(i => i.Name, StringComparer.CurrentCulture).Take(Most).ToList();
        _list.SelectedIndex = _typed && words.Length > 0 && found.Count > 0 ? 0 : -1;
        _count.Text = found.Count == 0 ? "Nothing found." : found.Count > Most ? $"{found.Count:N0} found, showing the first {Most}. Type more to narrow it down." : $"{found.Count:N0} found.";
    }
}
