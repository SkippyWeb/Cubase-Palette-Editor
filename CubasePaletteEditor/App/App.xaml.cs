using System.Windows;

namespace PaletteEditor;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, x) =>
        {
            MessageBox.Show($"Something went wrong:\n\n{x.Exception.Message}\n\nYour palettes are still open. Nothing was saved by this action.", "Cubase Palette Editor", MessageBoxButton.OK, MessageBoxImage.Error);
            x.Handled = true;
        };
        new MainWindow(e.Args.FirstOrDefault()).Show();
    }
}
