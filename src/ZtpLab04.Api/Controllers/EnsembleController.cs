using Microsoft.AspNetCore.Mvc;
using ZtpLab04.Application.Dtos;
using ZtpLab04.Application.Services;
using ZtpLab04.Domain.Enums;

namespace ZtpLab04.Api.Controllers;

/// <summary>
/// REST API controller for Ensemble Weather Forecasts (prognozy wiązkowe — Grade +0.5 requirement).
/// Aggregates control and perturbed ensemble members (NOAA GEFS and ECMWF IFS enfo) to compute
/// ensemble mean, standard deviation (spread), quantiles (P10, P50, P90), and exceedance probabilities.
/// </summary>
[ApiController]
[Route("api/ensemble")]
[Produces("application/json")]
public sealed class EnsembleController : ControllerBase
{
    private readonly IForecastApplicationService _forecastService;

    public EnsembleController(IForecastApplicationService forecastService)
    {
        _forecastService = forecastService;
    }

    /// <summary>
    /// Computes probabilistic ensemble forecast bundles across all ensemble members.
    /// If latitude and longitude are provided, statistics are computed at the nearest grid point to that location;
    /// otherwise, statistics are computed over the field spatial averages.
    /// </summary>
    [HttpGet("bundles")]
    [ProducesResponseType(typeof(IReadOnlyList<EnsembleBundleResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public ActionResult<IReadOnlyList<EnsembleBundleResponseDto>> GetEnsembleBundles(
        [FromQuery] WeatherModelType? model = null,
        [FromQuery] string? shortName = null,
        [FromQuery] string? typeOfLevel = null,
        [FromQuery] double? level = null,
        [FromQuery] int? stepHours = null,
        [FromQuery] double? latitude = null,
        [FromQuery] double? longitude = null,
        [FromQuery] double? threshold = null)
    {
        if (latitude.HasValue != longitude.HasValue)
        {
            return BadRequest(new { error = "Both latitude and longitude must be provided together for a spatial point ensemble query." });
        }

        if (latitude.HasValue && latitude.Value is < -90 or > 90)
        {
            return BadRequest(new { error = "Latitude must be between -90 and 90 degrees." });
        }

        var bundles = _forecastService.QueryEnsembleBundles(
            model,
            shortName,
            typeOfLevel,
            level,
            stepHours,
            latitude,
            longitude,
            threshold);

        return Ok(bundles);
    }
}
