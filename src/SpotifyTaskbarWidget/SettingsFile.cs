using System.Diagnostics;
using System.IO;
using System.Text.Json;
using SpotifyTaskbarWidget.Core;

namespace SpotifyTaskbarWidget;

internal static class SettingsFile
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static string Path { get; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SpotifyTaskbarWidget",
        "config.json");

    // Most people never had the file, so it is written with every setting and its default first.
    public static void EnsureExists(string path)
    {
        if (File.Exists(path)) return;
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(new AppConfig(), Json));
    }

    public static void Edit()
    {
        try
        {
            EnsureExists(Path);
            // Not the file's own program: for .json that is often a browser, or nothing at all.
            using var notepad = Process.Start(new ProcessStartInfo("notepad.exe") { ArgumentList = { Path } });
        }
        catch (Exception exception)
        {
            ErrorLog.Write("Settings", exception);
        }
    }
}
