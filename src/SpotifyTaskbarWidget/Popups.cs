using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace SpotifyTaskbarWidget;

// Puts tooltips and the menu above the taskbar, where Windows opens its own.
internal static class Popups
{
    private const double Gap = 8;

    public static ToolTip AddToolTip(FrameworkElement owner, string text = "")
    {
        var toolTip = new ToolTip { Content = text, Placement = PlacementMode.Custom };
        toolTip.CustomPopupPlacementCallback = (popup, target, _) => Above(owner, popup, (target.Width - popup.Width) / 2);
        ToolTipService.SetInitialShowDelay(owner, 600);
        owner.ToolTip = toolTip;
        return toolTip;
    }

    public static void AttachMenu(ContextMenu menu, Window owner)
    {
        // Set on the owner: the service that opens menus replaces the menu's own placement with this one.
        ContextMenuService.SetPlacement(owner, PlacementMode.Custom);
        menu.CustomPopupPlacementCallback = (popup, _, _) =>
            Above(owner, popup, Mouse.GetPosition(owner).X * VisualTreeHelper.GetDpi(owner).DpiScaleX - popup.Width / 2);

        // Without the foreground the menu would stay open after a click elsewhere, because only the foreground
        // window hears about clicks outside itself. It has to happen before the menu opens: giving the
        // foreground to the open menu moves the keyboard focus, which closes it again.
        var before = IntPtr.Zero;
        var widget = IntPtr.Zero;
        owner.ContextMenuOpening += (_, _) =>
        {
            widget = new WindowInteropHelper(owner).Handle;
            before = GetForegroundWindow();
            SetForegroundWindow(widget);
        };
        // The keyboard goes back to where it was, unless the click that closed the menu already moved it.
        menu.Closed += (_, _) =>
        {
            if (before != IntPtr.Zero && GetForegroundWindow() == widget) SetForegroundWindow(before);
        };
    }

    public static bool IsForeground(Window window) => GetForegroundWindow() == new WindowInteropHelper(window).Handle;

    // Sizes and offsets are in physical pixels here, relative to the owner's top left corner.
    private static CustomPopupPlacement[] Above(FrameworkElement owner, Size popup, double x)
    {
        var top = Window.GetWindow(owner) is { } window ? owner.TranslatePoint(new Point(), window).Y : 0;
        var y = -(top + Gap) * VisualTreeHelper.GetDpi(owner).DpiScaleY - popup.Height;
        return [new CustomPopupPlacement(new Point(x, y), PopupPrimaryAxis.Horizontal)];
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr window);
}
