using ZtpLab04.Domain.Entities;
using ZtpLab04.Domain.Enums;

namespace ZtpLab04.Domain.Aggregates;

/// <summary>
/// Concrete aggregate root organizing a single deterministic numerical weather prediction run
/// (e.g., NOAA GFS 0.25 deg operational forecast or ECMWF IFS oper forecast).
/// Organizes prognostic fields in a fast 4D index: (Parameter, TypeOfLevel, LevelValue, StepHours).
/// </summary>
public sealed class DeterministicForecast : NumericalWeatherForecast
{
    private readonly Dictionary<string, ForecastField> _slotIndex = new(StringComparer.OrdinalIgnoreCase);

    public override ForecastCategory Category => ForecastCategory.Deterministic;

    public DeterministicForecast(
        string forecastId,
        WeatherModelType model,
        string originatingCentreCode,
        DateTimeOffset referenceTimeUtc)
        : base(forecastId, model, originatingCentreCode, referenceTimeUtc)
    {
    }

    /// <summary>
    /// Retrieves a specific deterministic prognostic field by parameter, level, and forecast lead time.
    /// </summary>
    public ForecastField? TryGetField(string parameterShortName, string typeOfLevel, double levelValue, int stepHours)
    {
        string key = $"{parameterShortName.ToLowerInvariant()}|{typeOfLevel.ToLowerInvariant()}|{levelValue:0.##}|{stepHours}";
        return _slotIndex.GetValueOrDefault(key);
    }

    protected override void ValidateFieldCompatibility(ForecastField field)
    {
        if (field.IsEnsembleField)
        {
            throw new InvalidOperationException(
                $"Cannot add ensemble field '{field.FieldId}' (type {field.ForecastType}) to a DeterministicForecast aggregate.");
        }
    }

    protected override void OnFieldAdded(ForecastField field)
    {
        _slotIndex[field.GetLogicalSlotKey()] = field;
    }
}
