using System.Text.RegularExpressions;

namespace GeocodingApi.Services;

/// <summary>
/// Strips unit qualifiers from Canadian street addresses before geocoding.
/// </summary>
public static class AddressNormalizer
{
    // "123-12 Main St" → "123 Main St"
    // Matches -UNIT after the leading street number, keeps the street number.
    private static readonly Regex LeadingUnitDash =
        new(@"^(\d+)-\d+\b", RegexOptions.Compiled);

    // Strips: Apt 4 | Apt. 4 | Unit 4 | Suite 4B | #12 | # 12
    // Uses (?<!\w) instead of \b so '#' (non-word char) is also matched after whitespace.
    private static readonly Regex InlineUnitQualifier =
        new(@"(?<!\w)(Apt\.?|Unit|Suite|#)\s*[\w/-]+",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // Canadian postal code: A1A 1A1 or A1A1A1 (case-insensitive)
    private static readonly Regex CanadianPostalCode =
        new(@"\b([A-Za-z]\d[A-Za-z])\s?(\d[A-Za-z]\d)\b", RegexOptions.Compiled);

    // Multiple whitespace → single space
    private static readonly Regex MultipleSpaces =
        new(@"\s{2,}", RegexOptions.Compiled);

    // Interior double-comma artefact after inline unit strip: ", ," → ","
    private static readonly Regex DoubleComma =
        new(@",\s*,", RegexOptions.Compiled);

    // Space before comma: "Queen St W , Toronto" → "Queen St W, Toronto"
    private static readonly Regex SpaceBeforeComma =
        new(@"\s+,", RegexOptions.Compiled);

    /// <summary>
    /// Returns the address with unit qualifiers stripped, ready for Nominatim.
    /// </summary>
    public static string Normalize(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;

        var s = raw.Trim();

        // Remove leading dash-unit prefix: "123-12 Main St" → "123 Main St"
        s = LeadingUnitDash.Replace(s, "$1");

        // Remove inline unit qualifiers: "123 Main St Apt. 4B" → "123 Main St"
        s = InlineUnitQualifier.Replace(s, string.Empty);

        // Strip postal code — Nominatim handles it poorly when embedded in the query string.
        // The postal code is extracted separately and used only as a fallback key.
        s = CanadianPostalCode.Replace(s, string.Empty);

        // Clean up artefacts (interior double-commas, space-before-comma, double spaces, dangling commas)
        s = DoubleComma.Replace(s, ",");
        s = SpaceBeforeComma.Replace(s, ",");
        s = MultipleSpaces.Replace(s, " ").Trim().Trim(',').Trim();

        return s;
    }

    /// <summary>
    /// Extracts a Canadian postal code from the raw address string.
    /// Returns null if none found. Result is normalized to no-space uppercase (e.g. "V6B4Y2").
    /// </summary>
    public static string? ExtractPostalCode(string raw)
    {
        var m = CanadianPostalCode.Match(raw);
        if (!m.Success) return null;
        return (m.Groups[1].Value + m.Groups[2].Value).ToUpperInvariant();
    }
}
