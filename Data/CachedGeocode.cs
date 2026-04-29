namespace GeocodingApi.Data;

public class CachedGeocode
{
    public int Id { get; set; }

    /// <summary>
    /// Cache key = normalized address (see README for decision rationale).
    /// </summary>
    public string CacheKey { get; set; } = string.Empty;

    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>Which Nominatim strategy produced this result.</summary>
    public string Strategy { get; set; } = string.Empty;

    public DateTime CachedAt { get; set; } = DateTime.UtcNow;
}
