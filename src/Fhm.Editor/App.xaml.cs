using System.Windows;

namespace Fhm.Editor;

public partial class App : Application
{
    private void OnStartup(object sender, StartupEventArgs e)
    {
        DispatcherUnhandledException += (_, x) =>
        {
            MessageBox.Show(x.Exception.Message, "Something went wrong", MessageBoxButton.OK, MessageBoxImage.Error);
            x.Handled = true;
        };
        // Optional arguments: a saved_games folder, a backup folder and an options file to use instead of the usual ones.
        new MainWindow(e.Args.ElementAtOrDefault(0), e.Args.ElementAtOrDefault(1), Options.Load(e.Args.ElementAtOrDefault(2) ?? Options.DefaultPath)).Show();
    }
}
