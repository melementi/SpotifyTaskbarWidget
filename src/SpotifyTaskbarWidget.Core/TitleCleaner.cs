using System.Text.RegularExpressions;

namespace SpotifyTaskbarWidget.Core;

public static partial class TitleCleaner
{
    // Innermost pairs only; applied repeatedly this removes nested brackets from the inside out.
    [GeneratedRegex(@"\s*[\(\[][^\(\)\[\]]*[\)\]]")]
    private static partial Regex Bracketed();

    [GeneratedRegex(@"\s+(?:feat|ft)\.\s.*$", RegexOptions.IgnoreCase)]
    private static partial Regex Featuring();

    public static string Clean(string title)
    {
        // Brackets go first, so a " - " inside them cannot cut the title in the middle of a pair.
        var cleaned = title;
        for (var previous = ""; previous != cleaned;)
        {
            previous = cleaned;
            cleaned = Bracketed().Replace(cleaned, "");
        }

        cleaned = cleaned.Trim();
        if (cleaned.StartsWith("- ", StringComparison.Ordinal)) return title;

        var dash = cleaned.IndexOf(" - ", StringComparison.Ordinal);
        if (dash > 0) cleaned = cleaned[..dash];
        cleaned = Featuring().Replace(cleaned, "").Trim();

        return cleaned.Length == 0 ? title : cleaned;
    }

    public static string PrimaryArtist(string artist)
    {
        var cut = artist.IndexOfAny([',', ';']);
        return cut > 0 ? artist[..cut].Trim() : artist;
    }
}
