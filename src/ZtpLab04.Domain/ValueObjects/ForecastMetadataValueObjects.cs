namespace ZtpLab04.Domain.ValueObjects;

/// <summary>
/// Immutable value object describing the horizontal coordinate grid geometry of a GRIB prognostic field.
/// </summary>
public sealed record GridDefinition(
    string GridType,
    int PointsAlongParallel,
    int PointsAlongMeridian,
    int TotalPoints,
    GeoCoordinate FirstPoint,
    GeoCoordinate LastPoint,
    double LatitudeIncrementDegrees,
    double LongitudeIncrementDegrees);

/// <summary>
/// Immutable value object describing the vertical atmospheric coordinate level of a prognostic field.
/// </summary>
public sealed record VerticalLevel(
    string TypeOfLevel,
    double LevelValue)
{
    /// <summary>
    /// Human-readable description of the vertical level (e.g., "heightAboveGround: 2", "isobaricInhPa: 850").
    /// </summary>
    public string DisplayName => $"{TypeOfLevel} ({LevelValue:0.##})";
}

/// <summary>
/// Immutable value object representing a meteorological variable decoded from a GRIB message.
/// </summary>
public sealed record MeteorologicalParameter(
    long ParameterId,
    string ShortName,
    string Name,
    string Units);

/// <summary>
/// Immutable value object representing the temporal reference, forecast step, and valid timestamp of a prognostic field.
/// </summary>
public sealed record ForecastTimeMetadata(
    DateTimeOffset ReferenceTimeUtc,
    int StepHours,
    string StepRange,
    DateTimeOffset ValidTimeUtc);

/// <summary>
/// Immutable value object representing a decoded scalar forecast value at a specific geographic coordinate.
/// </summary>
public sealed record GridPointValue(
    int PointIndex,
    GeoCoordinate Coordinate,
    double Value,
    double? DistanceKm = null);
