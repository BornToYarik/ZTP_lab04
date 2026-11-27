namespace ZtpLab04.Domain.Enums;

/// <summary>
/// Identifies whether a prognostic field belongs to a single deterministic forecast run
/// or to an ensemble forecast bundle (control or perturbed member).
/// </summary>
public enum ForecastType
{
    /// <summary>
    /// Single high-resolution deterministic forecast (e.g., GFS operational or ECMWF IFS oper).
    /// </summary>
    Deterministic = 0,

    /// <summary>
    /// Ensemble control forecast run with unperturbed initial conditions (GRIB dataType 'cf', member 0).
    /// </summary>
    EnsembleControl = 1,

    /// <summary>
    /// Ensemble perturbed forecast run with perturbed initial conditions or model physics (GRIB dataType 'pf', members 1..N).
    /// </summary>
    EnsemblePerturbed = 2
}

/// <summary>
/// High-level category grouping forecast aggregates into Deterministic or Ensemble bundles.
/// </summary>
public enum ForecastCategory
{
    Deterministic = 0,
    Ensemble = 1
}

/// <summary>
/// Determines the <see cref="ForecastType"/> from WMO GRIB2 ensemble and dataType metadata keys.
/// </summary>
public static class ForecastTypeClassifier
{
    /// <summary>
    /// Resolves the <see cref="ForecastType"/> using ecCodes keys ('dataType', 'marsType', 'perturbationNumber', 'numberOfForecastsInEnsemble').
    /// </summary>
    public static ForecastType Resolve(
        string? dataType,
        long? perturbationNumber,
        long? numberOfForecastsInEnsemble,
        string? fileNameHint = null)
    {
        if (string.Equals(dataType, "cf", StringComparison.OrdinalIgnoreCase))
        {
            return ForecastType.EnsembleControl;
        }

        if (string.Equals(dataType, "pf", StringComparison.OrdinalIgnoreCase))
        {
            return ForecastType.EnsemblePerturbed;
        }

        if (numberOfForecastsInEnsemble.GetValueOrDefault() > 1 ||
            (perturbationNumber.HasValue && perturbationNumber.Value > 0))
        {
            return perturbationNumber.GetValueOrDefault() == 0
                ? ForecastType.EnsembleControl
                : ForecastType.EnsemblePerturbed;
        }

        if (!string.IsNullOrWhiteSpace(fileNameHint) &&
            (fileNameHint.Contains("enfo", StringComparison.OrdinalIgnoreCase) ||
             fileNameHint.Contains("ens", StringComparison.OrdinalIgnoreCase) ||
             fileNameHint.Contains("gefs", StringComparison.OrdinalIgnoreCase) ||
             fileNameHint.Contains("gep", StringComparison.OrdinalIgnoreCase) ||
             fileNameHint.Contains("gec", StringComparison.OrdinalIgnoreCase)))
        {
            return perturbationNumber.GetValueOrDefault() == 0
                ? ForecastType.EnsembleControl
                : ForecastType.EnsemblePerturbed;
        }

        return ForecastType.Deterministic;
    }

    /// <summary>
    /// Returns true if the forecast type is part of an ensemble forecast (control or perturbed member).
    /// </summary>
    public static bool IsEnsemble(ForecastType forecastType) =>
        forecastType is ForecastType.EnsembleControl or ForecastType.EnsemblePerturbed;
}
