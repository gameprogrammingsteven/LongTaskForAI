using System.Windows;

namespace ContextBoard.Desktop;

public partial class App : Application
{
    private BoardStore? store;

    private void OnStartup(object sender, StartupEventArgs e)
    {
        try
        {
            var directory = BoardStore.ResolveDataDirectory(
                Environment.GetEnvironmentVariable("Board__DataDirectory"), Environment.CurrentDirectory);
            store = new BoardStore(directory);
            new MainWindow(store, directory).Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not open the board. Check the data directory and permissions.\n\n{ex.Message}",
                "Context Board", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private void OnExit(object sender, ExitEventArgs e) => store?.Dispose();
}
