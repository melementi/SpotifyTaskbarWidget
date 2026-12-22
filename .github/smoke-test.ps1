param([Parameter(Mandatory)][string]$Exe)

# Starts the widget, checks that it stays up without logging errors, and that it exits when asked to close.
$ErrorActionPreference = 'Stop'
$log = "$env:LOCALAPPDATA\SpotifyTaskbarWidget\error.log"

$widget = Start-Process $Exe -PassThru
Start-Sleep 15
if ($widget.HasExited) { throw "The widget exited after start with code $($widget.ExitCode)" }
$widget.Refresh()
"CPU $([math]::Round($widget.TotalProcessorTime.TotalSeconds, 2)) s, working set $([math]::Round($widget.WorkingSet64 / 1MB)) MB, private $([math]::Round($widget.PrivateMemorySize64 / 1MB)) MB, threads $($widget.Threads.Count)"

$before = $widget.TotalProcessorTime
Start-Sleep 10
$widget.Refresh()
"Idle CPU over 10 s: $([math]::Round(($widget.TotalProcessorTime - $before).TotalMilliseconds)) ms"

# taskkill cannot stand in for this: it does not pick the widget's window, which is owned by the taskbar.
Add-Type -Namespace Smoke -Name Win32 -MemberDefinition @'
[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string className, string title);
[DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr window);
[DllImport("user32.dll")] public static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
'@
$taskbar = [Smoke.Win32]::FindWindow('Shell_TrayWnd', [NullString]::Value)
$window = [Smoke.Win32]::FindWindow([NullString]::Value, 'SpotifyTaskbarWidget')
"Taskbar found: $($taskbar -ne 0), widget window found: $($window -ne 0), visible: $([Smoke.Win32]::IsWindowVisible($window))"
if ($window -eq 0) {
    Stop-Process $widget -Force
    if ($taskbar -ne 0) { throw 'There is a taskbar but no widget window' }
    if (Test-Path $log) { Get-Content $log; throw 'The widget logged errors' }
    'No taskbar on this machine, so the widget was only seen waiting for one'
    return
}

$WM_CLOSE = 0x0010
[void][Smoke.Win32]::PostMessage($window, $WM_CLOSE, 0, 0)
if (-not $widget.WaitForExit(10000)) {
    Stop-Process $widget -Force
    throw 'The widget did not exit after being asked to close'
}
if (Test-Path $log) { Get-Content $log; throw 'The widget logged errors' }
