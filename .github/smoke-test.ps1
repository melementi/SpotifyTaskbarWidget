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

taskkill /im SpotifyTaskbarWidget.exe | Out-Host
if (-not $widget.WaitForExit(10000)) {
    Stop-Process $widget -Force
    throw 'The widget did not exit after being asked to close'
}
if (Test-Path $log) { Get-Content $log; throw 'The widget logged errors' }
