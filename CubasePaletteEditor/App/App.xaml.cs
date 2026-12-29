using System.Windows;

namespace PaletteEditor;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, x) =>
        {
            string text = $"{x.Exception.Message}\n\nYour palettes are still open. Nothing was saved by this action.";
            x.Handled = true;
            if (MainWindow is { IsLoaded: true } w) Ask.Show(w, "Something went wrong", text, "OK", "Close");
            else MessageBox.Show(text, "Something went wrong", MessageBoxButton.OK, MessageBoxImage.Error);
        };
        new MainWindow(e.Args.FirstOrDefault()).Show();
    }
}
