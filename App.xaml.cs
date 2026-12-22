using System.IO;
using System.Windows;

namespace PosFilter;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Length > 0 && e.Args[0] == "--apply-update")
        {
            try
            {
                if (e.Args.Length != 4 || !int.TryParse(e.Args[3], out var parentId))
                    throw new InvalidDataException("Neplatné parametre aktualizácie.");
                UpdateInstaller.Apply(e.Args[1], e.Args[2], parentId);
                Shutdown(0);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
                                       or TimeoutException or System.ComponentModel.Win32Exception or AggregateException or InvalidOperationException)
            {
                MessageBox.Show($"Aktualizáciu sa nepodarilo dokončiť: {ex.Message}", "Chyba aktualizácie",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(1);
            }
            return;
        }

        var window = new MainWindow();
        MainWindow = window;
        window.Show();
        if (e.Args.Length == 3 && e.Args[0] == "--cleanup-update" && int.TryParse(e.Args[2], out var helperId))
            CleanupUpdate(e.Args[1], helperId);
    }

    private async void CleanupUpdate(string directory, int helperId)
    {
        try { await Task.Run(() => UpdateInstaller.Cleanup(directory, helperId)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or TimeoutException)
        {
            MessageBox.Show($"Dočasné súbory aktualizácie sa nepodarilo odstrániť: {ex.Message}", "Aktualizácia",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}

