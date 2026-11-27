# PowerShell script to compile libaec and ecCodes 2.38.3 from source on Windows (x64)
$ErrorActionPreference = "Stop"

$RootDir = Split-Path -Parent $PSScriptRoot
$NativeDir = Join-Path $RootDir "native"
$InstallDir = Join-Path $NativeDir "win-x64"
$env:PATH = "C:\Program Files\Git\usr\bin;C:\Program Files\Git\bin;" + $env:PATH

Write-Host "[1/4] Cloning libaec v1.1.3 and ecCodes 2.38.3 if not present..."
if (-not (Test-Path "$NativeDir\libaec-src")) {
    git clone --depth 1 --branch v1.1.3 https://github.com/MathisRosenhauer/libaec.git "$NativeDir\libaec-src"
}
if (-not (Test-Path "$NativeDir\eccodes-src")) {
    git clone --depth 1 --branch 2.38.3 https://github.com/ecmwf/eccodes.git "$NativeDir\eccodes-src"
}

Write-Host "[2/4] Building and installing libaec (CCSDS GRIB2 compression) for Windows x64..."
cmake -S "$NativeDir\libaec-src" -B "$NativeDir\build-libaec-win" -G Ninja `
    -DCMAKE_BUILD_TYPE=Release `
    -DCMAKE_INSTALL_PREFIX="$($InstallDir -replace '\\','/')" `
    -DBUILD_TESTING=OFF
cmake --build "$NativeDir\build-libaec-win" --target install

Write-Host "[3/4] Configuring and compiling ecCodes 2.38.3 for Windows x64..."
cmake -S "$NativeDir\eccodes-src" -B "$NativeDir\build-eccodes-win" -G Ninja `
    -DBASH_EXE="C:/Program Files/Git/bin/bash.exe" `
    -DCMAKE_BUILD_TYPE=Release `
    -DCMAKE_INSTALL_PREFIX="$($InstallDir -replace '\\','/')" `
    -DCMAKE_PREFIX_PATH="$($InstallDir -replace '\\','/')" `
    -DENABLE_FORTRAN=OFF `
    -DENABLE_NETCDF=OFF `
    -DENABLE_JPG=OFF `
    -DENABLE_PNG=OFF `
    -DENABLE_AEC=ON `
    -DENABLE_PYTHON=OFF `
    -DENABLE_TESTS=OFF `
    -DENABLE_EXAMPLES=OFF `
    -DENABLE_MEMFS=OFF
cmake --build "$NativeDir\build-eccodes-win" --target install -j 8

Write-Host "[4/4] Verifying Windows ecCodes build..."
& "$InstallDir\bin\codes_info.exe"
