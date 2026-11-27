using ZtpLab04.Domain.Aggregates;
using ZtpLab04.Domain.Entities;
using ZtpLab04.Domain.Enums;
using ZtpLab04.Domain.ValueObjects;

namespace ZtpLab04.Domain.Ports;

/// <summary>
/// Runtime information about the compiled native ecCodes library loaded by the application.
/// </summary>
public sealed record NativeEcCodesInfo(
    string ApiVersion,
    int RawVersionNumber,
    string OperatingSystem,
    string LoadedLibraryPath,
    string DefinitionsDirectoryPath,
    string SamplesDirectoryPath);

/// <summary>
/// Port interface (Dependency Inversion Principle) for decoding GRIB1/GRIB2 files via the native ecCodes C library.
/// </summary>
public interface IGribFieldDecoder
{
    /// <summary>
    /// Returns diagnostic metadata about the compiled and loaded native ecCodes library.
    /// </summary>
    NativeEcCodesInfo GetNativeLibraryInfo();

    /// <summary>
    /// Decodes all GRIB messages (prognostic fields) contained in a GRIB file on disk.
    /// </summary>
    IReadOnlyList<ForecastField> DecodeFileMetadata(string filePath);

    /// <summary>
    /// Reads spatial grid points (latitude, longitude, value) from a specific prognostic field using ecCodes.
    /// Supports optional geographic bounding box filtering and result count limiting.
    /// </summary>
    IReadOnlyList<GridPointValue> DecodeFieldGridData(
        ForecastField field,
        double? minLat = null,
        double? maxLat = null,
        double? minLon = null,
        double? maxLon = null,
        int maxPoints = 2500);

    /// <summary>
    /// Finds the nearest grid point and its decoded prognostic value for a target geographic coordinate
    /// using ecCodes native nearest-neighbour search ('codes_grib_nearest_find').
    /// </summary>
    GridPointValue FindNearestGridPoint(ForecastField field, GeoCoordinate targetCoordinate);
}

/// <summary>
/// Port interface for managing and querying organized NWP forecast aggregates (Deterministic and Ensemble).
/// </summary>
public interface IForecastCatalog
{
    /// <summary>
    /// Loads and indexes all GRIB files from a directory into organized <see cref="NumericalWeatherForecast"/> aggregates.
    /// </summary>
    int LoadDirectory(string directoryPath);

    /// <summary>
    /// Loads and indexes a single GRIB file into the forecast catalog.
    /// </summary>
    IReadOnlyList<ForecastField> LoadFile(string filePath);

    /// <summary>
    /// Returns all organized forecast runs (both <see cref="DeterministicForecast"/> and <see cref="EnsembleForecast"/>).
    /// </summary>
    IReadOnlyList<NumericalWeatherForecast> GetAllForecasts(
        WeatherModelType? model = null,
        ForecastCategory? category = null);

    /// <summary>
    /// Returns a specific forecast run aggregate by its ID.
    /// </summary>
    NumericalWeatherForecast? GetForecastById(string forecastId);

    /// <summary>
    /// Returns all indexed prognostic fields matching the specified optional filter parameters.
    /// </summary>
    IReadOnlyList<ForecastField> QueryFields(
        WeatherModelType? model = null,
        ForecastCategory? category = null,
        string? parameterShortName = null,
        string? typeOfLevel = null,
        double? levelValue = null,
        int? stepHours = null,
        int? ensembleMember = null);

    /// <summary>
    /// Retrieves a single prognostic field by its unique ID.
    /// </summary>
    ForecastField? GetFieldById(string fieldId);
}
