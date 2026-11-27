using Microsoft.AspNetCore.Mvc;
using ZtpLab04.Application.Dtos;
using ZtpLab04.Application.Services;
using ZtpLab04.Domain.Enums;

namespace ZtpLab04.Api.Controllers;

/// <summary>
/// REST API controller enabling inspection and spatial reading of individual GRIB prognostic fields
/// from NOAA GFS and ECMWF IFS models via the compiled ecCodes library (Grade 3.0 requirement).
/// </summary>
[ApiController]
[Route("api/fields")]
[Produces("application/json")]
public sealed class FieldsController : ControllerBase
{
    private readonly IForecastApplicationService _forecastService;

    public FieldsController(IForecastApplicationService forecastService)
    {
        _forecastService = forecastService;
    }

    /// <summary>
    /// Lists and filters decoded prognostic fields by model (Gfs, EcmwfIfs), category (Deterministic, Ensemble),
    /// parameter shortName (e.g. 2t, msl, prmsl, 10u, 10v, tp), vertical level, forecast step, or ensemble member.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<ForecastFieldSummaryDto>), StatusCodes.Status200OK)]
    public ActionResult<IReadOnlyList<ForecastFieldSummaryDto>> GetFields(
        [FromQuery] WeatherModelType? model = null,
        [FromQuery] ForecastCategory? category = null,
        [FromQuery] string? shortName = null,
        [FromQuery] string? typeOfLevel = null,
        [FromQuery] double? level = null,
        [FromQuery] int? stepHours = null,
        [FromQuery] int? ensembleMember = null)
    {
        var fields = _forecastService.QueryFields(
            model,
            category,
            shortName,
            typeOfLevel,
            level,
            stepHours,
            ensembleMember);

        return Ok(fields);
    }

    /// <summary>
    /// Returns metadata and summary statistics for a single prognostic field by its FieldId.
    /// </summary>
    [HttpGet("{fieldId}")]
    [ProducesResponseType(typeof(ForecastFieldSummaryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<ForecastFieldSummaryDto> GetFieldById([FromRoute] string fieldId)
    {
        var field = _forecastService.GetFieldById(fieldId);
        return field is null
            ? NotFound(new { error = $"Prognostic field '{fieldId}' was not found." })
            : Ok(field);
    }

    /// <summary>
    /// Reads decoded spatial grid points (latitude, longitude, value) of a specific prognostic field using ecCodes.
    /// Supports optional geographic bounding box filtering (minLat, maxLat, minLon, maxLon) and point count limit.
    /// </summary>
    [HttpGet("{fieldId}/grid")]
    [ProducesResponseType(typeof(FieldGridDataResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<FieldGridDataResponseDto> GetFieldGridData(
        [FromRoute] string fieldId,
        [FromQuery] double? minLat = null,
        [FromQuery] double? maxLat = null,
        [FromQuery] double? minLon = null,
        [FromQuery] double? maxLon = null,
        [FromQuery] int maxPoints = 500)
    {
        var gridData = _forecastService.GetFieldGridData(fieldId, minLat, maxLat, minLon, maxLon, maxPoints);
        return gridData is null
            ? NotFound(new { error = $"Prognostic field '{fieldId}' was not found." })
            : Ok(gridData);
    }

    /// <summary>
    /// Finds the nearest grid point and its forecast value for a target (latitude, longitude) coordinate
    /// within a specific prognostic field using ecCodes native nearest-neighbour search.
    /// </summary>
    [HttpGet("{fieldId}/nearest")]
    [ProducesResponseType(typeof(PointForecastValueDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<PointForecastValueDto> GetNearestPoint(
        [FromRoute] string fieldId,
        [FromQuery] double latitude = 52.2297,
        [FromQuery] double longitude = 21.0122)
    {
        if (latitude is < -90 or > 90)
        {
            return BadRequest(new { error = "Latitude must be between -90 and 90 degrees." });
        }

        var result = _forecastService.GetNearestPointValueForField(fieldId, latitude, longitude);
        return result is null
            ? NotFound(new { error = $"Prognostic field '{fieldId}' was not found." })
            : Ok(result);
    }
}
