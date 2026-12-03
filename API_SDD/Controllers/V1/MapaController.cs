using System.Globalization;
using ApiSDD.Services.NoSql;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ApiSDD.Controllers.V1;

/// <summary>
/// Elementos georreferenciados para visualización en mapa interactivo (EP-RP-10).
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/mapa")]
public sealed class MapaController : ControllerBase
{
    private readonly ITransportCatalogService _catalog;

    public MapaController(ITransportCatalogService catalog)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    }

    // GET /api/v1/mapa/elementos (EP-RP-10)
    [HttpGet("elementos")]
    [AllowAnonymous]
    [EnableRateLimiting("Global")]
    public async Task<IActionResult> GetElementos(
        [FromQuery] double? minLat = null,
        [FromQuery] double? minLng = null,
        [FromQuery] double? maxLat = null,
        [FromQuery] double? maxLng = null,
        [FromQuery] string? bbox = null,
        [FromQuery] bool? incluirParadas = null,
        [FromQuery] bool? incluirDestinos = null,
        [FromQuery] string? categoriaDestino = null,
        [FromQuery] double? lat = null,
        [FromQuery] double? lon = null,
        [FromQuery] double radioKm = 25.0,
        [FromQuery] string? tipo = null,
        CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(bbox)
            && !minLat.HasValue && !minLng.HasValue && !maxLat.HasValue && !maxLng.HasValue)
        {
            var parts = bbox.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 4
                || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var bMinLng)
                || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var bMinLat)
                || !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var bMaxLng)
                || !double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var bMaxLat))
            {
                return BadRequest(new { error = "Formato de bbox inválido. Use minLng,minLat,maxLng,maxLat.", status = 400 });
            }

            minLng = bMinLng;
            minLat = bMinLat;
            maxLng = bMaxLng;
            maxLat = bMaxLat;
        }

        var result = await _catalog.GetElementosMapaAsync(
            minLat, minLng, maxLat, maxLng, incluirParadas, incluirDestinos, categoriaDestino,
            lat, lon, radioKm, tipo, cancellationToken)
            .ConfigureAwait(false);
        Response.Headers.Append("Cache-Control", "public, max-age=120");
        return Ok(result);
    }
}
