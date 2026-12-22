using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SpotifyTaskbarWidget.Core;

public sealed class LyricsCache(string directory)
{
    private const int PruneAbove = 2000;
    private const int PruneTo = 1500;
    private int pruned;

    public static string KeyFor(TrackQuery query)
    {
        var seconds = (long)Math.Round(query.Duration.TotalSeconds);
        var text = $"{query.Artist.Trim().ToLowerInvariant()}|{query.Title.Trim().ToLowerInvariant()}|{seconds}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    /// <summary>The clean-up started by the first write; completed until then.</summary>
    internal Task Pruning { get; private set; } = Task.CompletedTask;

    public async Task<LyricsResult?> TryGetAsync(TrackQuery query, CancellationToken ct = default)
    {
        var path = PathFor(query);
        if (!File.Exists(path)) return null;

        try
        {
            return JsonSerializer.Deserialize<LyricsResult>(await File.ReadAllTextAsync(path, ct));
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            // An unreadable entry is a miss; the lyrics are fetched again.
            return null;
        }
    }

    public async Task PutAsync(TrackQuery query, LyricsResult result)
    {
        // Written aside and moved into place, so that a crash cannot leave half an entry.
        var temporary = Path.Combine(directory, Path.GetRandomFileName() + ".tmp");
        try
        {
            Directory.CreateDirectory(directory);
            await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(result));
            File.Move(temporary, PathFor(query), overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The cache only saves a network request; a locked or unwritable folder must not cost the lyrics.
            TryDelete(temporary);
        }

        if (Interlocked.Exchange(ref pruned, 1) == 0) Pruning = Task.Run(Prune);
    }

    private void Prune()
    {
        try
        {
            var folder = new DirectoryInfo(directory);
            if (!folder.Exists) return;

            // Left behind if the process died in the middle of a write.
            var stale = DateTime.UtcNow.AddHours(-1);
            foreach (var file in folder.EnumerateFiles("*.tmp").Where(file => file.LastWriteTimeUtc < stale))
                TryDelete(file.FullName);

            var entries = folder.GetFiles("*.json");
            if (entries.Length <= PruneAbove) return;

            foreach (var file in entries.OrderByDescending(file => file.LastWriteTimeUtc).Skip(PruneTo))
                TryDelete(file.FullName);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private string PathFor(TrackQuery query) => Path.Combine(directory, KeyFor(query) + ".json");
}
