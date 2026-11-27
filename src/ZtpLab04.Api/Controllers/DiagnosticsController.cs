using Microsoft.AspNetCore.Mvc;
using ZtpLab04.Application.Dtos;
using ZtpLab04.Application.Logging;
using ZtpLab04.Application.Services;

namespace ZtpLab04.Api.Controllers;

/// <summary>
/// Exposes runtime diagnostics for the compiled native ecCodes library and application process logs.
/// </summary>
[ApiController]
[Route("api/diagnostics")]
[Produces("application/json")]
public sealed class DiagnosticsController : ControllerBase
{
    private readonly IForecastApplicationService _forecastService;
    private readonly IProcessLogSink _logSink;

    public DiagnosticsController(
        IForecastApplicationService forecastService,
        IProcessLogSink logSink)
    {
        _forecastService = forecastService;
        _logSink = logSink;
    }

    /// <summary>
    /// Returns native ecCodes library version, paths, and forecast catalog statistics.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(SystemDiagnosticsDto), StatusCodes.Status200OK)]
    public ActionResult<SystemDiagnosticsDto> GetDiagnostics()
    {
        return Ok(_forecastService.GetDiagnostics());
    }

    /// <summary>
    /// Returns recent structured English execution log entries recorded during GRIB decoding and API queries.
    /// </summary>
    [HttpGet("logs")]
    [ProducesResponseType(typeof(IReadOnlyList<ProcessLogEntryDto>), StatusCodes.Status200OK)]
    public ActionResult<IReadOnlyList<ProcessLogEntryDto>> GetProcessLogs([FromQuery] int limit = 200)
    {
        return Ok(_logSink.GetEntries(limit));
    }
}
