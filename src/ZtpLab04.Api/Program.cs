using System.Text.Json.Serialization;
using ZtpLab04.Application.Logging;
using ZtpLab04.Application.Services;
using ZtpLab04.Domain.Ports;
using ZtpLab04.Infrastructure.Decoding;
using ZtpLab04.Infrastructure.Logging;
using ZtpLab04.Infrastructure.Repositories;

var builder = WebApplication.CreateBuilder(args);

// Configure full English process logging (Console + In-Memory Sink + File Log)
string repoRoot = LocateRepositoryRoot();
string logFilePath = Path.Combine(repoRoot, "logs", "process-execution.log");
var processLogSink = new InMemoryProcessLogSink(maxCapacity: 2000, logFilePath: logFilePath);

builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(options =>
{
    options.TimestampFormat = "[yyyy-MM-dd HH:mm:ss.fff UTC] ";
    options.UseUtcTimestamp = true;
    options.SingleLine = true;
});
builder.Logging.AddProvider(processLogSink);
builder.Logging.SetMinimumLevel(LogLevel.Information);

// Register Clean Architecture services via Dependency Injection (SOLID DIP)
builder.Services.AddSingleton<IProcessLogSink>(processLogSink);
builder.Services.AddSingleton<IGribFieldDecoder, EcCodesGribFieldDecoder>();
builder.Services.AddSingleton<IForecastCatalog, InMemoryForecastCatalog>();
builder.Services.AddScoped<IForecastApplicationService, ForecastApplicationService>();

builder.Services
    .AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        options.JsonSerializerOptions.WriteIndented = true;
    });

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new()
    {
        Title = "ZTP Lab 04 — Numerical Weather Forecast REST API (ecCodes / GFS & ECMWF IFS)",
        Version = "v1",
        Description = "REST API for reading and organizing deterministic and ensemble GRIB2 weather forecasts from NOAA GFS/GEFS and ECMWF IFS using native ecCodes."
    });
});

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/swagger/v1/swagger.json", "ZTP Lab 04 Weather Forecast API v1");
    options.RoutePrefix = "swagger";
});

// Load GFS and ECMWF IFS GRIB2 datasets on startup
var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("ZtpLab04.Api.Startup");
var decoder = app.Services.GetRequiredService<IGribFieldDecoder>();
var catalog = app.Services.GetRequiredService<IForecastCatalog>();

var nativeInfo = decoder.GetNativeLibraryInfo();
logger.LogInformation(
    "Initialized native ecCodes v{Version} on {OS}. LibraryPath='{LibPath}', DefinitionsPath='{DefPath}'.",
    nativeInfo.ApiVersion,
    nativeInfo.OperatingSystem,
    nativeInfo.LoadedLibraryPath,
    nativeInfo.DefinitionsDirectoryPath);

string gribDataDir = Path.Combine(repoRoot, "data", "grib");
int loadedCount = catalog.LoadDirectory(gribDataDir);
logger.LogInformation(
    "Application startup complete: {FieldCount} prognostic fields indexed from '{DataDir}'.",
    loadedCount,
    gribDataDir);

app.MapControllers();
app.MapGet("/", () => Results.Redirect("/swagger"));

app.Run();

static string LocateRepositoryRoot()
{
    foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
    {
        DirectoryInfo? current = new(start);
        while (current is not null)
        {
            if (Directory.Exists(Path.Combine(current.FullName, "data", "grib")) ||
                Directory.Exists(Path.Combine(current.FullName, "native")))
            {
                return current.FullName;
            }
            current = current.Parent;
        }
    }

    return Directory.GetCurrentDirectory();
}

public partial class Program;
