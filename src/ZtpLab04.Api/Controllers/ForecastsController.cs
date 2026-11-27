using Microsoft.AspNetCore.Mvc;
using ZtpLab04.Application.Dtos;
using ZtpLab04.Application.Services;
using ZtpLab04.Domain.Enums;

namespace ZtpLab04.Api.Controllers;

/// <summary>
/// REST API controller for querying organized Numerical Weather Forecast runs (Deterministic and Ensemble aggregates)
/// and multi-field location weather profiles across GFS and ECMWF IFS models.
/// </summary>
[ApiController]
[Route("api/forecasts")]
[Produces("application/json")]
public sealed class ForecastsController : ControllerBase
{
    private readonly IForecastApplicationService _forecastService;

    public ForecastsController(IForecastApplicationService forecastService)
    {
        _forecastService = forecastService;
    }

    /// <summary>
    /// Lists all organized NumericalWeatherForecast aggregates (GFS &amp; ECMWF IFS, Deterministic &amp; Ensemble).
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<ForecastRunSummaryDto>), StatusCodes.Status200OK)]
    public ActionResult<IReadOnlyList<ForecastRunSummaryDto>> GetForecastRuns(
        [FromQuery] WeatherModelType? model = null,
        [FromQuery] ForecastCategory? category = null)
    {
        return Ok(_forecastService.GetForecastRuns(model, category));
    }

    /// <summary>
    /// Returns a specific NumericalWeatherForecast aggregate by its unique ForecastId.
    /// </summary>
    [HttpGet("{forecastId}")]
    [ProducesResponseType(typeof(ForecastRunSummaryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<ForecastRunSummaryDto> GetForecastRunById([FromRoute] string forecastId)
    {
        var run = _forecastService.GetForecastRunById(forecastId);
        return run is null
            ? NotFound(new { error = $"Forecast aggregate '{forecastId}' was not found." })
            : Ok(run);
    }

    /// <summary>
    /// Queries prognostic values at the nearest grid point to the specified geographic coordinate (latitude, longitude)
    /// across available GFS and ECMWF IFS fields.
    /// </summary>
    [HttpGet("point")]
    [ProducesResponseType(typeof(IReadOnlyList<PointForecastValueDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public ActionResult<IReadOnlyList<PointForecastValueDto>> QueryPointForecast(
        [FromQuery] double latitude = 52.2297,
        [FromQuery] double longitude = 21.0122,
        [FromQuery] WeatherModelType? model = null,
        [FromQuery] string? shortName = null,
        [FromQuery] int? stepHours = null,
        [FromQuery] bool includeEnsembleMembers = false)
    {
        if (latitude is < -90 or > 90)
        {
            return BadRequest(new { error = "Latitude must be between -90 and 90 degrees." });
        }

        var results = _forecastService.QueryLocationForecast(
            latitude,
            longitude,
            model,
            shortName,
            stepHours,
            includeEnsembleMembers);

        return Ok(results);
    }
}
