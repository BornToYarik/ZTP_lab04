using ZtpLab04.Domain.Entities;
using ZtpLab04.Domain.Enums;
using ZtpLab04.Domain.ValueObjects;

namespace ZtpLab04.Domain.Aggregates;

/// <summary>
/// Abstract base aggregate root organizing a numerical weather prediction (NWP) forecast run
/// produced by a specific model (GFS or ECMWF IFS) at a specific reference analysis time.
/// Demonstrates Open-Closed Principle (OCP) and Liskov Substitution Principle (LSP).
/// </summary>
public abstract class NumericalWeatherForecast
{
    private readonly List<ForecastField> _fields = [];

    public string ForecastId { get; }
    public WeatherModelType Model { get; }
    public string OriginatingCentreCode { get; }
    public DateTimeOffset ReferenceTimeUtc { get; }
    public abstract ForecastCategory Category { get; }

    public IReadOnlyList<ForecastField> Fields => _fields;

    protected NumericalWeatherForecast(
        string forecastId,
        WeatherModelType model,
        string originatingCentreCode,
        DateTimeOffset referenceTimeUtc)
    {
        if (string.IsNullOrWhiteSpace(forecastId))
            throw new ArgumentException("ForecastId cannot be empty.", nameof(forecastId));

        ForecastId = forecastId;
        Model = model;
        OriginatingCentreCode = originatingCentreCode;
        ReferenceTimeUtc = referenceTimeUtc;
    }

    /// <summary>
    /// Adds a decoded prognostic field to this forecast aggregate after validating model and category invariants.
    /// </summary>
    public void AddField(ForecastField field)
    {
        ArgumentNullException.ThrowIfNull(field);
        ValidateFieldCompatibility(field);

        _fields.Add(field);
        OnFieldAdded(field);
    }

    /// <summary>
    /// Returns all unique meteorological parameters available in this forecast run.
    /// </summary>
    public IReadOnlyList<MeteorologicalParameter> GetAvailableParameters() =>
        _fields
            .Select(f => f.Parameter)
            .DistinctBy(p => p.ShortName, StringComparer.OrdinalIgnoreCase)
            .OrderBy(p => p.ShortName, StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>
    /// Returns all unique vertical levels available in this forecast run.
    /// </summary>
    public IReadOnlyList<VerticalLevel> GetAvailableLevels() =>
        _fields
            .Select(f => f.Level)
            .Distinct()
            .OrderBy(l => l.TypeOfLevel, StringComparer.OrdinalIgnoreCase)
            .ThenBy(l => l.LevelValue)
            .ToList();

    /// <summary>
    /// Returns all sorted forecast steps (in hours from reference time) available in this forecast run.
    /// </summary>
    public IReadOnlyList<int> GetAvailableStepsHours() =>
        _fields
            .Select(f => f.Time.StepHours)
            .Distinct()
            .OrderBy(s => s)
            .ToList();

    /// <summary>
    /// Filters prognostic fields within this forecast aggregate by optional criteria.
    /// </summary>
    public IReadOnlyList<ForecastField> FindFields(
        string? parameterShortName = null,
        string? typeOfLevel = null,
        double? levelValue = null,
        int? stepHours = null,
        int? ensembleMemberNumber = null)
    {
        IEnumerable<ForecastField> query = _fields;

        if (!string.IsNullOrWhiteSpace(parameterShortName))
        {
            query = query.Where(f => string.Equals(f.Parameter.ShortName, parameterShortName, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(typeOfLevel))
        {
            query = query.Where(f => string.Equals(f.Level.TypeOfLevel, typeOfLevel, StringComparison.OrdinalIgnoreCase));
        }

        if (levelValue.HasValue)
        {
            query = query.Where(f => Math.Abs(f.Level.LevelValue - levelValue.Value) < 1e-4);
        }

        if (stepHours.HasValue)
        {
            query = query.Where(f => f.Time.StepHours == stepHours.Value);
        }

        if (ensembleMemberNumber.HasValue)
        {
            query = query.Where(f => f.EnsembleMemberNumber == ensembleMemberNumber.Value);
        }

        return query
            .OrderBy(f => f.Time.StepHours)
            .ThenBy(f => f.Parameter.ShortName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(f => f.Level.LevelValue)
            .ThenBy(f => f.EnsembleMemberNumber ?? 0)
            .ToList();
    }

    protected abstract void ValidateFieldCompatibility(ForecastField field);

    protected abstract void OnFieldAdded(ForecastField field);
}
