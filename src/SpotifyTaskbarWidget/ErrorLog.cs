using System.IO;

namespace SpotifyTaskbarWidget;

// The widget has no console and no window to report into; without this file a failure leaves no trace.
internal static class ErrorLog
{
    private const long MaxBytes = 256 * 1024;
    private static readonly object Gate = new();
    private static string last = "";

    public static string Path { get; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SpotifyTaskbarWidget",
        "error.log");

    public static void Write(string where, Exception exception)
    {
        try
        {
            var entry = $"{where}: {exception}";
            lock (Gate)
            {
                // A fault in something that runs every few seconds would otherwise keep the disk busy for good.
                if (entry == last) return;
                last = entry;

                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
                var file = new FileInfo(Path);
                if (file.Exists && file.Length > MaxBytes) file.Delete();
                File.AppendAllText(Path, $"{DateTimeOffset.Now:u} {entry}{Environment.NewLine}");
            }
        }
        catch (Exception)
        {
            // Logging is the last resort; if it fails too there is nowhere left to report to.
        }
    }
}
