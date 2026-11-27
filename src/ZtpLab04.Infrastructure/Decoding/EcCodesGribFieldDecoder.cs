using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using ZtpLab04.Domain.Entities;
using ZtpLab04.Domain.Enums;
using ZtpLab04.Domain.Ports;
using ZtpLab04.Domain.ValueObjects;
using ZtpLab04.Infrastructure.Interop;

namespace ZtpLab04.Infrastructure.Decoding;

/// <summary>
/// Concrete implementation of <see cref="IGribFieldDecoder"/> that uses the compiled native ecCodes C library
/// via P/Invoke to decode WMO GRIB1/GRIB2 messages from NOAA GFS/GEFS and ECMWF IFS models.
/// </summary>
public sealed class EcCodesGribFieldDecoder : IGribFieldDecoder
{
    private static readonly object NativeCallLock = new();
    private readonly ConcurrentDictionary<string, byte[]> _rawMessageCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly ILogger<EcCodesGribFieldDecoder> _logger;

    public EcCodesGribFieldDecoder(ILogger<EcCodesGribFieldDecoder> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        EcCodesNative.EnsureInitialized();
    }

    public NativeEcCodesInfo GetNativeLibraryInfo()
    {
        lock (NativeCallLock)
        {
            var (formattedVer, rawVer) = EcCodesNative.GetVersion();
            return new NativeEcCodesInfo(
                ApiVersion: formattedVer,
                RawVersionNumber: rawVer,
                OperatingSystem: RuntimeInformation.OSDescription,
                LoadedLibraryPath: EcCodesNative.LoadedLibraryPath,
                DefinitionsDirectoryPath: EcCodesNative.DefinitionsPath,
                SamplesDirectoryPath: EcCodesNative.SamplesPath);
        }
    }

    public IReadOnlyList<ForecastField> DecodeFileMetadata(string filePath)
    {
        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException($"GRIB file not found at '{filePath}'.", filePath);
        }

        string fullPath = Path.GetFullPath(filePath);
        string fileName = Path.GetFileName(fullPath);
        byte[] fileBytes = File.ReadAllBytes(fullPath);

        _logger.LogInformation(
            "Starting ecCodes GRIB decoding for file '{FileName}' ({ByteSize} bytes).",
            fileName,
            fileBytes.Length);

        var decodedFields = new List<ForecastField>();

        lock (NativeCallLock)
        {
            GCHandle pinnedBuffer = GCHandle.Alloc(fileBytes, GCHandleType.Pinned);
            try
            {
                IntPtr currentDataPtr = pinnedBuffer.AddrOfPinnedObject();
                nuint remainingLength = (nuint)fileBytes.Length;
                int messageIndex = 0;

                while (remainingLength > 0)
                {
                    IntPtr handle = EcCodesNative.codes_grib_handle_new_from_multi_message(
                        IntPtr.Zero,
                        ref currentDataPtr,
                        ref remainingLength,
                        out int error);

                    if (handle == IntPtr.Zero)
                    {
                        if (error != 0)
                        {
                            _logger.LogWarning(
                                "ecCodes returned status {ErrorCode} ({ErrorMsg}) after message {MsgIndex} in '{FileName}'.",
                                error,
                                EcCodesNative.GetErrorMessage(error),
                                messageIndex,
                                fileName);
                        }
                        break;
                    }

                    try
                    {
                        messageIndex++;
                        var field = ExtractFieldFromHandle(handle, fileName, fullPath, messageIndex);
                        CacheRawMessageBytes(handle, field.FieldId);
                        decodedFields.Add(field);

                        _logger.LogDebug(
                            "Decoded GRIB message #{MsgIndex} from '{FileName}': FieldId={FieldId}, Model={Model}, Type={ForecastType}, Member={Member}, Param={ShortName} ({Units}), Level={Level}, Step={Step}h, Grid={Ni}x{Nj}, Range=[{Min:F2}..{Max:F2}].",
                            messageIndex,
                            fileName,
                            field.FieldId,
                            field.Model,
                            field.ForecastType,
                            field.EnsembleMemberNumber?.ToString() ?? "N/A",
                            field.Parameter.ShortName,
                            field.Parameter.Units,
                            field.Level.DisplayName,
                            field.Time.StepHours,
                            field.Grid.PointsAlongParallel,
                            field.Grid.PointsAlongMeridian,
                            field.MinValue,
                            field.MaxValue);
                    }
                    finally
                    {
                        EcCodesNative.codes_handle_delete(handle);
                    }
                }
            }
            finally
            {
                pinnedBuffer.Free();
            }
        }

        _logger.LogInformation(
            "Completed ecCodes decoding for '{FileName}': extracted {FieldCount} prognostic fields.",
            fileName,
            decodedFields.Count);

        return decodedFields;
    }

    public IReadOnlyList<GridPointValue> DecodeFieldGridData(
        ForecastField field,
        double? minLat = null,
        double? maxLat = null,
        double? minLon = null,
        double? maxLon = null,
        int maxPoints = 2500)
    {
        ArgumentNullException.ThrowIfNull(field);
        byte[] rawMessage = GetOrLoadRawMessageBytes(field);

        lock (NativeCallLock)
        {
            GCHandle pinned = GCHandle.Alloc(rawMessage, GCHandleType.Pinned);
            try
            {
                IntPtr handle = EcCodesNative.codes_handle_new_from_message(
                    IntPtr.Zero,
                    pinned.AddrOfPinnedObject(),
                    (nuint)rawMessage.Length);

                if (handle == IntPtr.Zero)
                {
                    throw new InvalidOperationException($"ecCodes failed to reconstruct handle for FieldId='{field.FieldId}'.");
                }

                try
                {
                    if (!EcCodesNative.TryGetLong(handle, "numberOfPoints", out long numPoints) || numPoints <= 0)
                    {
                        if (!EcCodesNative.TryGetLong(handle, "numberOfDataPoints", out numPoints) || numPoints <= 0)
                        {
                            numPoints = field.Grid.TotalPoints;
                        }
                    }

                    int count = (int)numPoints;
                    double[] lats = new double[count];
                    double[] lons = new double[count];
                    double[] values = new double[count];

                    int err = EcCodesNative.codes_grib_get_data(handle, lats, lons, values);
                    if (err != 0)
                    {
                        throw new InvalidOperationException(
                            $"ecCodes codes_grib_get_data failed for '{field.FieldId}': {EcCodesNative.GetErrorMessage(err)}");
                    }

                    double missingValue = EcCodesNative.TryGetDouble(handle, "missingValue", out double mv)
                        ? mv
                        : 9999.0;

                    bool hasBbox = minLat.HasValue && maxLat.HasValue && minLon.HasValue && maxLon.HasValue;
                    var result = new List<GridPointValue>(Math.Min(count, maxPoints));

                    for (int i = 0; i < count; i++)
                    {
                        double val = values[i];
                        if (double.IsNaN(val) || Math.Abs(val - missingValue) < 1e-6)
                        {
                            continue;
                        }

                        var coord = new GeoCoordinate(lats[i], lons[i]);
                        if (hasBbox && !coord.IsWithinBoundingBox(minLat!.Value, maxLat!.Value, minLon!.Value, maxLon!.Value))
                        {
                            continue;
                        }

                        result.Add(new GridPointValue(i, coord, Math.Round(val, 4)));
                        if (result.Count >= maxPoints)
                        {
                            break;
                        }
                    }

                    _logger.LogInformation(
                        "Decoded {ReturnedCount} spatial grid points (out of {TotalPoints}) via ecCodes codes_grib_get_data for FieldId='{FieldId}'.",
                        result.Count,
                        count,
                        field.FieldId);

                    return result;
                }
                finally
                {
                    EcCodesNative.codes_handle_delete(handle);
                }
            }
            finally
            {
                pinned.Free();
            }
        }
    }

    public GridPointValue FindNearestGridPoint(ForecastField field, GeoCoordinate targetCoordinate)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(targetCoordinate);

        byte[] rawMessage = GetOrLoadRawMessageBytes(field);

        lock (NativeCallLock)
        {
            GCHandle pinned = GCHandle.Alloc(rawMessage, GCHandleType.Pinned);
            try
            {
                IntPtr handle = EcCodesNative.codes_handle_new_from_message(
                    IntPtr.Zero,
                    pinned.AddrOfPinnedObject(),
                    (nuint)rawMessage.Length);

                if (handle == IntPtr.Zero)
                {
                    throw new InvalidOperationException($"ecCodes failed to reconstruct handle for FieldId='{field.FieldId}'.");
                }

                try
                {
                    // Adjust target longitude if the GRIB grid uses [0, 360] longitude convention (e.g., NOAA GFS)
                    double queryLon = targetCoordinate.Longitude;
                    if (EcCodesNative.TryGetDouble(handle, "longitudeOfFirstGridPointInDegrees", out double firstLon) &&
                        EcCodesNative.TryGetDouble(handle, "longitudeOfLastGridPointInDegrees", out double lastLon))
                    {
                        if (firstLon >= 0 && lastLon > 180.0 && queryLon < 0)
                        {
                            queryLon += 360.0;
                        }
                    }

                    IntPtr nearest = EcCodesNative.codes_grib_nearest_new(handle, out int nearestErr);
                    if (nearest != IntPtr.Zero && nearestErr == 0)
                    {
                        try
                        {
                            double[] outLats = new double[4];
                            double[] outLons = new double[4];
                            double[] outValues = new double[4];
                            double[] outDistances = new double[4];
                            int[] outIndexes = new int[4];
                            nuint len = 4;

                            int findErr = EcCodesNative.codes_grib_nearest_find(
                                nearest,
                                handle,
                                targetCoordinate.Latitude,
                                queryLon,
                                new CULong(0),
                                outLats,
                                outLons,
                                outValues,
                                outDistances,
                                outIndexes,
                                ref len);

                            if (findErr == 0 && len > 0)
                            {
                                int bestIdx = 0;
                                double minDist = outDistances[0];
                                for (int i = 1; i < (int)len; i++)
                                {
                                    if (outDistances[i] < minDist)
                                    {
                                        minDist = outDistances[i];
                                        bestIdx = i;
                                    }
                                }

                                var bestCoord = new GeoCoordinate(outLats[bestIdx], outLons[bestIdx]);
                                return new GridPointValue(
                                    PointIndex: outIndexes[bestIdx],
                                    Coordinate: bestCoord,
                                    Value: Math.Round(outValues[bestIdx], 4),
                                    DistanceKm: Math.Round(minDist, 3));
                            }
                        }
                        finally
                        {
                            EcCodesNative.codes_grib_nearest_delete(nearest);
                        }
                    }

                    // Fallback: compute nearest point directly from codes_grib_get_data
                    var allPoints = DecodeFieldGridData(field, maxPoints: field.Grid.TotalPoints);
                    return allPoints
                        .Select(p => p with { DistanceKm = Math.Round(targetCoordinate.DistanceToKilometers(p.Coordinate), 3) })
                        .OrderBy(p => p.DistanceKm)
                        .First();
                }
                finally
                {
                    EcCodesNative.codes_handle_delete(handle);
                }
            }
            finally
            {
                pinned.Free();
            }
        }
    }

    private ForecastField ExtractFieldFromHandle(IntPtr handle, string fileName, string fullPath, int messageIndex)
    {
        EcCodesNative.TryGetLong(handle, "edition", out long edition);
        EcCodesNative.TryGetLong(handle, "centre", out long centreId);
        EcCodesNative.TryGetString(handle, "centre", out string centreCode);
        EcCodesNative.TryGetString(handle, "packingType", out string packingType);
        EcCodesNative.TryGetString(handle, "dataType", out string dataType);

        long? perturbationNumber = EcCodesNative.TryGetLong(handle, "perturbationNumber", out long pertNum)
            ? pertNum
            : (EcCodesNative.TryGetLong(handle, "number", out long marsNum) ? marsNum : null);

        long? totalEnsemble = EcCodesNative.TryGetLong(handle, "numberOfForecastsInEnsemble", out long totalEns) && totalEns > 0
            ? totalEns
            : null;

        WeatherModelType model = WeatherModelClassifier.Resolve(centreId, centreCode, fileName);
        ForecastType forecastType = ForecastTypeClassifier.Resolve(dataType, perturbationNumber, totalEnsemble, fileName);

        int? memberNo = ForecastTypeClassifier.IsEnsemble(forecastType)
            ? (int)(perturbationNumber ?? 0)
            : null;

        // Parameter metadata
        EcCodesNative.TryGetLong(handle, "paramId", out long paramId);
        if (!EcCodesNative.TryGetString(handle, "shortName", out string shortName) || string.IsNullOrWhiteSpace(shortName))
        {
            shortName = $"param_{paramId}";
        }
        if (!EcCodesNative.TryGetString(handle, "name", out string paramName) || string.IsNullOrWhiteSpace(paramName))
        {
            paramName = shortName;
        }
        if (!EcCodesNative.TryGetString(handle, "units", out string units) || string.IsNullOrWhiteSpace(units))
        {
            units = "-";
        }

        var parameter = new MeteorologicalParameter(paramId, shortName, paramName, units);

        // Vertical level metadata
        if (!EcCodesNative.TryGetString(handle, "typeOfLevel", out string typeOfLevel) || string.IsNullOrWhiteSpace(typeOfLevel))
        {
            typeOfLevel = "surface";
        }
        EcCodesNative.TryGetDouble(handle, "level", out double levelVal);
        var level = new VerticalLevel(typeOfLevel, levelVal);

        // Temporal metadata
        EcCodesNative.TryGetLong(handle, "dataDate", out long dataDate);
        EcCodesNative.TryGetLong(handle, "dataTime", out long dataTime);
        if (!EcCodesNative.TryGetString(handle, "stepRange", out string stepRange) || string.IsNullOrWhiteSpace(stepRange))
        {
            stepRange = "0";
        }

        int stepHours = ParseStepHours(handle, stepRange);
        DateTimeOffset refTimeUtc = ParseGribDateTimeUtc(dataDate, dataTime);
        DateTimeOffset validTimeUtc = refTimeUtc.AddHours(stepHours);
        var timeMetadata = new ForecastTimeMetadata(refTimeUtc, stepHours, stepRange, validTimeUtc);

        // Grid geometry metadata
        if (!EcCodesNative.TryGetString(handle, "gridType", out string gridType) || string.IsNullOrWhiteSpace(gridType))
        {
            gridType = "regular_ll";
        }
        EcCodesNative.TryGetLong(handle, "Ni", out long ni);
        EcCodesNative.TryGetLong(handle, "Nj", out long nj);
        EcCodesNative.TryGetLong(handle, "numberOfPoints", out long numberOfPoints);
        EcCodesNative.TryGetDouble(handle, "latitudeOfFirstGridPointInDegrees", out double latFirst);
        EcCodesNative.TryGetDouble(handle, "longitudeOfFirstGridPointInDegrees", out double lonFirst);
        EcCodesNative.TryGetDouble(handle, "latitudeOfLastGridPointInDegrees", out double latLast);
        EcCodesNative.TryGetDouble(handle, "longitudeOfLastGridPointInDegrees", out double lonLast);
        EcCodesNative.TryGetDouble(handle, "jDirectionIncrementInDegrees", out double dLat);
        EcCodesNative.TryGetDouble(handle, "iDirectionIncrementInDegrees", out double dLon);

        var grid = new GridDefinition(
            GridType: gridType,
            PointsAlongParallel: (int)ni,
            PointsAlongMeridian: (int)nj,
            TotalPoints: (int)numberOfPoints,
            FirstPoint: new GeoCoordinate(latFirst, lonFirst),
            LastPoint: new GeoCoordinate(latLast, lonLast),
            LatitudeIncrementDegrees: Math.Round(dLat, 4),
            LongitudeIncrementDegrees: Math.Round(dLon, 4));

        // Summary statistics from ecCodes computed keys ('minimum', 'maximum', 'average')
        EcCodesNative.TryGetDouble(handle, "minimum", out double minVal);
        EcCodesNative.TryGetDouble(handle, "maximum", out double maxVal);
        EcCodesNative.TryGetDouble(handle, "average", out double avgVal);

        long validCount = numberOfPoints;
        if (EcCodesNative.TryGetLong(handle, "numberOfCodedValues", out long codedVals) && codedVals > 0)
        {
            validCount = codedVals;
        }

        string memberSuffix = memberNo.HasValue ? $"_m{memberNo.Value:D2}" : "_det";
        string baseFileSlug = Path.GetFileNameWithoutExtension(fileName).ToLowerInvariant();
        string fieldId = $"{baseFileSlug}_msg{messageIndex:D2}_{shortName}_{typeOfLevel}_{levelVal:0.##}_f{stepHours:D3}{memberSuffix}"
            .Replace(' ', '_');

        return new ForecastField(
            fieldId: fieldId,
            sourceFileName: fileName,
            sourceFilePath: fullPath,
            messageIndex: messageIndex,
            model: model,
            originatingCentreId: centreId,
            originatingCentreCode: centreCode,
            gribEdition: (int)edition,
            packingType: packingType,
            forecastType: forecastType,
            ensembleMemberNumber: memberNo,
            totalEnsembleMembers: totalEnsemble.HasValue ? (int)totalEnsemble.Value : null,
            parameter: parameter,
            level: level,
            time: timeMetadata,
            grid: grid,
            minValue: minVal,
            maxValue: maxVal,
            averageValue: avgVal,
            validPointCount: (int)validCount);
    }

    private void CacheRawMessageBytes(IntPtr handle, string fieldId)
    {
        if (EcCodesNative.codes_get_message(handle, out IntPtr msgPtr, out nuint msgLen) == 0 &&
            msgPtr != IntPtr.Zero &&
            msgLen > 0)
        {
            byte[] copy = new byte[(int)msgLen];
            Marshal.Copy(msgPtr, copy, 0, copy.Length);
            _rawMessageCache[fieldId] = copy;
        }
    }

    private byte[] GetOrLoadRawMessageBytes(ForecastField field)
    {
        if (_rawMessageCache.TryGetValue(field.FieldId, out byte[]? cached))
        {
            return cached;
        }

        DecodeFileMetadata(field.SourceFilePath);
        if (_rawMessageCache.TryGetValue(field.FieldId, out cached))
        {
            return cached;
        }

        throw new InvalidOperationException($"Raw GRIB message bytes for FieldId='{field.FieldId}' could not be loaded.");
    }

    private static int ParseStepHours(IntPtr handle, string stepRange)
    {
        if (EcCodesNative.TryGetLong(handle, "endStep", out long endStep))
        {
            return (int)endStep;
        }

        if (EcCodesNative.TryGetLong(handle, "step", out long step))
        {
            return (int)step;
        }

        string lastPart = stepRange.Contains('-')
            ? stepRange.Split('-', StringSplitOptions.RemoveEmptyEntries).Last()
            : stepRange;

        return int.TryParse(lastPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)
            ? parsed
            : 0;
    }

    private static DateTimeOffset ParseGribDateTimeUtc(long dataDate, long dataTime)
    {
        int year = (int)(dataDate / 10000);
        int month = (int)((dataDate % 10000) / 100);
        int day = (int)(dataDate % 100);

        int hour = (int)(dataTime / 100);
        int minute = (int)(dataTime % 100);

        if (year < 1900 || month is < 1 or > 12 || day is < 1 or > 31)
        {
            return DateTimeOffset.UtcNow.Date;
        }

        return new DateTimeOffset(year, month, day, Math.Clamp(hour, 0, 23), Math.Clamp(minute, 0, 59), 0, TimeSpan.Zero);
    }
}
