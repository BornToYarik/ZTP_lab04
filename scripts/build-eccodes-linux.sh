#!/usr/bin/env bash
# Shell script to compile libaec and ecCodes 2.38.3 from source on Linux (x64)
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
NATIVE_DIR="${ROOT_DIR}/native"
INSTALL_DIR="${NATIVE_DIR}/linux-x64"

echo "[1/4] Cloning libaec v1.1.3 and ecCodes 2.38.3 if not present..."
if [ ! -d "${NATIVE_DIR}/libaec-src" ]; then
    git clone --depth 1 --branch v1.1.3 https://github.com/MathisRosenhauer/libaec.git "${NATIVE_DIR}/libaec-src"
fi
if [ ! -d "${NATIVE_DIR}/eccodes-src" ]; then
    git clone --depth 1 --branch 2.38.3 https://github.com/ecmwf/eccodes.git "${NATIVE_DIR}/eccodes-src"
fi

echo "[2/4] Building and installing libaec (CCSDS GRIB2 compression) for Linux x64..."
cmake -S "${NATIVE_DIR}/libaec-src" -B /tmp/build-libaec-linux -G Ninja \
    -DCMAKE_BUILD_TYPE=Release \
    -DCMAKE_INSTALL_PREFIX="${INSTALL_DIR}" \
    -DBUILD_TESTING=OFF
cmake --build /tmp/build-libaec-linux --target install

echo "[3/4] Configuring and compiling ecCodes 2.38.3 for Linux x64..."
cmake -S "${NATIVE_DIR}/eccodes-src" -B /tmp/build-eccodes-linux -G Ninja \
    -DCMAKE_BUILD_TYPE=Release \
    -DCMAKE_INSTALL_PREFIX="${INSTALL_DIR}" \
    -DCMAKE_PREFIX_PATH="${INSTALL_DIR}" \
    -DENABLE_FORTRAN=OFF \
    -DENABLE_NETCDF=OFF \
    -DENABLE_JPG=OFF \
    -DENABLE_PNG=OFF \
    -DENABLE_AEC=ON \
    -DENABLE_PYTHON=OFF \
    -DENABLE_TESTS=OFF \
    -DENABLE_EXAMPLES=OFF \
    -DENABLE_MEMFS=OFF
cmake --build /tmp/build-eccodes-linux --target install -j "$(nproc)"

echo "[4/4] Verifying Linux ecCodes build..."
LD_LIBRARY_PATH="${INSTALL_DIR}/lib" "${INSTALL_DIR}/bin/codes_info"
