using System.Collections.Concurrent;

namespace GeocodingApi.Services;

/// <summary>
/// Singleton that ensures at most one outbound Nominatim call is in-flight per unique
/// normalized address at any point in time. Concurrent requests for the same address
/// receive the same Task and therefore share a single network call.
///
/// Lifecycle: registered as Singleton so the dictionary spans all HTTP requests.
/// The Lazy{Task} is removed from the dictionary once the call completes (success or fail),
/// so subsequent requests for the same address always hit the persistent DB cache instead.
/// </summary>
public sealed class InFlightDeduplicator
{
    private readonly ConcurrentDictionary<string, Lazy<Task<NominatimHit?>>> _pending = new();

    /// <summary>
    /// Returns the result of factory(), guaranteeing factory is called exactly once
    /// per unique key while the call is in-flight.
    /// </summary>
    public async Task<NominatimHit?> GetOrFetchAsync(
        string key,
        Func<Task<NominatimHit?>> factory)
    {
        var lazy = _pending.GetOrAdd(
            key,
            _ => new Lazy<Task<NominatimHit?>>(factory, LazyThreadSafetyMode.ExecutionAndPublication));

        try
        {
            return await lazy.Value;
        }
        finally
        {
            // Remove this specific lazy so the next request (after the task completes)
            // goes to the persistent cache, not back here.
            _pending.TryRemove(new KeyValuePair<string, Lazy<Task<NominatimHit?>>>(key, lazy));
        }
    }
}
