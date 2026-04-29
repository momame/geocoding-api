namespace GeocodingApi.Models;

public class GeocodingRequest
{
    /// <summary>List of raw Canadian street addresses to geocode.</summary>
    public List<string> Addresses { get; set; } = new();
}

public class GeocodingResponse
{
    public List<GeocodingResult> Results { get; set; } = new();
}

public record GeocodingResult
{
    /// <summary>The address as originally submitted by the caller.</summary>
    public string OriginalAddress { get; set; } = string.Empty;

    /// <summary>The address after normalization (unit qualifiers stripped).</summary>
    public string NormalizedAddress { get; set; } = string.Empty;

    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string? DisplayName { get; set; }

    /// <summary>
    /// Which strategy produced this result:
    ///   "cache"              – returned from persistent SQLite cache
    ///   "normalized_address" – Nominatim matched the normalized address
    ///   "postal_code"        – normalized address failed; matched via extracted postal code
    ///   "not_found"          – neither strategy returned a result
    /// </summary>
    public string Strategy { get; set; } = string.Empty;

    public bool Success { get; set; }
}
