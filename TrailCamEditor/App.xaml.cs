using System.Windows;
using TrailCam.Shared;
using TrailCam.UI;
namespace TrailCamEditor;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var store = SettingsStore.For(AppKind.Editor);
        MigrationPrompt.Offer(AppKind.Editor,store);
        var loaded = store.Load();
        ThemeManager.Apply(loaded.Settings.DarkMode);
        var window = new MainWindow(store, loaded);
        MainWindow = window;
        if (e.Args.Length > 0)
        {
            string sessionFile = e.Args[0];
            // Run after the constructor's Loaded handler has initialized VLC
            // and the crash-recovery workflow.
            window.Loaded += OpenRequestedSession;
            void OpenRequestedSession(object sender, RoutedEventArgs args)
            {
                window.Loaded -= OpenRequestedSession;
                window.OpenStartupSession(sessionFile);
            }
        }
        window.Show();
    }
}
