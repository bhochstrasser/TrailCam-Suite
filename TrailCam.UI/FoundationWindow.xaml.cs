using System.IO;
using System.Windows;
using System.Windows.Controls;
using TrailCam.Shared;
namespace TrailCam.UI;

public partial class FoundationWindow : UserControl
{
    private AppKind kind;
    private SettingsStore? store;
    private AppSettings settings = new();

    public FoundationWindow() => InitializeComponent();

    public void Configure(Window owner, AppKind app, SettingsStore settingsStore, SettingsLoad loaded)
    {
        kind = app;
        store = settingsStore;
        settings = loaded.Settings;
        WindowPersistence.Restore(owner, settings.Window);
        WindowState lastNonMinimized = owner.WindowState;
        owner.StateChanged += (_, _) =>
        {
            if (owner.WindowState != WindowState.Minimized)
                lastNonMinimized = owner.WindowState;
        };
        owner.Closing += (_, e) =>
        {
            if (e.Cancel) return;
            var placement = WindowPersistence.Capture(owner, lastNonMinimized);
            if (placement == null || placement == settings.Window) return;
            var updated = settings with { Window = placement };
            try
            {
                settingsStore.Save(updated);
                settings = updated;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Let the user close without saving or cancel to preserve their current window.
                e.Cancel = ThemedDialog.Show(owner,
                    "Window placement could not be saved. Close anyway?\n\n" + ex.Message,
                    "TrailCam Suite", MessageBoxButton.YesNo, MessageBoxImage.Warning,
                    MessageBoxResult.No) != MessageBoxResult.Yes;
            }
        };
        Heading.Text = app == AppKind.Organizer ? "TrailCam Organizer" : "TrailCam Editor";
        Subheading.Text = app == AppKind.Organizer
            ? "Organizer foundation · OCR and file operations arrive in later development builds."
            : "Editor foundation · Playback, review and compilation arrive in later development builds.";
        BuildLabel.Text = app == AppKind.Organizer ? BuildInfo.OrganizerVersion : BuildInfo.Version;
        SettingsNote.Text = "Development settings: " + store.PathName;
        ThemeButton.Content = settings.DarkMode ? "Light mode" : "Dark mode";
        Discover();
        if (loaded.Warning is not null) StatusLabel.Text = loaded.Warning;
    }
    private void Discover()
    {
        ToolsList.ItemsSource = DependencyLocator.Discover(kind, AppContext.BaseDirectory,
            Environment.GetEnvironmentVariable("PATH"), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
        StatusLabel.Text = "Development foundation ready";
    }
    private void RefreshDependencies(object sender, RoutedEventArgs e) => Discover();
    private void ToggleTheme(object sender, RoutedEventArgs e)
    {
        if (store is null) return;
        var updated = settings with { DarkMode = !settings.DarkMode };
        try
        {
            store.Save(updated);
            ThemeManager.Apply(updated.DarkMode);
            settings = updated;
            ThemeButton.Content = settings.DarkMode ? "Light mode" : "Dark mode";
            StatusLabel.Text = "Theme saved";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { StatusLabel.Text = "Theme not saved: " + ex.Message; }
    }
}
