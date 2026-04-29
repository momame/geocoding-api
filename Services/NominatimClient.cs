using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace GeocodingApi.Services;

/// <summary>
/// Represents a single result object from the Nominatim /search endpoint.
/// </summary>
public record NominatimHit(
    [property: JsonPropertyName("lat")] string Lat,
    [property: JsonPropertyName("lon")] string Lon,
    [property: JsonPropertyName("display_name")] string DisplayName
);

/// <summary>
/// Typed HttpClient for the Nominatim OSM geocoding API.
/// Rate limiting is delegated to NominatimRateLimiter (singleton).
/// </summary>
public class NominatimClient
{
    private readonly HttpClient _http;
    private readonly NominatimRateLimiter _limiter;
    private readonly ILogger<NominatimClient> _logger;

    public NominatimClient(HttpClient http, NominatimRateLimiter limiter, ILogger<NominatimClient> logger)
    {
        _http = http;
        _limiter = limiter;
        _logger = logger;
    }

    /// <summary>
    /// Issues a geocoding query against Nominatim, rate-limited to 1/sec.
    /// Returns null if no results or on transient failure.
    /// </summary>
    public async Task<NominatimHit?> SearchAsync(string query, CancellationToken ct = default)
    {
        return await _limiter.ExecuteAsync(async () =>
        {
            var encoded = Uri.EscapeDataString(query);
            var url = $"search?q={encoded}&countrycodes=ca&format=json&limit=1";

            _logger.LogDebug("Nominatim → {Query}", query);

            try
            {
                var results = await _http.GetFromJsonAsync<List<NominatimHit>>(url, ct);
                return results?.FirstOrDefault();
            }
            catch (OperationCanceledException)
            {
                throw; // propagate cancellation normally
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Nominatim request failed for query: {Query}", query);
                return null;
            }
        }, ct);
    }
}
