using ZtpLab04.Domain.Aggregates;
using ZtpLab04.Domain.Entities;
using ZtpLab04.Domain.Enums;
using ZtpLab04.Domain.Ports;
using ZtpLab04.Domain.ValueObjects;

namespace ZtpLab04.Application.Dtos;

/// <summary>
/// Diagnostic summary of the compiled native ecCodes engine and currently indexed weather forecasts.
/// </summary>
public sealed record SystemDiagnosticsDto(
    NativeEcCodesInfo NativeEcCodes,
    int TotalForecastAggregates,
    int DeterministicForecastCount,
    int EnsembleForecastCount,
    int TotalDecodedFields,
    IReadOnlyList<string> LoadedModels,
    DateTimeOffset ServerTimeUtc);

/// <summary>
/// Summary DTO of an organized numerical weather forecast run (Deterministic or Ensemble aggregate).
/// </summary>
public sealed record ForecastRunSummaryDto(
    string ForecastId,
    string Model,
    string OriginatingCentreCode,
    string Category,
    DateTimeOffset ReferenceTimeUtc,
    int TotalFields,
    int? EnsembleMemberCount,
    IReadOnlyList<MeteorologicalParameter> AvailableParameters,
    IReadOnlyList<VerticalLevel> AvailableLevels,
    IReadOnlyList<int> AvailableStepsHours);

/// <summary>
/// Summary DTO of a single decoded GRIB prognostic field.
/// </summary>
public sealed record ForecastFieldSummaryDto(
    string FieldId,
    string SourceFileName,
    int MessageIndex,
    string Model,
    long OriginatingCentreId,
    string OriginatingCentreCode,
    int GribEdition,
    string PackingType,
    string ForecastType,
    bool IsEnsembleField,
    int? EnsembleMemberNumber,
    int? TotalEnsembleMembers,
    MeteorologicalParameter Parameter,
    VerticalLevel Level,
    ForecastTimeMetadata Time,
    GridDefinition Grid,
    double MinValue,
    double MaxValue,
    double AverageValue,
    int ValidPointCount)
{
    public static ForecastFieldSummaryDto FromEntity(ForecastField field) =>
        new(
            FieldId: field.FieldId,
            SourceFileName: field.SourceFileName,
            MessageIndex: field.MessageIndex,
            Model: field.Model.ToString(),
            OriginatingCentreId: field.OriginatingCentreId,
            OriginatingCentreCode: field.OriginatingCentreCode,
            GribEdition: field.GribEdition,
            PackingType: field.PackingType,
            ForecastType: field.ForecastType.ToString(),
            IsEnsembleField: field.IsEnsembleField,
            EnsembleMemberNumber: field.EnsembleMemberNumber,
            TotalEnsembleMembers: field.TotalEnsembleMembers,
            Parameter: field.Parameter,
            Level: field.Level,
            Time: field.Time,
            Grid: field.Grid,
            MinValue: Math.Round(field.MinValue, 4),
            MaxValue: Math.Round(field.MaxValue, 4),
            AverageValue: Math.Round(field.AverageValue, 4),
            ValidPointCount: field.ValidPointCount);
}

/// <summary>
/// DTO encapsulating decoded spatial grid values for a specific prognostic field.
/// </summary>
public sealed record FieldGridDataResponseDto(
    ForecastFieldSummaryDto Field,
    double? FilterMinLatitude,
    double? FilterMaxLatitude,
    double? FilterMinLongitude,
    double? FilterMaxLongitude,
    int MaxPointsLimit,
    int ReturnedPointCount,
    IReadOnlyList<GridPointValue> GridPoints);

/// <summary>
/// DTO representing a prognostic field value at the nearest grid point to a requested geographic coordinate.
/// </summary>
public sealed record PointForecastValueDto(
    string FieldId,
    string Model,
    string ForecastType,
    int? EnsembleMemberNumber,
    MeteorologicalParameter Parameter,
    VerticalLevel Level,
    ForecastTimeMetadata Time,
    GeoCoordinate RequestedCoordinate,
    GridPointValue NearestGridPoint);

/// <summary>
/// DTO representing an ensemble forecast bundle (prognoza wiązkowa) and its probabilistic statistics.
/// </summary>
public sealed record EnsembleBundleResponseDto(
    string ForecastId,
    string Model,
    DateTimeOffset ReferenceTimeUtc,
    string EvaluationMode,
    GeoCoordinate? RequestedCoordinate,
    GeoCoordinate? MatchedGridCoordinate,
    EnsembleBundleStatistics Statistics);

/// <summary>
/// Structured process log entry recorded in English for auditing and debugging.
/// </summary>
public sealed record ProcessLogEntryDto(
    DateTimeOffset TimestampUtc,
    string Level,
    string Category,
    string Message);
