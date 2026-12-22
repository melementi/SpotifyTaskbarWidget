$ErrorActionPreference = 'Stop'
Add-Type -Namespace M -Name W -MemberDefinition @'
[DllImport("kernel32.dll")] public static extern bool QueryProcessCycleTime(IntPtr process, out ulong cycles);
[DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
[DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
[DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr w);
[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr w, System.Text.StringBuilder n, int c);
'@
function Sample($p) {
    $c = [uint64]0; [void][M.W]::QueryProcessCycleTime($p.Handle, [ref]$c)
    $s = (Get-CimInstance Win32_PerfRawData_PerfProc_Thread -Filter "IDProcess=$($p.Id)" | Measure-Object ContextSwitchesPersec -Sum).Sum
    [pscustomobject]@{ Cycles = $c; Switches = $s }
}
$note = Start-Process notepad -PassThru; Start-Sleep 3; $note.Refresh()
[void][M.W]::SetForegroundWindow($note.MainWindowHandle)
$n = [System.Text.StringBuilder]::new(64); [void][M.W]::GetClassName([M.W]::GetForegroundWindow(), $n, 64); "Foreground: $n"
foreach ($round in 1..2) { foreach ($name in 'base', 'nofg', 'win-x64') {
    $p = Start-Process "artifacts/$name/SpotifyTaskbarWidget.exe" -PassThru
    Start-Sleep 12
    $a = Sample $p; Start-Sleep 20; $b = Sample $p
    $until = (Get-Date).AddSeconds(10); $i = 0
    while ((Get-Date) -lt $until) { $i++; [void][M.W]::SetCursorPos(200 + $i % 400, 200 + $i % 200); Start-Sleep -Milliseconds 8 }
    $d = Sample $p
    "MEASURE $name | idle: $([math]::Round(($b.Cycles - $a.Cycles) / 20e6, 2)) Mcycles/s, $([math]::Round(($b.Switches - $a.Switches) / 20, 1)) switches/s | mouse moving: $([math]::Round(($d.Cycles - $b.Cycles) / 10e6, 2)) Mcycles/s, $([math]::Round(($d.Switches - $b.Switches) / 10, 1)) switches/s"
    Stop-Process $p -Force; $p.WaitForExit()
} }
Stop-Process $note -Force -ErrorAction SilentlyContinue
