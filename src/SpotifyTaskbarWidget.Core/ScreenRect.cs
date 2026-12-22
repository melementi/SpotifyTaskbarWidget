using System.Runtime.InteropServices;

namespace SpotifyTaskbarWidget.Core;

// Field order matches the Win32 RECT, so the widget can hand this straight to Windows.
[StructLayout(LayoutKind.Sequential)]
public readonly record struct ScreenRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
}
