using GeocodingApi.Models;
using GeocodingApi.Services;
using Microsoft.AspNetCore.Mvc;

namespace GeocodingApi.Controllers;

[ApiController]
[Route("api/geocode")]
[Produces("application/json")]
public class GeocodingController : ControllerBase
{
    private readonly GeocodingService _service;
    private readonly ILogger<GeocodingController> _logger;

    public GeocodingController(GeocodingService service, ILogger<GeocodingController> logger)
    {
        _service = service;
        _logger  = logger;
    }

    /// <summary>
    /// Geocodes a batch of Canadian street addresses.
    /// Each result is reliably mapped back to its source via OriginalAddress and NormalizedAddress.
    /// </summary>
    /// <remarks>
    /// Strategies returned per result:
    /// - cache              : returned from the persistent SQLite cache
    /// - normalized_address : Nominatim matched the normalized address
    /// - postal_code        : normalized address failed; matched via extracted postal code
    /// - not_found          : neither strategy produced a result
    /// </remarks>
    [HttpPost]
    [ProducesResponseType(typeof(GeocodingResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Geocode(
        [FromBody] GeocodingRequest request,
        CancellationToken ct)
    {
        if (request?.Addresses is null || request.Addresses.Count == 0)
            return BadRequest(new { error = "At least one address is required." });

        _logger.LogInformation("Geocoding {Count} addresses", request.Addresses.Count);

        // Fan out to concurrent geocoding tasks.
        // In-flight deduplication inside GeocodingService ensures duplicate addresses
        // within or across requests still trigger only one outbound Nominatim call.
        var tasks   = request.Addresses.Select(a => _service.GeocodeAsync(a, ct));
        var results = await Task.WhenAll(tasks);

        return Ok(new GeocodingResponse { Results = results.ToList() });
    }
}
