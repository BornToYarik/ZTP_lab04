# ZTP Lab 04 — Numerical Weather Prediction REST API (`ecCodes` / NOAA GFS & ECMWF IFS)

A cross-platform **Clean Architecture** project implemented in **.NET 9 (C# / ASP.NET Core)** with native **C/C++ `ecCodes 2.38.3`** and **`libaec 1.1.3`** compiled from source for both **Windows (`win-x64`)** and **Linux (`linux-x64`)**.

The system decodes real-world **WMO FM-92 GRIB2** meteorological files from the **NOAA Global Forecast System (`GFS` & `GEFS`)** and the **ECMWF Integrated Forecasting System (`IFS oper` & `IFS enfo`)**, organizes them into a polymorphic Object-Oriented domain structure supporting both **Deterministic** and **Ensemble (*prognozy wiązkowe*)** forecasts, and exposes them via a **REST API**.

---

## 1. Grading Requirements Coverage (Target: 4.0)

| Grade | Requirement | Implementation Status & Location |
| :---: | :--- | :--- |
| **3.0** | **Compilation of `ecCodes` on Windows and Linux** + **REST API** enabling reading of individual prognostic fields from **GFS** and **ECMWF IFS** | **Done**: Compiled `ecCodes 2.38.3` + `libaec 1.1.3` for Windows (`native/win-x64/bin/libeccodes.dll`) and Linux (`native/linux-x64/lib/libeccodes.so`). P/Invoke interop in `EcCodesNative.cs` & `EcCodesGribFieldDecoder.cs`. REST endpoints in `FieldsController.cs` & `ForecastsController.cs`. |
| **+0.5** | **Proper Object-Oriented data structure** for organizing numerical weather prediction (NWP) data | **Done**: Abstract aggregate root `NumericalWeatherForecast` with concrete derived aggregates `DeterministicForecast` and `EnsembleForecast`, entity `ForecastField`, and immutable value objects (`GeoCoordinate`, `GridDefinition`, `VerticalLevel`, `MeteorologicalParameter`, `ForecastTimeMetadata`, `GridPointValue`). |
| **+0.5** | **Support for Ensemble Forecasts (*obsługa prognoz wiązkowych*)** | **Done**: `EnsembleForecast` aggregate groups control (`cf`, member `0`) and perturbed (`pf`, members `1..N`) realizations for **NOAA GEFS** and **ECMWF IFS `enfo`**, computing ensemble mean, spread (standard deviation), min/max, quantiles (`P10`, `P50`, `P90`), and threshold exceedance probabilities (`GET /api/ensemble/bundles`). |
| **-1.0** | **Adherence to SOLID, DRY, KISS** | **Done**: Strict separation into `Domain`, `Application`, `Infrastructure`, and `Api` layers; Dependency Inversion via `IGribFieldDecoder` and `IForecastCatalog`; zero duplicated parsing logic. |

---

## 2. Technologies Used

* **Native Meteorological Engine (C / C++17)**:
  * **[ecCodes 2.38.3](https://sites.ecmwf.int/docs/eccodes/)** — ECMWF's official WMO GRIB1/GRIB2 decoding and spatial nearest-neighbour (`codes_grib_nearest_find`) library, compiled from source via **CMake** and **Ninja**.
  * **[libaec 1.1.3](https://github.com/MathisRosenhauer/libaec)** — Adaptive Entropy Coding library providing WMO GRIB2 **CCSDS (`grid_ccsds`)** decompression required to decode official **ECMWF IFS** open data files.
  * **Windows Toolchain**: MinGW-w64 GCC/G++ 14.2.0 (UCRT x86_64) + CMake 3.30 + Ninja (`native/win-x64/bin/libeccodes.dll` & `libaec.dll`).
  * **Linux Toolchain**: GCC/G++ 15.2.0 (Ubuntu WSL2 x86_64) + CMake + Ninja (`native/linux-x64/lib/libeccodes.so` & `libaec.so`).
* **Backend & Interop (.NET 9 / C# 13)**:
  * **Cross-Platform P/Invoke (`System.Runtime.InteropServices`)**: Uses `NativeLibrary.SetDllImportResolver`, `CLong`, `CULong`, and `nuint` so the exact same managed assembly invokes `libeccodes.dll` on Windows (64-bit LLP64 ABI) and `libeccodes.so` on Linux (64-bit LP64 ABI) without recompilation.
  * **ASP.NET Core 9.0 Web API**: RESTful controllers with OpenAPI / Swagger UI (`/swagger`).
  * **Structured Process Logging (`ILogger` + `InMemoryProcessLogSink`)**: Logs every native library initialization, GRIB message decode, spatial grid read, and ensemble aggregation in English to Console, `logs/process-execution.log`, and `GET /api/diagnostics/logs`.
* **Automated Testing**:
  * **xUnit (`ZtpLab04.UnitTests`)**: Integration and unit tests verifying native P/Invoke calls, real GFS & ECMWF IFS `.grib2` decoding, domain invariants, nearest-point queries, and ensemble statistics.

---

## 3. Project Structure

```text
ZTP_lab04/
├── ZTP_lab04.sln                                # .NET 9 Solution
├── Dockerfile                                   # Linux container build & runtime definition
├── docker-compose.yml                           # Docker Compose orchestration
├── README.md                                    # Project overview, structure, and usage guide
├── ARCHITECTURE_AND_CHANGELOG.md                # Detailed architecture, SOLID analysis, and process changelog
├── scripts/
│   ├── build-eccodes-windows.ps1                # Reproducible Windows x64 CMake build script for libaec & ecCodes
│   └── build-eccodes-linux.sh                   # Reproducible Linux x64 CMake build script for libaec & ecCodes
├── native/
│   ├── win-x64/
│   │   ├── bin/                                 # Compiled Windows binaries (libeccodes.dll, libaec.dll, grib_ls.exe, codes_info.exe, ...)
│   │   ├── include/                             # C headers (eccodes.h, grib_api.h, libaec.h)
│   │   └── share/eccodes/definitions/           # WMO GRIB1/GRIB2 & ECMWF definition tables
│   └── linux-x64/
│       ├── bin/                                 # Compiled Linux CLI tools (grib_ls, codes_info, grib_dump, ...)
│       ├── lib/                                 # Compiled Linux shared libraries (libeccodes.so, libaec.so.0.1.3)
│       └── include/                             # Linux C headers
├── data/
│   └── grib/                                    # Real downloaded GRIB2 datasets (57 messages total):
│       ├── gfs_0p25_det_f000.grib2              # NOAA GFS 0.25° Deterministic (+0h analysis: 2t, 2r, 10u, 10v, prmsl, 850hPa t/r/u/v)
│       ├── gfs_0p25_det_f006.grib2              # NOAA GFS 0.25° Deterministic (+6h forecast)
│       ├── gfs_gefs_ensemble_f006.grib2         # NOAA GEFS 0.50° Ensemble (+6h: control gec00 + perturbed members gep01..gep05)
│       ├── ecmwf_ifs_oper_f006.grib2            # ECMWF IFS 0.25° Deterministic oper (+6h: 2t, 10u, 10v, msl, tp — grid_ccsds)
│       └── ecmwf_ifs_enfo_ensemble_f006.grib2   # ECMWF IFS 0.25° Ensemble enfo (+6h: perturbed members 1..5 for 2t & msl — grid_ccsds)
├── src/
│   ├── ZtpLab04.Domain/                         # Pure OOP Domain Layer (Zero external dependencies)
│   │   ├── Aggregates/
│   │   │   ├── NumericalWeatherForecast.cs      # Abstract base aggregate root for NWP forecast runs
│   │   │   ├── DeterministicForecast.cs         # Concrete aggregate root for deterministic NWP runs
│   │   │   └── EnsembleForecast.cs              # Concrete aggregate root for ensemble bundles (prognozy wiązkowe)
│   │   ├── Entities/
│   │   │   └── ForecastField.cs                 # Single decoded prognostic field entity (one GRIB message)
│   │   ├── Enums/
│   │   │   ├── WeatherModelType.cs              # Gfs, EcmwfIfs, Unknown + WMO centre classifier
│   │   │   └── ForecastType.cs                  # Deterministic, EnsembleControl (cf), EnsemblePerturbed (pf)
│   │   ├── Ports/
│   │   │   └── IDomainPorts.cs                  # IGribFieldDecoder and IForecastCatalog interfaces (DIP)
│   │   └── ValueObjects/
│   │       ├── GeoCoordinate.cs                 # WGS84 coordinate with Haversine distance & bounding-box logic
│   │       └── ForecastMetadataValueObjects.cs  # GridDefinition, VerticalLevel, MeteorologicalParameter, ForecastTimeMetadata, GridPointValue
│   ├── ZtpLab04.Application/                    # Application Use Cases & DTO Layer
│   │   ├── Dtos/
│   │   │   └── ForecastDtos.cs                  # Immutable REST response records
│   │   ├── Logging/
│   │   │   └── IProcessLogSink.cs               # Process execution log sink abstraction
│   │   └── Services/
│   │       └── ForecastApplicationService.cs    # Orchestrates field queries, spatial lookups, and ensemble bundle statistics
│   ├── ZtpLab04.Infrastructure/                 # Native Interop & Repository Layer
│   │   ├── Interop/
│   │   │   └── EcCodesNative.cs                 # Cross-platform P/Invoke bindings to libeccodes.dll / libeccodes.so
│   │   ├── Decoding/
│   │   │   └── EcCodesGribFieldDecoder.cs       # Decodes GRIB2 metadata, grid arrays, and nearest points via ecCodes
│   │   ├── Repositories/
│   │   │   └── InMemoryForecastCatalog.cs       # Indexes fields into DeterministicForecast & EnsembleForecast aggregates
│   │   └── Logging/
│   │       └── InMemoryProcessLogSink.cs        # Thread-safe ring-buffer & file logger in English
│   └── ZtpLab04.Api/                            # ASP.NET Core 9.0 REST API Layer
│       ├── Controllers/
│       │   ├── DiagnosticsController.cs         # GET /api/diagnostics, GET /api/diagnostics/logs
│       │   ├── ForecastsController.cs           # GET /api/forecasts, GET /api/forecasts/{id}, GET /api/forecasts/point
│       │   ├── FieldsController.cs              # GET /api/fields, GET /api/fields/{id}, /grid, /nearest
│       │   └── EnsembleController.cs            # GET /api/ensemble/bundles
│       ├── Program.cs                           # DI wiring, startup GRIB catalog indexing, Swagger setup
│       └── ZtpLab04.Api.http                    # 12 ready-to-run HTTP test scenarios
└── tests/
    └── ZtpLab04.UnitTests/
        └── EcCodesAndDomainTests.cs             # Automated xUnit tests verifying native ecCodes & domain logic
```

---

## 4. Quick Start & Running the Project

### 4.1. Run Automated Unit & Integration Tests
```powershell
dotnet test ZTP_lab04.sln
```

### 4.2. Start the REST API Server
```powershell
dotnet run --project src/ZtpLab04.Api/ZtpLab04.Api.csproj
```
Then open Swagger UI at: **`http://localhost:5140/swagger`** (or execute the requests in `src/ZtpLab04.Api/ZtpLab04.Api.http`).

### 4.3. Key REST API Endpoints

* `GET /api/diagnostics` — Displays loaded native `ecCodes` version (`2.38.3`), OS platform, native library path, definitions path, and total indexed GFS & ECMWF IFS fields.
* `GET /api/diagnostics/logs` — Returns full English process execution logs.
* `GET /api/forecasts` — Lists organized `DeterministicForecast` and `EnsembleForecast` aggregates for `Gfs` and `EcmwfIfs`.
* `GET /api/fields?model=EcmwfIfs&shortName=2t` — Filters individual prognostic fields by model, category, parameter (`2t`, `msl`, `prmsl`, `10u`, `10v`, `tp`, `t`, `r`, `u`, `v`), vertical level, step, or ensemble member.
* `GET /api/fields/{fieldId}/grid?minLat=49&maxLat=55&minLon=14&maxLon=24.5&maxPoints=100` — Decodes spatial grid coordinates and values `(lat, lon, value)` via `codes_grib_get_data`.
* `GET /api/fields/{fieldId}/nearest?latitude=52.2297&longitude=21.0122` — Finds the nearest grid point and value for any geographic coordinate (e.g., Warsaw) using `codes_grib_nearest_find`.
* `GET /api/forecasts/point?latitude=52.2297&longitude=21.0122&stepHours=6` — Returns a complete multi-parameter weather profile at a coordinate across GFS and ECMWF IFS.
* `GET /api/ensemble/bundles?model=Gfs&shortName=2t&latitude=52.2297&longitude=21.0122&threshold=273.15` — Computes **Ensemble Forecast Bundle (*prognoza wiązkowa*)** statistics across all ensemble members: control value, perturbed member values, ensemble mean, spread (standard deviation), min, max, quantiles (`P10`, `P50`, `P90`), and probability of exceeding the threshold.
