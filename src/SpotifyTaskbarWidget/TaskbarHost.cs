using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using SpotifyTaskbarWidget.Core;
using static SpotifyTaskbarWidget.NativeMethods;

namespace SpotifyTaskbarWidget;

// Keeps the widget on the taskbar. Windows reports the changes that matter, so between them nothing runs
// except a slow check for the few that go unreported.
internal sealed class TaskbarHost : IDisposable
{
    private const long TaskbarInterval = 33;
    // Dragging a window reports every pixel, and only its growing to fullscreen is of interest.
    private const long ForegroundInterval = 100;
    // A window going fullscreen, or a taskbar after a display change, can still be on its way.
    private const long SettleDelay = 300;
    private static readonly TimeSpan FallbackInterval = TimeSpan.FromSeconds(1);

    private readonly Window window;
    private readonly int maxWidth;
    private readonly StringBuilder classNameBuffer = new(64);
    private readonly uint taskbarCreated = RegisterWindowMessage("TaskbarCreated");
    private readonly DispatcherTimer updateTimer = new(DispatcherPriority.Normal);
    private readonly DispatcherTimer fallbackTimer = new(DispatcherPriority.Background) { Interval = FallbackInterval };

    // Windows holds only a raw pointer to the callback; without this field it would be garbage collected.
    private readonly WinEventProc onWinEvent;

    private IntPtr hwnd;
    private HwndSource? source;
    private IntPtr taskbar;
    private IntPtr start;
    private uint taskbarThread;
    private IntPtr foreground;
    private uint foregroundProcess;
    private IntPtr foregroundHook;
    private IntPtr taskbarOrderHook;
    private IntPtr taskbarMoveHook;
    private IntPtr foregroundMoveHook;

    private long? due;
    private long lastUpdate;
    private bool unsettled;
    private long settleAt;
    private bool foregroundChanged;
    private bool disposed;

    public TaskbarHost(Window window, int maxWidth)
    {
        this.window = window;
        this.maxWidth = maxWidth;
        onWinEvent = OnWinEvent;
        updateTimer.Tick += (_, _) => Update();
        fallbackTimer.Tick += (_, _) => Update();
    }

    /// <summary>A window of another process came to the front.</summary>
    public event Action? ForegroundChanged;

    public void Attach()
    {
        hwnd = new WindowInteropHelper(window).Handle;
        var style = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(style | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE));

        source = HwndSource.FromHwnd(hwnd);
        source?.AddHook(OnMessage);
        window.Closed += (_, _) => Dispose();
        foregroundHook = Hook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, 0, 0);
        fallbackTimer.Start();
        // WPF cannot show a window that is still being created, so the first update waits its turn.
        Request(TaskbarInterval);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        updateTimer.Stop();
        fallbackTimer.Stop();
        source?.RemoveHook(OnMessage);
        Unhook(ref foregroundHook);
        Unhook(ref taskbarOrderHook);
        Unhook(ref taskbarMoveHook);
        Unhook(ref foregroundMoveHook);
    }

    private IntPtr OnMessage(IntPtr target, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == taskbarCreated)
        {
            // A new explorer can reuse the old handle and thread number, but the old hooks stay silent.
            taskbarThread = 0;
            RequestSettled(TaskbarInterval);
        }
        else if (message is WM_DISPLAYCHANGE or WM_DPICHANGED or WM_SETTINGCHANGE)
        {
            RequestSettled(TaskbarInterval);
        }
        return IntPtr.Zero;
    }

    // Runs once per event, sometimes hundreds of times a second, and possibly in the middle of an update.
    private void OnWinEvent(IntPtr hook, uint type, IntPtr target, int idObject, int idChild, uint thread, uint time)
    {
        if (disposed) return;
        try
        {
            switch (type)
            {
                case EVENT_SYSTEM_FOREGROUND:
                    foregroundChanged = true;
                    RequestSettled(TaskbarInterval);
                    break;
                // Names the parent whose children changed order, and its client area rather than the window.
                case EVENT_OBJECT_REORDER:
                    Request(TaskbarInterval);
                    break;
                // The caret and the mouse pointer report their moves as well.
                case EVENT_OBJECT_SHOW or EVENT_OBJECT_HIDE or EVENT_OBJECT_LOCATIONCHANGE
                    when idObject == OBJID_WINDOW && target != IntPtr.Zero:
                    if (target == taskbar || target == start) Request(TaskbarInterval);
                    else if (target == foreground) RequestSettled(ForegroundInterval);
                    break;
            }
        }
        catch (Exception exception)
        {
            // The caller is Windows itself; an exception reaching it would end the process.
            ErrorLog.Write("WinEvent", exception);
        }
    }

    private void RequestSettled(long interval)
    {
        unsettled = true;
        Request(interval);
    }

    private void Request(long interval)
    {
        var now = Environment.TickCount64;
        if (disposed || UpdateThrottle.Reschedule(due, lastUpdate, now, interval) is not { } next) return;
        due = next;
        updateTimer.Stop();
        updateTimer.Interval = TimeSpan.FromMilliseconds(next - now);
        updateTimer.Start();
    }

    private void Update()
    {
        if (disposed) return;
        updateTimer.Stop();
        due = null;
        lastUpdate = Environment.TickCount64;
        // Cleared first: events that arrive while this runs must lead to another update.
        var recheck = unsettled;
        var announce = foregroundChanged;
        unsettled = false;
        foregroundChanged = false;

        WatchTaskbar();
        WatchForeground();
        var visible = ShouldShow();
        if (visible && window.Visibility != Visibility.Visible) recheck = true;
        // The menu stands above an auto-hiding taskbar, which slides away as the pointer moves up to it.
        if (visible || window.ContextMenu is not { IsOpen: true }) SetVisible(visible);

        // Kept as a moment in time, because another event can bring the next update forward.
        if (recheck) settleAt = lastUpdate + SettleDelay;
        if (settleAt > lastUpdate) Request(settleAt - lastUpdate);
        if (announce && foreground != IntPtr.Zero && foregroundProcess != Environment.ProcessId) ForegroundChanged?.Invoke();
    }

    // Explorer can restart at any time, which leaves the hooks on a thread that no longer exists.
    private void WatchTaskbar()
    {
        var found = FindWindow("Shell_TrayWnd", null);
        uint process = 0;
        var thread = found == IntPtr.Zero ? 0 : GetWindowThreadProcessId(found, out process);
        if (thread == 0) found = IntPtr.Zero;

        var hooked = taskbarOrderHook != IntPtr.Zero && taskbarMoveHook != IntPtr.Zero;
        if (found == taskbar && thread == taskbarThread && (hooked || thread == 0)) return;

        Unhook(ref taskbarOrderHook);
        Unhook(ref taskbarMoveHook);
        taskbar = found;
        taskbarThread = thread;
        start = IntPtr.Zero;
        // Without a process and thread the hooks would listen to every window on the desktop.
        if (thread == 0 || process == 0) return;

        // One range for both would also cover focus, selection and state changes, which explorer reports constantly.
        taskbarOrderHook = Hook(EVENT_OBJECT_SHOW, EVENT_OBJECT_REORDER, process, thread);
        taskbarMoveHook = Hook(EVENT_OBJECT_LOCATIONCHANGE, EVENT_OBJECT_LOCATIONCHANGE, process, thread);
    }

    // F11 and fullscreen video resize the window in front without changing which one it is.
    private void WatchForeground()
    {
        var front = GetForegroundWindow();
        if (front == foreground) return;

        Unhook(ref foregroundMoveHook);
        foreground = front;
        foregroundProcess = 0;
        if (front == IntPtr.Zero) return;

        var thread = GetWindowThreadProcessId(front, out foregroundProcess);
        if (thread == 0 || foregroundProcess == 0) return;
        // The taskbar's own thread is already being watched.
        if (foregroundProcess == Environment.ProcessId || thread == taskbarThread) return;
        foregroundMoveHook = Hook(EVENT_OBJECT_LOCATIONCHANGE, EVENT_OBJECT_LOCATIONCHANGE, foregroundProcess, thread);
    }

    private IntPtr Hook(uint first, uint last, uint process, uint thread) =>
        SetWinEventHook(first, last, IntPtr.Zero, onWinEvent, process, thread, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);

    private static void Unhook(ref IntPtr hook)
    {
        if (hook != IntPtr.Zero) UnhookWinEvent(hook);
        hook = IntPtr.Zero;
    }

    private void SetVisible(bool visible)
    {
        var wanted = visible ? Visibility.Visible : Visibility.Hidden;
        // The window can be destroyed together with its owner during the calls above, and WPF refuses to show it then.
        if (!disposed && window.Visibility != wanted) window.Visibility = wanted;
    }

    private bool ShouldShow()
    {
        if (taskbar == IntPtr.Zero || !IsWindowVisible(taskbar) || !GetWindowRect(taskbar, out var bar)) return false;

        var monitor = MonitorOf(bar, out var info);
        return TaskbarLayout.MostlyOn(bar, info.rcMonitor)
            && Place(bar)
            && !FullscreenCovers(monitor, info);
    }

    // An auto-hidden taskbar has slid off its monitor, possibly onto the one below it, so its position alone
    // can name the wrong one. Windows 11 always keeps this taskbar on the primary monitor.
    private IntPtr MonitorOf(ScreenRect bar, out MONITORINFO info)
    {
        info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        var primary = MonitorFromPoint(default, MONITOR_DEFAULTTOPRIMARY);
        if (GetMonitorInfo(primary, ref info) && TaskbarLayout.Touches(bar, info.rcMonitor)) return primary;

        var nearest = MonitorFromWindow(taskbar, MONITOR_DEFAULTTONEAREST);
        GetMonitorInfo(nearest, ref info);
        return nearest;
    }

    private bool Place(ScreenRect bar)
    {
        var reowned = GetWindowLongPtr(hwnd, GWLP_HWNDPARENT) != taskbar;
        if (reowned)
        {
            // An owned window stays above its owner, so clicking the taskbar cannot cover the widget.
            SetWindowLongPtr(hwnd, GWLP_HWNDPARENT, taskbar);
        }

        // A mirrored (right-to-left) taskbar has the clock and tray on the left, which the widget must not cover.
        if ((GetWindowLongPtr(taskbar, GWL_EXSTYLE).ToInt64() & WS_EX_LAYOUTRTL) != 0) return false;

        // Windows 11 keeps a legacy "Start" child window that tracks the Start button's position.
        start = FindWindowEx(taskbar, IntPtr.Zero, "Start", null);
        int? startLeft = start != IntPtr.Zero && GetWindowRect(start, out var button) ? button.Left : null;
        // A left-aligned taskbar, or one crowded with apps, leaves no room left of the Start button.
        if (TaskbarLayout.Place(bar, startLeft, GetDpiForWindow(taskbar) / 96.0, maxWidth) is not { } wanted) return false;

        // Ownership alone does not keep the widget on top: explorer raises the taskbar without its owned
        // windows, and a new owner after an explorer restart does not reorder anything.
        if (reowned || !GetWindowRect(hwnd, out var current) || current != wanted || IsBelow(taskbar))
            SetWindowPos(hwnd, JustAbove(taskbar), wanted.Left, wanted.Top, wanted.Width, wanted.Height, SWP_NOACTIVATE);
        return true;
    }

    // Inserting directly above the taskbar, rather than at the top of the topmost band, keeps
    // Start, jump lists and other shell popups above the widget.
    private static IntPtr JustAbove(IntPtr taskbar)
    {
        var above = GetWindow(taskbar, GW_HWNDPREV);
        return above == IntPtr.Zero ? HWND_TOPMOST : above;
    }

    private bool IsBelow(IntPtr other)
    {
        for (var above = GetWindow(hwnd, GW_HWNDPREV); above != IntPtr.Zero; above = GetWindow(above, GW_HWNDPREV))
        {
            if (above == other) return true;
        }
        return false;
    }

    private bool FullscreenCovers(IntPtr monitor, in MONITORINFO info)
    {
        if (foreground == IntPtr.Zero || foreground == hwnd || foreground == taskbar) return false;

        // With the focus on another monitor, a fullscreen video or game can still be covering this one.
        var candidate = MonitorFromWindow(foreground, MONITOR_DEFAULTTONEAREST) == monitor
            ? foreground
            : TopWindowOn(monitor);
        if (candidate == IntPtr.Zero || !GetWindowRect(candidate, out var rect) || !TaskbarLayout.Covers(rect, info.rcMonitor)) return false;

        // An auto-hiding taskbar reserves no space, so maximized windows reach every edge too.
        if (info.rcWork == info.rcMonitor && IsZoomed(candidate)) return false;

        // The desktop and Task View span the whole monitor but keep the taskbar visible.
        return ClassNameOf(candidate) is not ("Progman" or "WorkerW" or "XamlExplorerHostIslandWindow");
    }

    // The highest ordinary application window on the monitor. Overlays, tool windows and hidden
    // (cloaked) windows are skipped: they sit above everything without covering anything.
    private IntPtr TopWindowOn(IntPtr monitor)
    {
        const int limit = 512;
        var seen = 0;
        for (var window = GetTopWindow(IntPtr.Zero); window != IntPtr.Zero && seen < limit; window = GetWindow(window, GW_HWNDNEXT), seen++)
        {
            if (window == hwnd || window == taskbar) continue;
            if (!IsWindowVisible(window) || IsIconic(window)) continue;

            var style = GetWindowLongPtr(window, GWL_EXSTYLE).ToInt64();
            if ((style & (WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT)) != 0) continue;
            if (DwmGetWindowAttribute(window, DWMWA_CLOAKED, out var cloaked, sizeof(int)) == 0 && cloaked != 0) continue;
            if (MonitorFromWindow(window, MONITOR_DEFAULTTONULL) != monitor) continue;

            return window;
        }
        return IntPtr.Zero;
    }

    private string ClassNameOf(IntPtr target)
    {
        // The buffer is reused between calls, so a failed call must not leave the previous window's name in it.
        classNameBuffer.Clear();
        return GetClassName(target, classNameBuffer, classNameBuffer.Capacity) > 0 ? classNameBuffer.ToString() : "";
    }
}
