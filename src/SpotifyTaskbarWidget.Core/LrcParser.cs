using System.Globalization;
using System.Text.RegularExpressions;

namespace SpotifyTaskbarWidget.Core;

public static partial class LrcParser
{
    // [0-9], not \d: \d also matches other scripts' digits, which int.Parse rejects.
    private const string Stamp = @"[^\S\n]*\[([0-9]{1,3}):([0-9]{1,2})(?:[.:]([0-9]{1,3}))?\]";
    private const string Filler = "♪";

    [GeneratedRegex(@"\G" + Stamp)]
    private static partial Regex Timestamp();

    [GeneratedRegex("^" + Stamp, RegexOptions.Multiline)]
    private static partial Regex TimedRow();

    [GeneratedRegex(@"<[0-9]{1,3}:[0-9]{1,2}(?:[.:][0-9]{1,3})?>")]
    private static partial Regex WordStamp();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"^[^\S\n]*\[offset:\s*([+-]?[0-9]+)\s*\]", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex OffsetTag();

    /// <summary>Whether <see cref="Parse"/> would return anything, without building it.</summary>
    public static bool HasLines(string? lrc) => !string.IsNullOrEmpty(lrc) && TimedRow().IsMatch(lrc);

    public static IReadOnlyList<LyricLine> Parse(string? lrc)
    {
        var lines = new List<LyricLine>();
        if (string.IsNullOrEmpty(lrc)) return lines;

        foreach (var raw in lrc.Split('\n'))
        {
            var row = raw.TrimEnd('\r');
            var stamps = Timestamp().Matches(row);
            if (stamps.Count == 0) continue;

            var last = stamps[^1];
            var text = WithoutWordStamps(row[(last.Index + last.Length)..]);
            if (text.Length == 0) text = Filler;

            foreach (Match stamp in stamps)
                lines.Add(new LyricLine(ToTime(stamp), text));
        }

        // A positive offset makes the lyrics appear earlier.
        var offset = Offset(lrc);
        return lines
            .GroupBy(line => line.Time)
            .OrderBy(group => group.Key)
            .Select(group => new LyricLine(
                group.Key > offset ? group.Key - offset : TimeSpan.Zero,
                Merge(group)))
            .ToList();
    }

    private static string WithoutWordStamps(string text)
    {
        var bare = WordStamp().Replace(text, "");
        if (bare.Length != text.Length) bare = Spaces().Replace(bare, " ");
        return bare.Trim();
    }

    // Lines sharing a time are usually an original and its translation; only one of them could ever show.
    private static string Merge(IEnumerable<LyricLine> sameTime)
    {
        var texts = sameTime.Select(line => line.Text).Where(text => text != Filler).Distinct().ToList();
        return texts.Count == 0 ? Filler : string.Join(" / ", texts);
    }

    private static TimeSpan Offset(string lrc)
    {
        var tag = OffsetTag().Match(lrc);
        return tag.Success && int.TryParse(tag.Groups[1].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var ms)
            ? TimeSpan.FromMilliseconds(ms)
            : TimeSpan.Zero;
    }

    private static TimeSpan ToTime(Match stamp)
    {
        var minutes = int.Parse(stamp.Groups[1].Value, CultureInfo.InvariantCulture);
        var seconds = int.Parse(stamp.Groups[2].Value, CultureInfo.InvariantCulture);
        var milliseconds = stamp.Groups[3].Success
            ? int.Parse(stamp.Groups[3].Value.PadRight(3, '0'), CultureInfo.InvariantCulture)
            : 0;
        return new TimeSpan(0, 0, minutes, seconds, milliseconds);
    }
}
