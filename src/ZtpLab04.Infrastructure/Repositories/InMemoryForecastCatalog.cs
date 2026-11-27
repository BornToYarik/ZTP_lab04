using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using ZtpLab04.Domain.Aggregates;
using ZtpLab04.Domain.Entities;
using ZtpLab04.Domain.Enums;
using ZtpLab04.Domain.Ports;

namespace ZtpLab04.Infrastructure.Repositories;

/// <summary>
/// Thread-safe in-memory catalog that organizes decoded <see cref="ForecastField"/> entities
/// into polymorphic <see cref="DeterministicForecast"/> and <see cref="EnsembleForecast"/> aggregates.
/// </summary>
public sealed class InMemoryForecastCatalog : IForecastCatalog
{
    private readonly IGribFieldDecoder _decoder;
    private readonly ILogger<InMemoryForecastCatalog> _logger;
    private readonly object _syncLock = new();

    private readonly Dictionary<string, NumericalWeatherForecast> _forecastsById = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, ForecastField> _fieldsById = new(StringComparer.OrdinalIgnoreCase);

    public InMemoryForecastCatalog(
        IGribFieldDecoder decoder,
        ILogger<InMemoryForecastCatalog> logger)
    {
        _decoder = decoder ?? throw new ArgumentNullException(nameof(decoder));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public int LoadDirectory(string directoryPath)
    {
        if (!Directory.Exists(directoryPath))
        {
            _logger.LogWarning("GRIB data directory '{DirectoryPath}' does not exist.", directoryPath);
            return 0;
        }

        var gribFiles = Directory.GetFiles(directoryPath, "*.grib*", SearchOption.TopDirectoryOnly)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();

        _logger.LogInformation(
            "Scanning GRIB data directory '{DirectoryPath}': found {FileCount} GRIB file(s).",
            directoryPath,
            gribFiles.Count);

        int totalLoadedFields = 0;
        foreach (string filePath in gribFiles)
        {
            var fields = LoadFile(filePath);
            totalLoadedFields += fields.Count;
        }

        _logger.LogInformation(
            "Finished indexing GRIB directory '{DirectoryPath}': {TotalFields} prognostic fields organized into {AggregateCount} forecast aggregate(s).",
            directoryPath,
            totalLoadedFields,
            _forecastsById.Count);

        return totalLoadedFields;
    }

    public IReadOnlyList<ForecastField> LoadFile(string filePath)
    {
        var decodedFields = _decoder.DecodeFileMetadata(filePath);

        lock (_syncLock)
        {
            foreach (var field in decodedFields)
            {
                _fieldsById[field.FieldId] = field;

                var category = field.IsEnsembleField
                    ? ForecastCategory.Ensemble
                    : ForecastCategory.Deterministic;

                string forecastId = BuildAggregateId(field.Model, category, field.Time.ReferenceTimeUtc);

                if (!_forecastsById.TryGetValue(forecastId, out var forecastAggregate))
                {
                    forecastAggregate = category == ForecastCategory.Ensemble
                        ? new EnsembleForecast(forecastId, field.Model, field.OriginatingCentreCode, field.Time.ReferenceTimeUtc)
                        : new DeterministicForecast(forecastId, field.Model, field.OriginatingCentreCode, field.Time.ReferenceTimeUtc);

                    _forecastsById[forecastId] = forecastAggregate;

                    _logger.LogInformation(
                        "Created new {AggregateType} aggregate '{ForecastId}' (Model={Model}, Centre={Centre}, ReferenceTime={RefTime:O}).",
                        forecastAggregate.GetType().Name,
                        forecastId,
                        field.Model,
                        field.OriginatingCentreCode,
                        field.Time.ReferenceTimeUtc);
                }

                forecastAggregate.AddField(field);
            }
        }

        return decodedFields;
    }

    public IReadOnlyList<NumericalWeatherForecast> GetAllForecasts(
        WeatherModelType? model = null,
        ForecastCategory? category = null)
    {
        lock (_syncLock)
        {
            IEnumerable<NumericalWeatherForecast> query = _forecastsById.Values;

            if (model.HasValue)
            {
                query = query.Where(f => f.Model == model.Value);
            }

            if (category.HasValue)
            {
                query = query.Where(f => f.Category == category.Value);
            }

            return query
                .OrderBy(f => f.Model)
                .ThenBy(f => f.Category)
                .ThenByDescending(f => f.ReferenceTimeUtc)
                .ToList();
        }
    }

    public NumericalWeatherForecast? GetForecastById(string forecastId)
    {
        lock (_syncLock)
        {
            return _forecastsById.GetValueOrDefault(forecastId);
        }
    }

    public IReadOnlyList<ForecastField> QueryFields(
        WeatherModelType? model = null,
        ForecastCategory? category = null,
        string? parameterShortName = null,
        string? typeOfLevel = null,
        double? levelValue = null,
        int? stepHours = null,
        int? ensembleMember = null)
    {
        var matchingForecasts = GetAllForecasts(model, category);

        return matchingForecasts
            .SelectMany(f => f.FindFields(
                parameterShortName: parameterShortName,
                typeOfLevel: typeOfLevel,
                levelValue: levelValue,
                stepHours: stepHours,
                ensembleMemberNumber: ensembleMember))
            .ToList();
    }

    public ForecastField? GetFieldById(string fieldId) =>
        _fieldsById.GetValueOrDefault(fieldId);

    private static string BuildAggregateId(WeatherModelType model, ForecastCategory category, DateTimeOffset referenceTimeUtc) =>
        $"{model.ToString().ToLowerInvariant()}_{category.ToString().ToLowerInvariant()}_{referenceTimeUtc:yyyyMMdd_HHmm}z";
}
