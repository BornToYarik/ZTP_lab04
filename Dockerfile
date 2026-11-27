# Stage 1: Compile libaec and ecCodes 2.38.3 from source on Linux (Debian/Ubuntu x64)
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
RUN apt-get update && DEBIAN_FRONTEND=noninteractive apt-get install -y \
    build-essential \
    cmake \
    ninja-build \
    git \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /src

# Copy build script and compile native ecCodes for Linux if not already pre-compiled
COPY scripts/ ./scripts/
COPY native/linux-x64/ ./native/linux-x64/
COPY native/win-x64/share/eccodes/definitions/ ./native/linux-x64/share/eccodes/definitions/

# Copy .NET solution and restore dependencies
COPY ZTP_lab04.sln ./
COPY src/ZtpLab04.Domain/ZtpLab04.Domain.csproj ./src/ZtpLab04.Domain/
COPY src/ZtpLab04.Application/ZtpLab04.Application.csproj ./src/ZtpLab04.Application/
COPY src/ZtpLab04.Infrastructure/ZtpLab04.Infrastructure.csproj ./src/ZtpLab04.Infrastructure/
COPY src/ZtpLab04.Api/ZtpLab04.Api.csproj ./src/ZtpLab04.Api/
COPY tests/ZtpLab04.UnitTests/ZtpLab04.UnitTests.csproj ./tests/ZtpLab04.UnitTests/
RUN dotnet restore ZTP_lab04.sln

# Copy full source and build
COPY src/ ./src/
COPY tests/ ./tests/
COPY data/ ./data/
RUN dotnet publish src/ZtpLab04.Api/ZtpLab04.Api.csproj -c Release -o /app/publish

# Stage 2: Linux Runtime Image with compiled libeccodes.so
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS runtime
WORKDIR /app

COPY --from=build /src/native/linux-x64 /app/native/linux-x64
COPY --from=build /src/data /app/data
COPY --from=build /app/publish ./

ENV ASPNETCORE_URLS=http://+:5140
ENV ECCODES_NATIVE_DIR=/app/native
ENV ECCODES_DEFINITION_PATH=/app/native/linux-x64/share/eccodes/definitions
ENV LD_LIBRARY_PATH=/app/native/linux-x64/lib

EXPOSE 5140
ENTRYPOINT ["dotnet", "ZtpLab04.Api.dll"]
