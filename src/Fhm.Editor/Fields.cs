using System.ComponentModel;
using System.Globalization;

namespace Fhm.Editor;

public abstract class Field(string label) : INotifyPropertyChanged
{
    public string Label { get; } = label;
    public string? Hint { get; init; }
    public Action? Changed { get; set; }
    public event PropertyChangedEventHandler? PropertyChanged;
    public void Refresh() => PropertyChanged?.Invoke(this, new(null));
}

public sealed class NumberField(string label, Func<double> get, Action<double> set, double min, double max) : Field(label), IDataErrorInfo
{
    private string? _bad;
    public bool Money { get; init; }
    public int Decimals { get; init; }
    public bool Slider { get; init; }
    public double Min => min;
    private double _max = max;
    /// <summary>Some values can already be over the limit, or grow over it with another field. Those are kept, and the slider follows.</summary>
    public double Max => _max = Math.Max(_max, get());
    public double Number { get => get(); set => Apply(Math.Round(value)); }

    public string Text
    {
        get => _bad ?? get().ToString((Money ? "N" : "F") + Decimals, CultureInfo.CurrentCulture);
        set
        {
            if (double.TryParse(value, NumberStyles.Number, CultureInfo.CurrentCulture, out double v) && v >= min && v <= Max && (Decimals > 0 || v == Math.Floor(v))) Apply(v);
            else { _bad = value; Refresh(); }
        }
    }

    private void Apply(double v)
    {
        _bad = null;
        if (v != get()) { set(v); Changed?.Invoke(); }
        Refresh();
    }

    public string Error => "";
    public string this[string column] => column == nameof(Text) && _bad is not null ? $"Enter a number from {min:N0} to {Max:N0}. The old value is kept until then." : "";
}

public sealed class ChoiceField(string label, IReadOnlyList<string> options, Func<int> get, Action<int> set) : Field(label)
{
    public IReadOnlyList<string> Options => options;
    private bool _blank;
    /// <summary>Smaller where the choices are long, such as names.</summary>
    public System.Windows.GridLength LabelWidth { get; private set; } = new(140);
    public ChoiceField Wide() { LabelWidth = new(98); return this; }
    /// <summary>The choices take the whole width; the group's title says what they are.</summary>
    public ChoiceField Full() { LabelWidth = new(0); return this; }
    public int Index
    {
        get => !_blank && get() is var i && i >= 0 && i < options.Count ? i : -1;
        set { if (value >= 0 && value != get()) { set(value); Changed?.Invoke(); } }
    }

    /// <summary>Shows the stored value again when it isn't the one just picked. The box ignores a value it thinks it already has, so it's cleared first.</summary>
    public void ShowStored() { _blank = true; Refresh(); _blank = false; Refresh(); }
}

public sealed class CheckField(string label, Func<bool> get, Action<bool> set) : Field(label)
{
    public bool Value { get => get(); set { if (value != get()) { set(value); Changed?.Invoke(); } } }
}

public sealed class TextField(string label, Func<string> get, Action<string> set, int maxLength = 40) : Field(label)
{
    public int MaxLength => maxLength;
    /// <summary>May be left empty.</summary>
    public bool Optional { get; init; }
    public string Value
    {
        get => get();
        set { if ((Optional || !string.IsNullOrWhiteSpace(value)) && value.Trim() != get()) { set(value.Trim()); Changed?.Invoke(); } Refresh(); }
    }
}

public sealed class DateField(string label, Func<DateOnly> get, Action<DateOnly> set, DateOnly min, DateOnly max) : Field(label)
{
    public DateTime Start => min.ToDateTime(default);
    public DateTime End => max.ToDateTime(default);
    public DateTime? Value
    {
        get => get().ToDateTime(default);
        set { if (value is { } d && DateOnly.FromDateTime(d) is var v && v != get() && v >= min && v <= max) { set(v); Changed?.Invoke(); } Refresh(); }
    }
}

public sealed class InfoField(string label, Func<string> get) : Field(label)
{
    public string Value => get();
}

/// <summary>A value that is chosen in a window of its own; the button shows what it is now.</summary>
public sealed class PickField(string label, Func<string> get, Action pick) : Field(label), System.Windows.Input.ICommand
{
    public string Value => get();
    public string Spoken => $"{Label}: {get()}";
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter)
    {
        try { pick(); }
        catch (InvalidOperationException e) { System.Windows.MessageBox.Show(e.Message, Label, System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning); }
        Changed?.Invoke();
    }
}

/// <summary>A button that does something to the record as a whole.</summary>
public sealed class ActionField(string label, Action run, Func<bool> enabled) : Field(label), System.Windows.Input.ICommand
{
    public event EventHandler? CanExecuteChanged { add => System.Windows.Input.CommandManager.RequerySuggested += value; remove => System.Windows.Input.CommandManager.RequerySuggested -= value; }
    public bool CanExecute(object? parameter) => enabled();
    public void Execute(object? parameter)
    {
        try { run(); }
        catch (InvalidOperationException e) { System.Windows.MessageBox.Show(e.Message, Label, System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning); }
        Changed?.Invoke();
    }
}

public sealed class FieldGroup(string title, params Field[] fields)
{
    public string Title => title;
    public IReadOnlyList<Field> Fields => fields;
}

/// <summary>One tab of a form. Its groups are built when the tab is shown, so they always reflect what was changed on the other tabs.</summary>
public sealed class FieldPage(string title, Func<IReadOnlyList<FieldGroup>> build)
{
    public FieldPage(string title, params FieldGroup[] groups) : this(title, () => groups) { }
    public string Title => title;
    public Action<FieldPage>? Shown { get; set; }
    /// <summary>The fields on screen.</summary>
    public IReadOnlyList<Field> Fields { get; private set; } = [];
    public IReadOnlyList<FieldGroup> Groups
    {
        get
        {
            var groups = build();
            Fields = [.. groups.SelectMany(g => g.Fields)];
            Shown?.Invoke(this);
            return groups;
        }
    }
    public override string ToString() => title;   // read out by screen readers as the tab's name
}
