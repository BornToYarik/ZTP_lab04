using Microsoft.Extensions.Logging;
using ZtpLab04.Application.Services;
using ZtpLab04.Domain.Aggregates;
using ZtpLab04.Domain.Enums;
using ZtpLab04.Domain.ValueObjects;
using ZtpLab04.Infrastructure.Decoding;
using ZtpLab04.Infrastructure.Logging;
using ZtpLab04.Infrastructure.Repositories;

namespace ZtpLab04.UnitTests;

public sealed class EcCodesAndDomainTests
{
    private readonly InMemoryProcessLogSink _logSink;
    private readonly ILoggerFactory _loggerFactory;
    private readonly EcCodesGribFieldDecoder _decoder;
    private readonly InMemoryForecastCatalog _catalog;
    private readonly ForecastApplicationService _appService;
    private readonly string _gribDataDir;

    public EcCodesAndDomainTests()
    {
        _logSink = new InMemoryProcessLogSink(maxCapacity: 1000);
        _loggerFactory = LoggerFactory.Create(builder =>
        {
            builder.AddProvider(_logSink);
            builder.SetMinimumLevel(LogLevel.Information);
        });

        _decoder = new EcCodesGribFieldDecoder(_loggerFactory.CreateLogger<EcCodesGribFieldDecoder>());
        _catalog = new InMemoryForecastCatalog(_decoder, _loggerFactory.CreateLogger<InMemoryForecastCatalog>());
        _appService = new ForecastApplicationService(
            _catalog,
            _decoder,
            _loggerFactory.CreateLogger<ForecastApplicationService>());

        _gribDataDir = LocateGribDataDirectory();
    }

    [Fact]
    public void NativeEcCodes_ShouldInitializeAndReportVersion()
    {
        var info = _decoder.GetNativeLibraryInfo();

        Assert.NotNull(info);
        Assert.Equal("2.38.3", info.ApiVersion);
        Assert.Equal(23803, info.RawVersionNumber);
        Assert.True(File.Exists(info.LoadedLibraryPath), $"Expected compiled native library at '{info.LoadedLibraryPath}'.");
        Assert.True(Directory.Exists(info.DefinitionsDirectoryPath), $"Expected definitions at '{info.DefinitionsDirectoryPath}'.");
    }

    [Fact]
    public void DecodeGfsAndEcmwfFiles_ShouldPopulatePolymorphicDomainHierarchy()
    {
        int totalFields = _catalog.LoadDirectory(_gribDataDir);
        Assert.True(totalFields >= 40, $"Expected at least 40 decoded GRIB fields, got {totalFields}.");

        var allForecasts = _catalog.GetAllForecasts();
        Assert.Equal(4, allForecasts.Count);

        // Verify polymorphic aggregates exist for both GFS and ECMWF IFS (Deterministic and Ensemble)
        Assert.Contains(allForecasts, f => f.Model == WeatherModelType.Gfs && f is DeterministicForecast);
        Assert.Contains(allForecasts, f => f.Model == WeatherModelType.Gfs && f is EnsembleForecast);
        Assert.Contains(allForecasts, f => f.Model == WeatherModelType.EcmwfIfs && f is DeterministicForecast);
        Assert.Contains(allForecasts, f => f.Model == WeatherModelType.EcmwfIfs && f is EnsembleForecast);
    }

    [Fact]
    public void ReadIndividualPrognosticFields_ShouldDecodeGridDataAndNearestPointForGfsAndEcmwf()
    {
        _catalog.LoadDirectory(_gribDataDir);

        // 1. Check NOAA GFS 2m temperature ('2t') field
        var gfsTempFields = _appService.QueryFields(
            model: WeatherModelType.Gfs,
            category: ForecastCategory.Deterministic,
            parameterShortName: "2t",
            stepHours: 6);

        var gfs2t = Assert.Single(gfsTempFields);
        Assert.Equal("K", gfs2t.Parameter.Units);
        Assert.True(gfs2t.MinValue > 200 && gfs2t.MaxValue < 340);

        // Decode grid points over Poland bounding box
        var polandGrid = _appService.GetFieldGridData(
            gfs2t.FieldId,
            minLat: 49.0,
            maxLat: 55.0,
            minLon: 14.0,
            maxLon: 24.5,
            maxPoints: 100);

        Assert.NotNull(polandGrid);
        Assert.Equal(100, polandGrid.ReturnedPointCount);
        Assert.All(polandGrid.GridPoints, pt =>
        {
            Assert.InRange(pt.Coordinate.Latitude, 49.0, 55.0);
            Assert.InRange(pt.Coordinate.Longitude, 14.0, 24.5);
            Assert.InRange(pt.Value, 220.0, 330.0);
        });

        // 2. Check ECMWF IFS 2m temperature ('2t', grid_ccsds) nearest point for Warsaw (52.2297N, 21.0122E)
        var ecmwfTempFields = _appService.QueryFields(
            model: WeatherModelType.EcmwfIfs,
            category: ForecastCategory.Deterministic,
            parameterShortName: "2t",
            stepHours: 6);

        var ecmwf2t = Assert.Single(ecmwfTempFields);
        Assert.Equal("grid_ccsds", ecmwf2t.PackingType);

        var warsawPoint = _appService.GetNearestPointValueForField(ecmwf2t.FieldId, 52.2297, 21.0122);
        Assert.NotNull(warsawPoint);
        Assert.InRange(warsawPoint.NearestGridPoint.Value, 230.0, 325.0);
        Assert.True(warsawPoint.NearestGridPoint.DistanceKm < 25.0);
    }

    [Fact]
    public void EnsembleForecastBundles_ShouldCalculateMeanSpreadQuantilesAndExceedanceProbability()
    {
        _catalog.LoadDirectory(_gribDataDir);

        // Query NOAA GEFS ensemble bundle at Warsaw for 2m Temperature ('2t')
        var gfsBundles = _appService.QueryEnsembleBundles(
            model: WeatherModelType.Gfs,
            parameterShortName: "2t",
            stepHours: 6,
            latitude: 52.2297,
            longitude: 21.0122,
            exceedanceThreshold: 273.15);

        var gfs2tBundle = Assert.Single(gfsBundles);
        Assert.Equal(6, gfs2tBundle.Statistics.MemberCount); // 1 control (cf) + 5 perturbed (pf)
        Assert.NotNull(gfs2tBundle.Statistics.ControlForecastValue);
        Assert.InRange(gfs2tBundle.Statistics.EnsembleMean, gfs2tBundle.Statistics.MinValue, gfs2tBundle.Statistics.MaxValue);
        Assert.True(gfs2tBundle.Statistics.EnsembleSpreadStdDev >= 0.0);
        Assert.InRange(gfs2tBundle.Statistics.ExceedanceProbabilityPercent!.Value, 0.0, 100.0);

        // Query ECMWF IFS enfo ensemble bundle at Warsaw for Mean Sea Level Pressure ('msl')
        var ecmwfBundles = _appService.QueryEnsembleBundles(
            model: WeatherModelType.EcmwfIfs,
            parameterShortName: "msl",
            stepHours: 6,
            latitude: 52.2297,
            longitude: 21.0122,
            exceedanceThreshold: 100000.0);

        var ecmwfMslBundle = Assert.Single(ecmwfBundles);
        Assert.Equal(5, ecmwfMslBundle.Statistics.MemberCount);
        Assert.InRange(ecmwfMslBundle.Statistics.EnsembleMean, 95000.0, 106000.0);
        Assert.True(ecmwfMslBundle.Statistics.QuantileP10 <= ecmwfMslBundle.Statistics.MedianP50);
        Assert.True(ecmwfMslBundle.Statistics.MedianP50 <= ecmwfMslBundle.Statistics.QuantileP90);

        // Verify English process logging recorded all actions
        var logs = _logSink.GetEntries(50);
        Assert.NotEmpty(logs);
    }

    [Fact]
    public void DomainAggregates_ShouldEnforceInvariantsBetweenDeterministicAndEnsembleFields()
    {
        _catalog.LoadDirectory(_gribDataDir);

        var detField = _catalog.QueryFields(category: ForecastCategory.Deterministic).First();
        var ensField = _catalog.QueryFields(category: ForecastCategory.Ensemble).First();

        var detAggregate = new DeterministicForecast("test_det", detField.Model, "kwbc", DateTimeOffset.UtcNow);
        var ensAggregate = new EnsembleForecast("test_ens", ensField.Model, "kwbc", DateTimeOffset.UtcNow);

        Assert.Throws<InvalidOperationException>(() => detAggregate.AddField(ensField));
        Assert.Throws<InvalidOperationException>(() => ensAggregate.AddField(detField));
    }

    private static string LocateGribDataDirectory()
    {
        DirectoryInfo? current = new(AppContext.BaseDirectory);
        while (current is not null)
        {
            string candidate = Path.Combine(current.FullName, "data", "grib");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
            current = current.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate 'data/grib' directory.");
    }
}
