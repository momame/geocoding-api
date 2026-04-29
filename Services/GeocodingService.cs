using GeocodingApi.Data;
using GeocodingApi.Models;
using Microsoft.EntityFrameworkCore;

namespace GeocodingApi.Services;

/// <summary>
/// Orchestrates the full geocoding pipeline for a single address:
///   1. Normalize raw input.
///   2. Check the persistent SQLite cache (fast path).
///   3. Deduplicate concurrent Nominatim calls for the same normalized key.
///   4. Query Nominatim; fall back to postal code on no results.
///   5. Persist successful results to SQLite.
/// </summary>
public class GeocodingService
{
    private readonly NominatimClient _nominatim;
    private readonly InFlightDeduplicator _inFlight;
    private readonly GeocodingDbContext _db;
    private readonly ILogger<GeocodingService> _logger;

    public GeocodingService(
        NominatimClient nominatim,
        InFlightDeduplicator inFlight,
        GeocodingDbContext db,
        ILogger<GeocodingService> logger)
    {
        _nominatim = nominatim;
        _inFlight  = inFlight;
        _db        = db;
        _logger    = logger;
    }

    public async Task<GeocodingResult> GeocodeAsync(string rawAddress, CancellationToken ct = default)
    {
        var normalized = AddressNormalizer.Normalize(rawAddress);
        var postalCode = AddressNormalizer.ExtractPostalCode(rawAddress);

        var partial = new GeocodingResult
        {
            OriginalAddress   = rawAddress,
            NormalizedAddress = normalized
        };

        // ── 1. Persistent cache ────────────────────────────────────────────────
        var cached = await _db.CachedGeocodes
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.CacheKey == normalized, ct);

        if (cached is not null)
        {
            _logger.LogDebug("Cache hit for: {Key}", normalized);
            return partial with
            {
                Latitude    = cached.Latitude,
                Longitude   = cached.Longitude,
                DisplayName = cached.DisplayName,
                Strategy    = "cache",
                Success     = true
            };
        }

        // ── 2. In-flight deduplication → Nominatim ────────────────────────────
        // InFlightDeduplicator ensures the factory runs exactly once per unique key
        // while a call is in progress, regardless of concurrent HTTP requests.
        var fetched = await _inFlight.GetOrFetchAsync(
            normalized,
            () => FetchFromNominatimAsync(normalized, postalCode, ct));

        if (fetched is null)
        {
            _logger.LogWarning("No result for raw='{Raw}' normalized='{Norm}'", rawAddress, normalized);
            return partial with { Strategy = "not_found", Success = false };
        }

        // ── 3. Parse coords & decode strategy tag ─────────────────────────────
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        if (!double.TryParse(fetched.Lat, System.Globalization.NumberStyles.Float, inv, out var lat) ||
            !double.TryParse(fetched.Lon, System.Globalization.NumberStyles.Float, inv, out var lon))
        {
            _logger.LogError("Non-numeric Nominatim coords: lat={L} lon={O}", fetched.Lat, fetched.Lon);
            return partial with { Strategy = "not_found", Success = false };
        }

        // FetchFromNominatimAsync prefixes "__pc__" on the DisplayName when the postal-code
        // fallback was used. This avoids needing a separate wrapper type across the
        // Lazy<Task<NominatimHit?>> deduplication boundary.
        const string pcTag = "__pc__";
        var isPostalFallback = fetched.DisplayName.StartsWith(pcTag, StringComparison.Ordinal);
        var strategy     = isPostalFallback ? "postal_code" : "normalized_address";
        var displayName  = fetched.DisplayName.Replace(pcTag, string.Empty, StringComparison.Ordinal);

        // ── 4. Persist to cache ────────────────────────────────────────────────
        await PersistAsync(normalized, lat, lon, displayName, strategy);

        return partial with
        {
            Latitude    = lat,
            Longitude   = lon,
            DisplayName = displayName,
            Strategy    = strategy,
            Success     = true
        };
    }

    // ── Private helpers ────────────────────────────────────────────────────────

    /// <summary>
    /// Issues Nominatim call(s). On a blank result, retries with the postal code.
    /// Tags the DisplayName with "__pc__" when the fallback is used so callers
    /// can detect which strategy succeeded without a separate return type.
    /// </summary>
    private async Task<NominatimHit?> FetchFromNominatimAsync(
        string normalized, string? postalCode, CancellationToken ct)
    {
        var hit = await _nominatim.SearchAsync(normalized, ct);
        if (hit is not null) return hit;

        if (!string.IsNullOrEmpty(postalCode))
        {
            _logger.LogDebug("Primary query empty; retrying with postal code: {PC}", postalCode);
            hit = await _nominatim.SearchAsync(postalCode, ct);
            if (hit is not null)
                return hit with { DisplayName = "__pc__" + hit.DisplayName };
        }

        return null;
    }

    private async Task PersistAsync(
        string cacheKey, double lat, double lon, string displayName, string strategy)
    {
        try
        {
            _db.CachedGeocodes.Add(new CachedGeocode
            {
                CacheKey    = cacheKey,
                Latitude    = lat,
                Longitude   = lon,
                DisplayName = displayName,
                Strategy    = strategy,
                CachedAt    = DateTime.UtcNow
            });
            await _db.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            // Non-fatal: a duplicate-key exception means a concurrent request already wrote
            // the same entry (race between cache check and insert). Safe to swallow.
            _logger.LogWarning(ex, "Cache write skipped (likely a concurrent duplicate) for: {Key}", cacheKey);
        }
    }
}
