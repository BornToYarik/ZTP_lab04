namespace ZtpLab04.Domain.ValueObjects;

/// <summary>
/// Immutable value object representing a geographic coordinate on Earth (WGS84 / spherical coordinates in degrees).
/// </summary>
public sealed record GeoCoordinate
{
    private const double EarthRadiusKilometers = 6371.0;

    /// <summary>
    /// Latitude in degrees, valid in range [-90, 90].
    /// </summary>
    public double Latitude { get; }

    /// <summary>
    /// Longitude in degrees, normalized to standard [-180, 180] representation.
    /// </summary>
    public double Longitude { get; }

    public GeoCoordinate(double latitude, double longitude)
    {
        if (double.IsNaN(latitude) || latitude < -90.0001 || latitude > 90.0001)
        {
            throw new ArgumentOutOfRangeException(nameof(latitude), latitude, "Latitude must be between -90 and 90 degrees.");
        }

        if (double.IsNaN(longitude))
        {
            throw new ArgumentOutOfRangeException(nameof(longitude), longitude, "Longitude cannot be NaN.");
        }

        Latitude = Math.Clamp(Math.Round(latitude, 6), -90.0, 90.0);
        Longitude = Math.Round(NormalizeLongitude(longitude), 6);
    }

    /// <summary>
    /// Normalizes any longitude in degrees (e.g., [0, 360] used in GFS GRIB2) into [-180, 180].
    /// </summary>
    public static double NormalizeLongitude(double longitude)
    {
        double normalized = ((longitude + 180.0) % 360.0 + 360.0) % 360.0 - 180.0;
        return normalized == -180.0 && longitude > 0 ? 180.0 : normalized;
    }

    /// <summary>
    /// Calculates the great-circle distance to another coordinate in kilometers using the Haversine formula.
    /// </summary>
    public double DistanceToKilometers(GeoCoordinate other)
    {
        double dLat = DegreesToRadians(other.Latitude - Latitude);
        double dLon = DegreesToRadians(other.Longitude - Longitude);

        double lat1Rad = DegreesToRadians(Latitude);
        double lat2Rad = DegreesToRadians(other.Latitude);

        double a = Math.Sin(dLat / 2.0) * Math.Sin(dLat / 2.0) +
                   Math.Cos(lat1Rad) * Math.Cos(lat2Rad) *
                   Math.Sin(dLon / 2.0) * Math.Sin(dLon / 2.0);

        double c = 2.0 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1.0 - a));
        return EarthRadiusKilometers * c;
    }

    /// <summary>
    /// Checks whether this coordinate falls within the specified geographic bounding box.
    /// </summary>
    public bool IsWithinBoundingBox(double minLat, double maxLat, double minLon, double maxLon)
    {
        double normMinLon = NormalizeLongitude(minLon);
        double normMaxLon = NormalizeLongitude(maxLon);

        bool latMatch = Latitude >= Math.Min(minLat, maxLat) - 1e-5 &&
                        Latitude <= Math.Max(minLat, maxLat) + 1e-5;

        if (!latMatch)
        {
            return false;
        }

        if (normMinLon <= normMaxLon)
        {
            return Longitude >= normMinLon - 1e-5 && Longitude <= normMaxLon + 1e-5;
        }

        // Bounding box crosses the antimeridian (180 / -180)
        return Longitude >= normMinLon - 1e-5 || Longitude <= normMaxLon + 1e-5;
    }

    private static double DegreesToRadians(double degrees) => degrees * (Math.PI / 180.0);
}
