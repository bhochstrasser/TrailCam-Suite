using System.Windows;
using TrailCam.Shared;

namespace TrailCam.UI;

// WPF owns the normal restore rectangle even when the window is maximized.
public static class WindowPersistence
{
    public static void Restore(Window window, WindowPlacement? saved)
    {
        if (saved is not { IsValid: true }) return;

        var virtualBounds = new Rect(SystemParameters.VirtualScreenLeft,
            SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth,
            SystemParameters.VirtualScreenHeight);
        window.Width = Math.Clamp(saved.Width, window.MinWidth,
            Math.Max(window.MinWidth, virtualBounds.Width));
        window.Height = Math.Clamp(saved.Height, window.MinHeight,
            Math.Max(window.MinHeight, virtualBounds.Height));

        // Require a usable portion of the title area on the virtual desktop;
        // otherwise let WPF center the window on the current display.
        var titleArea = new Rect(saved.Left, saved.Top, window.Width, 30);
        titleArea.Intersect(virtualBounds);
        if (!titleArea.IsEmpty && titleArea.Width >= 100 && titleArea.Height >= 20)
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = saved.Left;
            window.Top = saved.Top;
        }
        else
        {
            window.Width = Math.Min(window.Width, Math.Max(window.MinWidth, SystemParameters.WorkArea.Width));
            window.Height = Math.Min(window.Height, Math.Max(window.MinHeight, SystemParameters.WorkArea.Height));
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        if (saved.Maximized) window.WindowState = WindowState.Maximized;
    }

    public static WindowPlacement? Capture(Window window, WindowState lastNonMinimizedState)
    {
        var bounds = window.RestoreBounds;
        if (bounds.IsEmpty) return null;
        var placement = new WindowPlacement(bounds.Left, bounds.Top, bounds.Width, bounds.Height,
            lastNonMinimizedState == WindowState.Maximized);
        return placement.IsValid ? placement : null;
    }
}
