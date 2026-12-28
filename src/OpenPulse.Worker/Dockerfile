# ==============================================================================
# OpenPulse.Worker — Multi-Stage Production Dockerfile (.NET 10 Alpine, Non-Root)
# ==============================================================================

FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine AS build
WORKDIR /src

# Copy project files first to maximize Docker NuGet restore layer caching.
COPY src/OpenPulse.Domain/OpenPulse.Domain.csproj src/OpenPulse.Domain/
COPY src/OpenPulse.Application/OpenPulse.Application.csproj src/OpenPulse.Application/
COPY src/OpenPulse.Infrastructure/OpenPulse.Infrastructure.csproj src/OpenPulse.Infrastructure/
COPY src/OpenPulse.Worker/OpenPulse.Worker.csproj src/OpenPulse.Worker/

RUN dotnet restore src/OpenPulse.Worker/OpenPulse.Worker.csproj

# Copy source code and publish Release build.
COPY src/OpenPulse.Domain/ src/OpenPulse.Domain/
COPY src/OpenPulse.Application/ src/OpenPulse.Application/
COPY src/OpenPulse.Infrastructure/ src/OpenPulse.Infrastructure/
COPY src/OpenPulse.Worker/ src/OpenPulse.Worker/

RUN dotnet publish src/OpenPulse.Worker/OpenPulse.Worker.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/runtime:10.0-alpine AS runtime
RUN apk add --no-cache krb5-libs
WORKDIR /app

COPY --from=build /app/publish ./

ENV DOTNET_ENVIRONMENT=Production \
    DOTNET_EnableDiagnostics=0

# Run as the built-in unprivileged .NET 'app' user ($APP_UID = 1654).
USER $APP_UID

ENTRYPOINT ["dotnet", "OpenPulse.Worker.dll"]
