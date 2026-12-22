using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SpotifyTaskbarWidget.Core;

/// <summary>Judges whether a search result is the track that is playing.</summary>
internal static partial class TrackMatch
{
    private const double CloseSeconds = 1;

    [GeneratedRegex(@"[,;&/×、]|\b(?:feat|ft|featuring|vs)\b\.?", RegexOptions.IgnoreCase)]
    private static partial Regex ArtistSeparator();

    /// <summary>How well the record fits (lower is better), or null when it is another track.</summary>
    public static int? Rank(TrackQuery query, string? title, string? artist, double duration)
    {
        if (TitleRank(query.Title, title) is not { } rank) return null;
        if (ArtistFits(query.Artist, artist)) return rank;

        // Artists are often spelled in another way or script; the right title at the right length
        // is enough, but ranks behind every record that also names the artist.
        var close = query.Duration > TimeSpan.Zero
            && Math.Abs(duration - query.Duration.TotalSeconds) <= CloseSeconds;
        return close || OtherScript(query.Artist, artist!) ? rank + 10 : null;
    }

    private static int? TitleRank(string wanted, string? found)
    {
        if (string.IsNullOrWhiteSpace(found)) return 0;

        var (full, other) = (Normalize(wanted), Normalize(found));
        if (Same(full, other)) return 0;

        var (core, otherCore) = (Normalize(TitleCleaner.Clean(wanted)), Normalize(TitleCleaner.Clean(found)));
        if (Same(core, otherCore)) return 1;

        // The full forms too: a second title is often given in brackets, which cleaning removes.
        return Overlaps(core, otherCore) || Overlaps(full, other) ? 2 : null;
    }

    private static bool ArtistFits(string wanted, string? found)
    {
        if (string.IsNullOrWhiteSpace(wanted) || string.IsNullOrWhiteSpace(found)) return true;

        var others = Artists(found);
        return Artists(wanted).Any(name => others.Any(other => Same(name, other) || Overlaps(name, other)));
    }

    // The whole credit as well as each name, so that order and joining words do not matter.
    private static List<string> Artists(string credit) =>
        ArtistSeparator().Split(credit)
            .Prepend(credit)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => Normalize(name))
            .Select(name => name.StartsWith("the ", StringComparison.Ordinal) ? name[4..] : name)
            .ToList();

    // Only names with letters can differ in script; "311" says nothing either way.
    private static bool OtherScript(string wanted, string found)
    {
        var (a, b) = (Normalize(wanted), Normalize(found));
        return a.Any(char.IsLetter) && b.Any(char.IsLetter)
            && a.Any(char.IsAsciiLetter) != b.Any(char.IsAsciiLetter);
    }

    private static bool Same(string a, string b) =>
        a == b || a.Replace(" ", "") == b.Replace(" ", "");

    private static bool Overlaps(string a, string b)
    {
        var (shorter, longer) = a.Length <= b.Length ? (a, b) : (b, a);
        // Chinese and Japanese do not put spaces between words; elsewhere only whole words count.
        return shorter.Any(c => c >= '\u2E80')
            ? longer.Contains(shorter, StringComparison.Ordinal)
            : $" {longer} ".Contains($" {shorter} ", StringComparison.Ordinal);
    }

    // Lower case without accents or punctuation, words separated by single spaces.
    private static string Normalize(string text)
    {
        var result = new StringBuilder(text.Length);
        var gap = false;
        foreach (var c in Decompose(text))
        {
            // Only the Latin, Greek and Cyrillic accents; marks in other scripts carry the vowels.
            if (c is >= '\u0300' and <= '\u036F' or '\'' or '’' or '‘' or '`' or '.') continue;

            var word = char.IsLetterOrDigit(c) || char.GetUnicodeCategory(c)
                is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;
            if (!word && c != '&')
            {
                gap = true;
                continue;
            }

            if (gap && result.Length > 0) result.Append(' ');
            gap = false;
            if (c == '&') result.Append("and");
            else result.Append(char.ToLowerInvariant(c));
        }

        // A title such as "÷" is nothing but symbols; comparing those beats comparing two empty strings.
        return result.Length > 0 ? result.ToString() : text.Trim();
    }

    private static string Decompose(string text)
    {
        try
        {
            return text.Normalize(NormalizationForm.FormKD);
        }
        catch (ArgumentException)
        {
            // Half a surrogate pair, from a badly cut string.
            return text;
        }
    }
}
