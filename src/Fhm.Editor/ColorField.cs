using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Fhm.Editor;

/// <summary>A colour, chosen in Windows' own colour window.</summary>
public sealed class ColorField(string label, Func<(byte R, byte G, byte B)> get, Action<(byte R, byte G, byte B)> set) : Field(label), ICommand
{
    public Brush Swatch { get { var (r, g, b) = get(); return new SolidColorBrush(Color.FromRgb(r, g, b)); } }
    public string Value { get { var (r, g, b) = get(); return $"#{r:X2}{g:X2}{b:X2}"; } }
    public string Spoken => $"{Label}: {Value}";
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter)
    {
        if (Ask(get()) is not { } c || c == get()) return;
        set(c);
        Changed?.Invoke();
        Refresh();
    }

    private static readonly int[] Custom = [.. Enumerable.Repeat(0xffffff, 16)];   // the window's own row of colours, kept while the editor is open

    private static (byte, byte, byte)? Ask((byte R, byte G, byte B) now)
    {
        var own = GCHandle.Alloc(Custom, GCHandleType.Pinned);
        try
        {
            var c = new ChooseColorInfo
            {
                Size = Marshal.SizeOf<ChooseColorInfo>(), Owner = new WindowInteropHelper(Application.Current.MainWindow).Handle,
                Result = now.R | now.G << 8 | now.B << 16, Custom = own.AddrOfPinnedObject(), Flags = 0x1 | 0x2,   // start from the colour given, opened in full
            };
            return ChooseColor(ref c) ? ((byte)c.Result, (byte)(c.Result >> 8), (byte)(c.Result >> 16)) : null;
        }
        finally { own.Free(); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ChooseColorInfo { public int Size; public IntPtr Owner, Instance; public int Result; public IntPtr Custom; public int Flags; public IntPtr Data, Hook, Template; }
    [DllImport("comdlg32.dll", EntryPoint = "ChooseColorW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ChooseColor(ref ChooseColorInfo info);
}
