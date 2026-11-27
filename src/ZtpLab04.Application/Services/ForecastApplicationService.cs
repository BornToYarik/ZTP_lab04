using Microsoft.Extensions.Logging;
using ZtpLab04.Application.Dtos;
using ZtpLab04.Domain.Aggregates;
using ZtpLab04.Domain.Enums;
using ZtpLab04.Domain.Ports;
using ZtpLab04.Domain.ValueObjects;

namespace ZtpLab04.Application.Services;

/// <summary>
/// Application service interface exposing numerical weather prediction and ensemble forecast use cases.
/// </summary>
public interface IForecastApplicationService
{
    SystemDiagnosticsDto GetDiagnostics();

    IReadOnlyList<ForecastRunSummaryDto> GetForecastRuns(WeatherModelType? model = null, ForecastCategory? category = null);

    ForecastRunSummaryDto? GetForecastRunById(string forecastId);

    IReadOnlyList<ForecastFieldSummaryDto> QueryFields(
        WeatherModelType? model = null,
        ForecastCategory? category = null,
        string? parameterShortName = null,
        string? typeOfLevel = null,
        double? levelValue = null,
        int? stepHours = null,
        int? ensembleMember = null);

    ForecastFieldSummaryDto? GetFieldById(string fieldId);

    FieldGridDataResponseDto? GetFieldGridData(
        string fieldId,
        double? minLat = null,
        double? maxLat = null,
        double? minLon = null,
        double? maxLon = null,
        int maxPoints = 1000);

    PointForecastValueDto? GetNearestPointValueForField(string fieldId, double latitude, double longitude);

    IReadOnlyList<PointForecastValueDto> QueryLocationForecast(
        double latitude,
        double longitude,
        WeatherModelType? model = null,
        string? parameterShortName = null,
        int? stepHours = null,
        bool includeEnsembleMembers = false);

    IReadOnlyList<EnsembleBundleResponseDto> QueryEnsembleBundles(
        WeatherModelType? model = null,
        string? parameterShortName = null,
        string? typeOfLevel = null,
        double? levelValue = null,
        int? stepHours = null,
        double? latitude = null,
        double? longitude = null,
        double? exceedanceThreshold = null);

    IReadOnlyList<ForecastFieldSummaryDto> ImportGribFile(string filePath);
}

/// <summary>
/// Orchestrates weather forecast queries, spatial point lookups, and ensemble bundle calculations
/// while logging all operations in English.
/// </summary>
public sealed class ForecastApplicationService : IForecastApplicationService
{
    private readonly IForecastCatalog _catalog;
    private readonly IGribFieldDecoder _decoder;
    private readonly ILogger<ForecastApplicationService> _logger;

    public ForecastApplicationService(
        IForecastCatalog catalog,
        IGribFieldDecoder decoder,
        ILogger<ForecastApplicationService> logger)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _decoder = decoder ?? throw new ArgumentNullException(nameof(decoder));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public SystemDiagnosticsDto GetDiagnostics()
    {
        _logger.LogInformation("Retrieving native ecCodes runtime diagnostics and catalog statistics.");

        var nativeInfo = _decoder.GetNativeLibraryInfo();
        var forecasts = _catalog.GetAllForecasts();
        var fields = _catalog.QueryFields();

        int detCount = forecasts.Count(f => f.Category == ForecastCategory.Deterministic);
        int ensCount = forecasts.Count(f => f.Category == ForecastCategory.Ensemble);
        var models = forecasts.Select(f => f.Model.ToString()).Distinct().OrderBy(m => m).ToList();

        return new SystemDiagnosticsDto(
            NativeEcCodes: nativeInfo,
            TotalForecastAggregates: forecasts.Count,
            DeterministicForecastCount: detCount,
            EnsembleForecastCount: ensCount,
            TotalDecodedFields: fields.Count,
            LoadedModels: models,
            ServerTimeUtc: DateTimeOffset.UtcNow);
    }

    public IReadOnlyList<ForecastRunSummaryDto> GetForecastRuns(WeatherModelType? model = null, ForecastCategory? category = null)
    {
        _logger.LogInformation(
            "Querying organized forecast run aggregates (ModelFilter={Model}, CategoryFilter={Category}).",
            model?.ToString() ?? "ANY",
            category?.ToString() ?? "ANY");

        return _catalog.GetAllForecasts(model, category)
            .Select(MapToRunSummaryDto)
            .ToList();
    }

    public ForecastRunSummaryDto? GetForecastRunById(string forecastId)
    {
        _logger.LogInformation("Fetching forecast run aggregate by ID '{ForecastId}'.", forecastId);
        var forecast = _catalog.GetForecastById(forecastId);
        return forecast is null ? null : MapToRunSummaryDto(forecast);
    }

    public IReadOnlyList<ForecastFieldSummaryDto> QueryFields(
        WeatherModelType? model = null,
        ForecastCategory? category = null,
        string? parameterShortName = null,
        string? typeOfLevel = null,
        double? levelValue = null,
        int? stepHours = null,
        int? ensembleMember = null)
    {
        _logger.LogInformation(
            "Querying prognostic fields (Model={Model}, Category={Category}, Param={Param}, LevelType={LevelType}, Level={Level}, Step={Step}h, Member={Member}).",
            model?.ToString() ?? "ANY",
            category?.ToString() ?? "ANY",
            parameterShortName ?? "ANY",
            typeOfLevel ?? "ANY",
            levelValue?.ToString("0.##") ?? "ANY",
            stepHours?.ToString() ?? "ANY",
            ensembleMember?.ToString() ?? "ANY");

        var fields = _catalog.QueryFields(
            model,
            category,
            parameterShortName,
            typeOfLevel,
            levelValue,
            stepHours,
            ensembleMember);

        _logger.LogInformation("Matched {Count} prognostic fields in catalog.", fields.Count);
        return fields.Select(ForecastFieldSummaryDto.FromEntity).ToList();
    }

    public ForecastFieldSummaryDto? GetFieldById(string fieldId)
    {
        _logger.LogInformation("Looking up prognostic field metadata for FieldId='{FieldId}'.", fieldId);
        var field = _catalog.GetFieldById(fieldId);
        return field is null ? null : ForecastFieldSummaryDto.FromEntity(field);
    }

    public FieldGridDataResponseDto? GetFieldGridData(
        string fieldId,
        double? minLat = null,
        double? maxLat = null,
        double? minLon = null,
        double? maxLon = null,
        int maxPoints = 1000)
    {
        var field = _catalog.GetFieldById(fieldId);
        if (field is null)
        {
            _logger.LogWarning("Requested grid data for non-existent FieldId='{FieldId}'.", fieldId);
            return null;
        }

        int clampedMax = Math.Clamp(maxPoints, 1, 50000);
        _logger.LogInformation(
            "Decoding spatial grid data via ecCodes for FieldId='{FieldId}' (Model={Model}, Param={Param}, MaxPoints={MaxPoints}).",
            fieldId,
            field.Model,
            field.Parameter.ShortName,
            clampedMax);

        var points = _decoder.DecodeFieldGridData(field, minLat, maxLat, minLon, maxLon, clampedMax);

        return new FieldGridDataResponseDto(
            Field: ForecastFieldSummaryDto.FromEntity(field),
            FilterMinLatitude: minLat,
            FilterMaxLatitude: maxLat,
            FilterMinLongitude: minLon,
            FilterMaxLongitude: maxLon,
            MaxPointsLimit: clampedMax,
            ReturnedPointCount: points.Count,
            GridPoints: points);
    }

    public PointForecastValueDto? GetNearestPointValueForField(string fieldId, double latitude, double longitude)
    {
        var field = _catalog.GetFieldById(fieldId);
        if (field is null)
        {
            _logger.LogWarning("Nearest-point lookup failed: FieldId='{FieldId}' was not found.", fieldId);
            return null;
        }

        var target = new GeoCoordinate(latitude, longitude);
        _logger.LogInformation(
            "Executing ecCodes nearest-neighbour spatial lookup for FieldId='{FieldId}' at ({Lat}, {Lon}).",
            fieldId,
            target.Latitude,
            target.Longitude);

        var nearest = _decoder.FindNearestGridPoint(field, target);

        return new PointForecastValueDto(
            FieldId: field.FieldId,
            Model: field.Model.ToString(),
            ForecastType: field.ForecastType.ToString(),
            EnsembleMemberNumber: field.EnsembleMemberNumber,
            Parameter: field.Parameter,
            Level: field.Level,
            Time: field.Time,
            RequestedCoordinate: target,
            NearestGridPoint: nearest);
    }

    public IReadOnlyList<PointForecastValueDto> QueryLocationForecast(
        double latitude,
        double longitude,
        WeatherModelType? model = null,
        string? parameterShortName = null,
        int? stepHours = null,
        bool includeEnsembleMembers = false)
    {
        var target = new GeoCoordinate(latitude, longitude);
        var categoryFilter = includeEnsembleMembers ? (ForecastCategory?)null : ForecastCategory.Deterministic;

        _logger.LogInformation(
            "Querying location weather profile at ({Lat}, {Lon}) [Model={Model}, Param={Param}, Step={Step}, IncludeEnsemble={IncEns}].",
            target.Latitude,
            target.Longitude,
            model?.ToString() ?? "ANY",
            parameterShortName ?? "ANY",
            stepHours?.ToString() ?? "ANY",
            includeEnsembleMembers);

        var fields = _catalog.QueryFields(
            model: model,
            category: categoryFilter,
            parameterShortName: parameterShortName,
            stepHours: stepHours);

        var results = new List<PointForecastValueDto>(fields.Count);
        foreach (var field in fields)
        {
            var nearest = _decoder.FindNearestGridPoint(field, target);
            results.Add(new PointForecastValueDto(
                FieldId: field.FieldId,
                Model: field.Model.ToString(),
                ForecastType: field.ForecastType.ToString(),
                EnsembleMemberNumber: field.EnsembleMemberNumber,
                Parameter: field.Parameter,
                Level: field.Level,
                Time: field.Time,
                RequestedCoordinate: target,
                NearestGridPoint: nearest));
        }

        return results;
    }

    public IReadOnlyList<EnsembleBundleResponseDto> QueryEnsembleBundles(
        WeatherModelType? model = null,
        string? parameterShortName = null,
        string? typeOfLevel = null,
        double? levelValue = null,
        int? stepHours = null,
        double? latitude = null,
        double? longitude = null,
        double? exceedanceThreshold = null)
    {
        bool isPointQuery = latitude.HasValue && longitude.HasValue;
        GeoCoordinate? targetCoord = isPointQuery ? new GeoCoordinate(latitude!.Value, longitude!.Value) : null;

        _logger.LogInformation(
            "Computing ensemble forecast bundles (Model={Model}, Param={Param}, LevelType={LevelType}, Level={Level}, Step={Step}, Coordinate={Coord}, Threshold={Threshold}).",
            model?.ToString() ?? "ANY",
            parameterShortName ?? "ANY",
            typeOfLevel ?? "ANY",
            levelValue?.ToString("0.##") ?? "ANY",
            stepHours?.ToString() ?? "ANY",
            targetCoord is not null ? $"({targetCoord.Latitude}, {targetCoord.Longitude})" : "DomainAverage",
            exceedanceThreshold?.ToString() ?? "NONE");

        var ensembleForecasts = _catalog.GetAllForecasts(model, ForecastCategory.Ensemble)
            .OfType<EnsembleForecast>()
            .ToList();

        var responses = new List<EnsembleBundleResponseDto>();

        foreach (var ensemble in ensembleForecasts)
        {
            var matchingFields = ensemble.FindFields(
                parameterShortName: parameterShortName,
                typeOfLevel: typeOfLevel,
                levelValue: levelValue,
                stepHours: stepHours);

            var groupedBySlot = matchingFields
                .GroupBy(f => f.GetLogicalSlotKey(), StringComparer.OrdinalIgnoreCase);

            foreach (var slotGroup in groupedBySlot)
            {
                var orderedMembers = slotGroup
                    .OrderBy(f => f.EnsembleMemberNumber ?? 0)
                    .ToList();

                if (orderedMembers.Count == 0)
                {
                    continue;
                }

                var representative = orderedMembers[0];
                GeoCoordinate? matchedGridCoord = null;
                var memberValues = new List<EnsembleMemberValue>(orderedMembers.Count);

                foreach (var memberField in orderedMembers)
                {
                    double scalarValue;
                    if (targetCoord is not null)
                    {
                        var nearest = _decoder.FindNearestGridPoint(memberField, targetCoord);
                        scalarValue = nearest.Value;
                        matchedGridCoord ??= nearest.Coordinate;
                    }
                    else
                    {
                        scalarValue = memberField.AverageValue;
                    }

                    int memberNo = memberField.EnsembleMemberNumber ?? 0;
                    bool isControl = memberField.ForecastType == ForecastType.EnsembleControl || memberNo == 0;

                    memberValues.Add(new EnsembleMemberValue(
                        MemberNumber: memberNo,
                        IsControlForecast: isControl,
                        FieldId: memberField.FieldId,
                        Value: Math.Round(scalarValue, 4)));
                }

                var stats = EnsembleForecast.ComputeStatistics(
                    representative,
                    memberValues,
                    exceedanceThreshold);

                responses.Add(new EnsembleBundleResponseDto(
                    ForecastId: ensemble.ForecastId,
                    Model: ensemble.Model.ToString(),
                    ReferenceTimeUtc: ensemble.ReferenceTimeUtc,
                    EvaluationMode: targetCoord is not null ? "NearestGridPoint" : "FieldSpatialAverage",
                    RequestedCoordinate: targetCoord,
                    MatchedGridCoordinate: matchedGridCoord,
                    Statistics: stats));
            }
        }

        _logger.LogInformation("Computed {BundleCount} ensemble forecast bundle(s).", responses.Count);
        return responses;
    }

    public IReadOnlyList<ForecastFieldSummaryDto> ImportGribFile(string filePath)
    {
        _logger.LogInformation("Importing GRIB file '{FilePath}' into forecast catalog.", filePath);
        var loadedFields = _catalog.LoadFile(filePath);
        return loadedFields.Select(ForecastFieldSummaryDto.FromEntity).ToList();
    }

    private static ForecastRunSummaryDto MapToRunSummaryDto(NumericalWeatherForecast forecast)
    {
        int? memberCount = forecast is EnsembleForecast ens ? ens.MemberCount : null;

        return new ForecastRunSummaryDto(
            ForecastId: forecast.ForecastId,
            Model: forecast.Model.ToString(),
            OriginatingCentreCode: forecast.OriginatingCentreCode,
            Category: forecast.Category.ToString(),
            ReferenceTimeUtc: forecast.ReferenceTimeUtc,
            TotalFields: forecast.Fields.Count,
            EnsembleMemberCount: memberCount,
            AvailableParameters: forecast.GetAvailableParameters(),
            AvailableLevels: forecast.GetAvailableLevels(),
            AvailableStepsHours: forecast.GetAvailableStepsHours());
    }
}
