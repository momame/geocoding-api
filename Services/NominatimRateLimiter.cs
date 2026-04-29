namespace GeocodingApi.Services;

/// <summary>
/// Singleton gate that enforces Nominatim's 1 request-per-second usage policy.
/// All outbound calls must pass through ExecuteAsync to be serialized and throttled.
/// </summary>
public sealed class NominatimRateLimiter
{
    // Only one caller holds this at a time, guaranteeing serial execution
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTime _lastCallUtc = DateTime.MinValue;

    public async Task<T> ExecuteAsync<T>(Func<Task<T>> work, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            // If less than 1 second has elapsed since the last call, wait the remainder
            var elapsed = DateTime.UtcNow - _lastCallUtc;
            var remaining = TimeSpan.FromSeconds(1) - elapsed;
            if (remaining > TimeSpan.Zero)
                await Task.Delay(remaining, ct);

            _lastCallUtc = DateTime.UtcNow;
            return await work();
        }
        finally
        {
            _gate.Release();
        }
    }
}
