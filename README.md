# Forward Geocoding API

ASP.NET Core 8 Web API that geocodes Canadian street addresses using the [Nominatim OSM API](https://nominatim.org/release-docs/latest/api/Search/).

---

## How to Run Locally

**Prerequisites:** .NET 8 SDK

**Option A — Git clone:**
```bash
git clone https://github.com/momame/geocoding-api.git
cd geocoding-api
dotnet restore
dotnet run
```

**Option B — Download ZIP:**
```bash
# Extract geocoding-api-main.zip, then:
cd geocoding-api-main
dotnet restore
dotnet run
```

Swagger UI opens at `http://localhost:5000` (or the port shown in the terminal).

**POST** `http://localhost:5000/api/geocode`

```json
{
  "addresses": [
    "123-12 Main St, Vancouver, BC V6B 4Y2",
    "456 King St W, Unit 8, Toronto, ON M5V 1M1",
    "789 Robson St #302, Vancouver, BC V6Z 3G4"
  ]
}
```

---

## Address Normalization Approach

Before querying Nominatim, raw addresses are cleaned by `AddressNormalizer.Normalize()`:

| Pattern stripped | Example |
|---|---|
| Leading dash-unit prefix | `123-12 Main St` → `123 Main St` |
| `Apt` / `Apt.` | `123 Main St Apt. 4` → `123 Main St` |
| `Unit` | `123 Main St Unit 5` → `123 Main St` |
| `Suite` | `123 Main St Suite 200` → `123 Main St` |
| `#` | `123 Main St #302` → `123 Main St` |

The postal code is also stripped from the query sent to Nominatim (it is extracted separately and used only as a fallback key — embedding it in the query string causes Nominatim to return empty results).

**Known limitations:**
- Does not handle multi-word unit descriptors like `"Building A"` or `"Floor 3"`.
- The leading-dash pattern handles the format `streetno-unit Street` (e.g. `123-12 Main St`), stripping the unit suffix. Addresses where the unit appears as a standalone prefix before the street number may not strip correctly.
- Normalization is purely syntactic — it cannot detect when removing a qualifier produces an ambiguous or incorrect address.

---

## Cache Key Decision

**Cache key = normalized address (not raw input)**

**Rationale:**  
The primary goal of caching is to avoid re-querying Nominatim for the same *physical location*. Two raw inputs like `"123-12 Main St, Vancouver BC"` and `"123 Main St, Vancouver BC"` refer to the same street address after normalization. Using the normalized form as the key means both inputs share a single cache entry and a single Nominatim call.

**Trade-off accepted:**  
If the normalization regex ever strips too aggressively (producing an incorrect address), the wrong result would be cached. This is mitigated by keeping the normalization rules narrow and explicit, with known-limitation documentation above.

---

## Fallback Strategy

If Nominatim returns no results for the normalized address, the service attempts to extract a Canadian postal code from the *original* raw input (regex: `[A-Z]\d[A-Z] \d[A-Z]\d`). If found, a second Nominatim query is issued with the postal code alone.

The `Strategy` field in the response indicates which path produced the result:

| Value | Meaning |
|---|---|
| `cache` | Returned from the persistent SQLite cache |
| `normalized_address` | Nominatim matched the full normalized address |
| `postal_code` | Nominatim matched only the extracted postal code |
| `not_found` | Neither strategy produced a result |

---

## In-Flight Deduplication

`InFlightDeduplicator` (singleton) holds a `ConcurrentDictionary<string, Lazy<Task<NominatimHit?>>>`. When multiple concurrent requests arrive for the same normalized address:

1. The first caller creates a `Lazy<Task<>>` via `GetOrAdd`.
2. All subsequent callers receive the same `Lazy<>` and `await` the same `Task`.
3. Only one HTTP call goes to Nominatim.
4. Once the task completes (success or failure), the entry is removed so future requests use the persistent cache instead.

---

## Rate Limiting

`NominatimRateLimiter` (singleton) uses a `SemaphoreSlim(1,1)` to serialize all outbound Nominatim requests. Before each call it checks how long ago the last call was made; if less than 1 second has elapsed it awaits the remainder. This guarantees compliance with Nominatim's 1 request/second policy even under concurrent load.

---

## Production Considerations

- **Logging:** Structured logging via `ILogger<T>` throughout. Set `GeocodingApi` log level to `Debug` in development to see per-address trace output.
- **Configuration:** `appsettings.json` exposes `Nominatim:UserAgent` and `Nominatim:TimeoutSeconds`. The `UserAgent` is set to the project repository URL per Nominatim's usage policy; update it to include a contact email for production deployments.
- **Transient failures:** `NominatimClient.SearchAsync` catches all non-cancellation exceptions, logs a warning, and returns `null`. The geocoding service then returns `strategy: "not_found"` — callers should retry at the application level if needed.
- **Persistent store:** SQLite with `EnsureCreated()` is sufficient for a single-instance service. For horizontal scaling, replace with PostgreSQL and add a `UNIQUE` index on `CacheKey`.
- **Health / observability:** Consider adding `/health` (Microsoft.Extensions.Diagnostics.HealthChecks) and an Application Insights or OpenTelemetry exporter for production.
