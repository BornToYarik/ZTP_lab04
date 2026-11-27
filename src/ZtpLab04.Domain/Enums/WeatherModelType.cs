namespace ZtpLab04.Domain.Enums;

/// <summary>
/// Represents the numerical weather prediction (NWP) model that generated the GRIB forecast data.
/// </summary>
public enum WeatherModelType
{
    /// <summary>
    /// Unknown or custom NWP model.
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// NOAA NCEP Global Forecast System (GFS / GEFS), WMO originating centre 7 (kwbc).
    /// </summary>
    Gfs = 1,

    /// <summary>
    /// ECMWF Integrated Forecasting System (IFS oper / enfo), WMO originating centre 98 (ecmf).
    /// </summary>
    EcmwfIfs = 2
}

/// <summary>
/// Classifies WMO originating centre codes and identifiers into strongly-typed <see cref="WeatherModelType"/> values.
/// </summary>
public static class WeatherModelClassifier
{
    /// <summary>
    /// Resolves the <see cref="WeatherModelType"/> from GRIB metadata keys and optional file name hints.
    /// </summary>
    public static WeatherModelType Resolve(long centreId, string? centreCode, string? fileNameHint = null)
    {
        if (centreId == 7 || string.Equals(centreCode, "kwbc", StringComparison.OrdinalIgnoreCase))
        {
            return WeatherModelType.Gfs;
        }

        if (centreId == 98 || string.Equals(centreCode, "ecmf", StringComparison.OrdinalIgnoreCase))
        {
            return WeatherModelType.EcmwfIfs;
        }

        if (!string.IsNullOrWhiteSpace(fileNameHint))
        {
            if (fileNameHint.Contains("gfs", StringComparison.OrdinalIgnoreCase) ||
                fileNameHint.Contains("gefs", StringComparison.OrdinalIgnoreCase))
            {
                return WeatherModelType.Gfs;
            }

            if (fileNameHint.Contains("ecmwf", StringComparison.OrdinalIgnoreCase) ||
                fileNameHint.Contains("ifs", StringComparison.OrdinalIgnoreCase))
            {
                return WeatherModelType.EcmwfIfs;
            }
        }

        return WeatherModelType.Unknown;
    }
}
