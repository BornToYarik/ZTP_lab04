# Architecture, Design Decisions & Process Log (`ZTP_lab04`)

This document describes the architectural patterns, native C/C++ compilation workflow, Object-Oriented domain structure, SOLID compliance, and chronological implementation log for **Zaawansowane Techniki Programowania (ZTP) — Lab 04 ("Jaka będzie pogoda?")**.

---

## 1. Chronological Process & Implementation Log

### [2026-11-27] Step 1 — Native Compilation of `libaec` and `ecCodes 2.38.3` on Windows (`win-x64`) and Linux (`linux-x64`)
* **Context**:
  * Numerical weather prediction centers (**NOAA NCEP** for GFS/GEFS and **ECMWF** for IFS) distribute forecast fields in the binary **WMO FM-92 GRIB edition 2 (`.grib2`)** format.
  * ECMWF IFS Open Data files use **CCSDS / Adaptive Entropy Coding (`grid_ccsds`)** compression, which requires **`libaec`** linked into **`ecCodes`**.
* **Actions Taken**:
  1. **Cloned Source Repositories**:
     * `libaec v1.1.3` (`https://github.com/MathisRosenhauer/libaec.git`)
     * `ecCodes 2.38.3` (`https://github.com/ecmwf/eccodes.git`)
  2. **Patched Windows MinGW-w64 Compatibility in `ecCodes`**:
     * Guarded MSVC-only compiler flags (`/D_CRT_SECURE_NO_WARNINGS`, `/D_CRT_NONSTDC_NO_DEPRECATE`, `/wd4267`) inside `if( MSVC )` in `CMakeLists.txt` and added `-Wno-narrowing` for GCC C++17 on Windows LLP64 (`sizeof(long) == 4`).
     * Updated `src/eccodes_windef.h` from `#if defined(_WIN32) && defined(_MSC_VER)` to `#if defined(_WIN32)` so `ECCODES_ON_WINDOWS` is consistently defined across both MSVC and MinGW-w64 (ensuring semicolon path delimiters `;` for `ECCODES_DEFINITION_PATH` and binary file mode `_O_BINARY` on Windows).
  3. **Compiled Windows x64 Binaries (`native/win-x64`)**:
     * Built `libaec.dll` and `libeccodes.dll` + 35 CLI tools (`codes_info.exe`, `grib_ls.exe`, `grib_dump.exe`, `grib_get_data.exe`, etc.) using CMake 3.30.4, Ninja, and MinGW-w64 GCC/G++ 14.2.0.
     * Bundled runtime dependencies (`libaec.dll`, `libstdc++-6.dll`, `libgcc_s_seh-1.dll`, `libwinpthread-1.dll`) in `native/win-x64/bin` so the Windows build is 100% self-contained.
  4. **Compiled Linux x64 Binaries (`native/linux-x64`)**:
     * Built `libaec.so.0.1.3` and `libeccodes.so` + CLI tools (`codes_info`, `grib_ls`, `grib_dump`, `grib_get_data`, etc.) inside Ubuntu WSL2 (Linux kernel 6.18 x86_64) using CMake, Ninja, and GCC/G++ 15.2.0.
  5. **Created Reproducible Build Scripts & Container Definition**:
     * `scripts/build-eccodes-windows.ps1`
     * `scripts/build-eccodes-linux.sh`
     * `Dockerfile` and `docker-compose.yml`

### [2026-11-27] Step 2 — Acquisition of Real GFS & ECMWF IFS (Deterministic and Ensemble) GRIB2 Datasets
* **Actions Taken**:
  1. **NOAA GFS `0.25°` Deterministic Forecast (`gfs_0p25_det_f000.grib2`, `gfs_0p25_det_f006.grib2`)**:
     * Downloaded from NOAA NOMADS (`https://nomads.ncep.noaa.gov/gribfilter.php?ds=gfs_0p25`).
     * Contains 18 messages across analysis (`+0h`) and `+6h` forecast step: `2t` (2m temperature), `2r` (2m relative humidity), `10u` & `10v` (10m wind components), `prmsl` (pressure reduced to MSL), and 850 hPa isobaric `t`, `r`, `u`, `v`.
  2. **NOAA GEFS `0.50°` Ensemble Forecast (`gfs_gefs_ensemble_f006.grib2`)**:
     * Downloaded from NOAA NOMADS GEFS filter (`gec00` control member + `gep01..gep05` perturbed members).
     * Contains 24 messages (6 ensemble members × 4 parameters: `2t`, `10u`, `10v`, `prmsl`).
  3. **ECMWF IFS `0.25°` Deterministic Operational Forecast (`ecmwf_ifs_oper_f006.grib2`)**:
     * Downloaded from ECMWF Open Data (`https://data.ecmwf.int/forecasts/`) using `.index` byte-range requests.
     * Contains 5 global `0.25°` (`1440 × 721` = `1,038,240` grid points per field) CCSDS-compressed messages: `2t`, `10u`, `10v`, `msl`, `tp`.
  4. **ECMWF IFS `0.25°` Ensemble Forecast (`ecmwf_ifs_enfo_ensemble_f006.grib2`)**:
     * Downloaded from ECMWF Open Data `enfo` directory (`20261126000000-6h-enfo-ef.grib2`).
     * Contains 10 global `0.25°` CCSDS-compressed ensemble messages (perturbed members `1..5` for `2t` and `msl`).

### [2026-11-27] Step 3 — Cross-Platform .NET 9 P/Invoke Interop & OOP Domain Architecture
* **Actions Taken**:
  1. Implemented `EcCodesNative.cs` using `System.Runtime.InteropServices.CLong`, `CULong`, and `nuint` to handle the C `long` size difference between 64-bit Windows (`4 bytes`, LLP64) and 64-bit Linux (`8 bytes`, LP64).
  2. Implemented `EcCodesGribFieldDecoder.cs` utilizing `codes_grib_handle_new_from_multi_message` and `codes_handle_new_from_message` (eliminating cross-CRT `FILE*` pointer issues), `codes_grib_get_data`, and `codes_grib_nearest_find`.
  3. Designed the OOP Domain Layer in `ZtpLab04.Domain` (`NumericalWeatherForecast`, `DeterministicForecast`, `EnsembleForecast`, `EnsembleMember`, `EnsembleBundleStatistics`, `ForecastField`, and Value Objects).
  4. Implemented the REST API in `ZtpLab04.Api` and automated xUnit test suite in `ZtpLab04.UnitTests`.

---

## 2. Object-Oriented Data Structure & SOLID Principles Analysis

### 2.1. Object-Oriented Hierarchy for Numerical Weather Prediction (+0.5 Grade Requirement)

```mermaid
classDiagram
    class NumericalWeatherForecast {
        <<abstract>>
        +string ForecastId
        +WeatherModelType Model
        +string OriginatingCentreCode
        +DateTimeOffset ReferenceTimeUtc
        +ForecastCategory Category*
        +IReadOnlyList~ForecastField~ Fields
        +AddField(ForecastField field)
        +GetAvailableParameters() IReadOnlyList~MeteorologicalParameter~
        +GetAvailableLevels() IReadOnlyList~VerticalLevel~
        +GetAvailableStepsHours() IReadOnlyList~int~
        +FindFields(...) IReadOnlyList~ForecastField~
        #ValidateFieldCompatibility(ForecastField field)*
        #OnFieldAdded(ForecastField field)*
    }

    class DeterministicForecast {
        +ForecastCategory Category = Deterministic
        +TryGetField(shortName, levelType, level, stepHours) ForecastField
    }

    class EnsembleForecast {
        +ForecastCategory Category = Ensemble
        +IReadOnlyCollection~EnsembleMember~ Members
        +int MemberCount
        +GetEnsembleBundleFields(...) IReadOnlyList~ForecastField~
        +ComputeStatistics(field, memberValues, threshold)$ EnsembleBundleStatistics
    }

    class EnsembleMember {
        +int MemberNumber
        +bool IsControlForecast
        +ForecastType ForecastType
        +IReadOnlyList~ForecastField~ Fields
    }

    class ForecastField {
        +string FieldId
        +WeatherModelType Model
        +ForecastType ForecastType
        +int? EnsembleMemberNumber
        +MeteorologicalParameter Parameter
        +VerticalLevel Level
        +ForecastTimeMetadata Time
        +GridDefinition Grid
        +double MinValue
        +double MaxValue
        +double AverageValue
    }

    NumericalWeatherForecast <|-- DeterministicForecast
    NumericalWeatherForecast <|-- EnsembleForecast
    EnsembleForecast *-- EnsembleMember
    NumericalWeatherForecast o-- ForecastField
    EnsembleMember o-- ForecastField
```

### 2.2. Compliance with SOLID, DRY, and KISS

1. **Single Responsibility Principle (SRP)**:
   * `EcCodesNative` is solely responsible for dynamic library loading and raw C ABI P/Invoke calls.
   * `EcCodesGribFieldDecoder` is solely responsible for translating native `codes_handle*` key-value pairs and spatial arrays into domain objects.
   * `NumericalWeatherForecast` (`DeterministicForecast` / `EnsembleForecast`) is solely responsible for domain invariants, logical indexing of forecast fields, and ensemble statistical calculations.
   * `ForecastApplicationService` orchestrates use-case queries and maps domain entities to immutable DTOs.
   * Controllers (`FieldsController`, `ForecastsController`, `EnsembleController`, `DiagnosticsController`) only handle HTTP routing and status codes.
2. **Open-Closed Principle (OCP) & Liskov Substitution Principle (LSP)**:
   * `NumericalWeatherForecast` defines a template method `AddField(ForecastField)` that delegates invariant validation (`ValidateFieldCompatibility`) and indexing (`OnFieldAdded`) to subclasses (`DeterministicForecast`, `EnsembleForecast`). New forecast categories (e.g., `ClimateReanalysisForecast`) can be added by extending `NumericalWeatherForecast` without modifying existing catalog or query code.
3. **Interface Segregation Principle (ISP) & Dependency Inversion Principle (DIP)**:
   * High-level application logic depends only on narrow domain ports (`IGribFieldDecoder`, `IForecastCatalog`, `IProcessLogSink`) rather than concrete infrastructure classes.
4. **DRY & KISS**:
   * All coordinate normalization (`[0, 360]` to `[-180, 180]`), Haversine great-circle distance, and bounding-box checks are centralized once in `GeoCoordinate`.
   * Native `ecCodes` handles are managed deterministically inside `try / finally` blocks calling `codes_handle_delete` and `codes_grib_nearest_delete`.
