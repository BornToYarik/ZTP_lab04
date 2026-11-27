using ZtpLab04.Domain.Entities;
using ZtpLab04.Domain.Enums;
using ZtpLab04.Domain.ValueObjects;

namespace ZtpLab04.Domain.Aggregates;

/// <summary>
/// Represents an individual ensemble member realization (either control member 0 or perturbed member 1..N)
/// within an <see cref="EnsembleForecast"/> aggregate.
/// </summary>
public sealed class EnsembleMember
{
    private readonly List<ForecastField> _fields = [];

    public int MemberNumber { get; }
    public bool IsControlForecast { get; }
    public ForecastType ForecastType { get; }
    public IReadOnlyList<ForecastField> Fields => _fields;

    public EnsembleMember(int memberNumber, bool isControlForecast, ForecastType forecastType)
    {
        MemberNumber = memberNumber;
        IsControlForecast = isControlForecast;
        ForecastType = forecastType;
    }

    internal void AddField(ForecastField field) => _fields.Add(field);
}

/// <summary>
/// Value object representing an individual ensemble member's scalar forecast value at a location or field average.
/// </summary>
public sealed record EnsembleMemberValue(
    int MemberNumber,
    bool IsControlForecast,
    string FieldId,
    double Value);

/// <summary>
/// Immutable value object encapsulating probabilistic statistics across an ensemble bundle (prognoza wiązkowa).
/// </summary>
public sealed record EnsembleBundleStatistics(
    string ParameterShortName,
    string ParameterName,
    string Units,
    VerticalLevel Level,
    ForecastTimeMetadata Time,
    int MemberCount,
    double? ControlForecastValue,
    double EnsembleMean,
    double EnsembleSpreadStdDev,
    double MinValue,
    double MaxValue,
    double QuantileP10,
    double MedianP50,
    double QuantileP90,
    double? ThresholdChecked,
    double? ExceedanceProbabilityPercent,
    IReadOnlyList<EnsembleMemberValue> MemberValues);

/// <summary>
/// Concrete aggregate root organizing an Ensemble Weather Forecast (prognoza wiązkowa, e.g., ECMWF IFS enfo or NOAA GEFS).
/// Groups prognostic fields both by Ensemble Member (0..N) and by logical meteorological slot (Parameter, Level, Step),
/// providing probabilistic bundle statistics (mean, spread, quantiles, and threshold exceedance probability).
/// </summary>
public sealed class EnsembleForecast : NumericalWeatherForecast
{
    private readonly SortedDictionary<int, EnsembleMember> _members = new();
    private readonly Dictionary<string, List<ForecastField>> _bundlesBySlot = new(StringComparer.OrdinalIgnoreCase);

    public override ForecastCategory Category => ForecastCategory.Ensemble;

    public IReadOnlyCollection<EnsembleMember> Members => _members.Values;

    public int MemberCount => _members.Count;

    public EnsembleForecast(
        string forecastId,
        WeatherModelType model,
        string originatingCentreCode,
        DateTimeOffset referenceTimeUtc)
        : base(forecastId, model, originatingCentreCode, referenceTimeUtc)
    {
    }

    /// <summary>
    /// Returns all ensemble member fields forming a bundle for a specific meteorological parameter, level, and forecast lead time.
    /// </summary>
    public IReadOnlyList<ForecastField> GetEnsembleBundleFields(
        string parameterShortName,
        string? typeOfLevel = null,
        double? levelValue = null,
        int? stepHours = null)
    {
        return FindFields(parameterShortName, typeOfLevel, levelValue, stepHours)
            .OrderBy(f => f.EnsembleMemberNumber ?? 0)
            .ToList();
    }

    /// <summary>
    /// Computes probabilistic ensemble statistics across all members for a given set of member values.
    /// </summary>
    public static EnsembleBundleStatistics ComputeStatistics(
        ForecastField representativeField,
        IReadOnlyList<EnsembleMemberValue> memberValues,
        double? exceedanceThreshold = null)
    {
        ArgumentNullException.ThrowIfNull(representativeField);
        if (memberValues is null || memberValues.Count == 0)
        {
            throw new ArgumentException("At least one ensemble member value is required to compute bundle statistics.", nameof(memberValues));
        }

        var orderedByMember = memberValues.OrderBy(m => m.MemberNumber).ToList();
        var sortedValues = memberValues.Select(m => m.Value).OrderBy(v => v).ToArray();

        double mean = sortedValues.Average();
        double variance = sortedValues.Length > 1
            ? sortedValues.Sum(v => (v - mean) * (v - mean)) / (sortedValues.Length - 1)
            : 0.0;
        double stdDev = Math.Sqrt(variance);

        double? controlVal = orderedByMember
            .FirstOrDefault(m => m.IsControlForecast || m.MemberNumber == 0)?.Value;

        double? exceedanceProb = null;
        if (exceedanceThreshold.HasValue)
        {
            int countExceeding = sortedValues.Count(v => v >= exceedanceThreshold.Value);
            exceedanceProb = Math.Round((double)countExceeding / sortedValues.Length * 100.0, 2);
        }

        return new EnsembleBundleStatistics(
            ParameterShortName: representativeField.Parameter.ShortName,
            ParameterName: representativeField.Parameter.Name,
            Units: representativeField.Parameter.Units,
            Level: representativeField.Level,
            Time: representativeField.Time,
            MemberCount: sortedValues.Length,
            ControlForecastValue: controlVal.HasValue ? Math.Round(controlVal.Value, 4) : null,
            EnsembleMean: Math.Round(mean, 4),
            EnsembleSpreadStdDev: Math.Round(stdDev, 4),
            MinValue: Math.Round(sortedValues[0], 4),
            MaxValue: Math.Round(sortedValues[^1], 4),
            QuantileP10: Math.Round(CalculateQuantile(sortedValues, 0.10), 4),
            MedianP50: Math.Round(CalculateQuantile(sortedValues, 0.50), 4),
            QuantileP90: Math.Round(CalculateQuantile(sortedValues, 0.90), 4),
            ThresholdChecked: exceedanceThreshold,
            ExceedanceProbabilityPercent: exceedanceProb,
            MemberValues: orderedByMember);
    }

    protected override void ValidateFieldCompatibility(ForecastField field)
    {
        if (!field.IsEnsembleField)
        {
            throw new InvalidOperationException(
                $"Cannot add deterministic field '{field.FieldId}' to an EnsembleForecast aggregate.");
        }
    }

    protected override void OnFieldAdded(ForecastField field)
    {
        int memberNumber = field.EnsembleMemberNumber ?? 0;
        bool isControl = field.ForecastType == ForecastType.EnsembleControl || memberNumber == 0;

        if (!_members.TryGetValue(memberNumber, out var member))
        {
            member = new EnsembleMember(memberNumber, isControl, field.ForecastType);
            _members[memberNumber] = member;
        }

        member.AddField(field);

        string slotKey = field.GetLogicalSlotKey();
        if (!_bundlesBySlot.TryGetValue(slotKey, out var slotList))
        {
            slotList = [];
            _bundlesBySlot[slotKey] = slotList;
        }

        slotList.Add(field);
    }

    private static double CalculateQuantile(double[] sortedValues, double quantile)
    {
        if (sortedValues.Length == 1)
        {
            return sortedValues[0];
        }

        double pos = (sortedValues.Length - 1) * quantile;
        int lowerIndex = (int)Math.Floor(pos);
        int upperIndex = (int)Math.Ceiling(pos);

        if (lowerIndex == upperIndex)
        {
            return sortedValues[lowerIndex];
        }

        double weight = pos - lowerIndex;
        return sortedValues[lowerIndex] * (1.0 - weight) + sortedValues[upperIndex] * weight;
    }
}
