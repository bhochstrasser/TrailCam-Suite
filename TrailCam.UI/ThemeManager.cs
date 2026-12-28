using System.Windows;
using System.Windows.Interop;
using System.Runtime.InteropServices;
namespace TrailCam.UI;

public static class ThemeManager
{
    private static bool registered, darkTheme;
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    private static void ApplyTitleBar(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;
        int value = darkTheme ? 1 : 0;
        try
        {
            if (DwmSetWindowAttribute(handle, 20, ref value, sizeof(int)) != 0)
                _ = DwmSetWindowAttribute(handle, 19, ref value, sizeof(int));
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }
    private static ResourceDictionary? palette;
    private static ResourceDictionary? controls;
    private static ResourceDictionary Dictionary(string name) => new()
    {
        Source = new Uri($"pack://application:,,,/TrailCam.UI;component/Themes/{name}.xaml", UriKind.Absolute)
    };
    public static void Apply(bool dark)
    {
        darkTheme = dark;
        if (!registered)
        {
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
                new RoutedEventHandler((sender, _) => { if (sender is Window window) ApplyTitleBar(window); }));
            registered = true;
        }
        var resources = Application.Current.Resources.MergedDictionaries;
        var next = Dictionary(dark ? "Dark" : "Light");
        if (palette is not null && resources.Contains(palette)) resources.Remove(palette);
        resources.Insert(0, next);
        palette = next;
        if (controls is null)
        {
            controls = Dictionary("Controls");
            resources.Add(controls);
        }
        foreach (Window window in Application.Current.Windows) ApplyTitleBar(window);
    }
}
