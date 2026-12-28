using System.Windows;
using TrailCam.Shared;
using TrailCam.UI;
namespace TrailCamOrganizer;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var store = SettingsStore.For(AppKind.Organizer);
        MigrationPrompt.Offer(AppKind.Organizer,store);
        var loaded = store.Load();
        ThemeManager.Apply(loaded.Settings.DarkMode);
        MainWindow = new MainWindow(store, loaded);
        MainWindow.Show();
    }
}
