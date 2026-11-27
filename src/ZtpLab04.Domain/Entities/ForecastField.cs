using ZtpLab04.Domain.Enums;
using ZtpLab04.Domain.ValueObjects;

namespace ZtpLab04.Domain.Entities;

/// <summary>
/// Represents a single decoded numerical weather prediction prognostic field (corresponding to one WMO GRIB message).
/// </summary>
public sealed class ForecastField
{
    public string FieldId { get; }
    public string SourceFileName { get; }
    public string SourceFilePath { get; }
    public int MessageIndex { get; }
    public WeatherModelType Model { get; }
    public long OriginatingCentreId { get; }
    public string OriginatingCentreCode { get; }
    public int GribEdition { get; }
    public string PackingType { get; }
    public ForecastType ForecastType { get; }
    public int? EnsembleMemberNumber { get; }
    public int? TotalEnsembleMembers { get; }
    public MeteorologicalParameter Parameter { get; }
    public VerticalLevel Level { get; }
    public ForecastTimeMetadata Time { get; }
    public GridDefinition Grid { get; }
    public double MinValue { get; }
    public double MaxValue { get; }
    public double AverageValue { get; }
    public int ValidPointCount { get; }

    public ForecastField(
        string fieldId,
        string sourceFileName,
        string sourceFilePath,
        int messageIndex,
        WeatherModelType model,
        long originatingCentreId,
        string originatingCentreCode,
        int gribEdition,
        string packingType,
        ForecastType forecastType,
        int? ensembleMemberNumber,
        int? totalEnsembleMembers,
        MeteorologicalParameter parameter,
        VerticalLevel level,
        ForecastTimeMetadata time,
        GridDefinition grid,
        double minValue,
        double maxValue,
        double averageValue,
        int validPointCount)
    {
        if (string.IsNullOrWhiteSpace(fieldId))
            throw new ArgumentException("FieldId cannot be empty.", nameof(fieldId));
        if (string.IsNullOrWhiteSpace(sourceFilePath))
            throw new ArgumentException("SourceFilePath cannot be empty.", nameof(sourceFilePath));

        FieldId = fieldId;
        SourceFileName = sourceFileName;
        SourceFilePath = sourceFilePath;
        MessageIndex = messageIndex;
        Model = model;
        OriginatingCentreId = originatingCentreId;
        OriginatingCentreCode = originatingCentreCode;
        GribEdition = gribEdition;
        PackingType = packingType;
        ForecastType = forecastType;
        EnsembleMemberNumber = ensembleMemberNumber;
        TotalEnsembleMembers = totalEnsembleMembers;
        Parameter = parameter ?? throw new ArgumentNullException(nameof(parameter));
        Level = level ?? throw new ArgumentNullException(nameof(level));
        Time = time ?? throw new ArgumentNullException(nameof(time));
        Grid = grid ?? throw new ArgumentNullException(nameof(grid));
        MinValue = minValue;
        MaxValue = maxValue;
        AverageValue = averageValue;
        ValidPointCount = validPointCount;
    }

    /// <summary>
    /// Indicates whether this prognostic field belongs to an ensemble forecast bundle.
    /// </summary>
    public bool IsEnsembleField => ForecastTypeClassifier.IsEnsemble(ForecastType);

    /// <summary>
    /// Builds a composite logical key identifying the parameter, vertical level, and forecast lead time.
    /// </summary>
    public string GetLogicalSlotKey() =>
        $"{Parameter.ShortName.ToLowerInvariant()}|{Level.TypeOfLevel.ToLowerInvariant()}|{Level.LevelValue:0.##}|{Time.StepHours}";
}
