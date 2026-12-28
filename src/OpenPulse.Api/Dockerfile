# ==============================================================================
# OpenPulse.Api — Multi-Stage Production Dockerfile (.NET 10 Alpine, Non-Root)
# ==============================================================================

FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine AS build
WORKDIR /src

# Copy project files first to maximize Docker NuGet restore layer caching.
COPY src/OpenPulse.Domain/OpenPulse.Domain.csproj src/OpenPulse.Domain/
COPY src/OpenPulse.Application/OpenPulse.Application.csproj src/OpenPulse.Application/
COPY src/OpenPulse.Infrastructure/OpenPulse.Infrastructure.csproj src/OpenPulse.Infrastructure/
COPY src/OpenPulse.Api/OpenPulse.Api.csproj src/OpenPulse.Api/

RUN dotnet restore src/OpenPulse.Api/OpenPulse.Api.csproj

# Copy source code and publish Release build.
COPY src/OpenPulse.Domain/ src/OpenPulse.Domain/
COPY src/OpenPulse.Application/ src/OpenPulse.Application/
COPY src/OpenPulse.Infrastructure/ src/OpenPulse.Infrastructure/
COPY src/OpenPulse.Api/ src/OpenPulse.Api/

RUN dotnet publish src/OpenPulse.Api/OpenPulse.Api.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine AS runtime
RUN apk add --no-cache krb5-libs
WORKDIR /app

COPY --from=build /app/publish ./

ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_EnableDiagnostics=0

EXPOSE 8080

# Run as the built-in unprivileged .NET 'app' user ($APP_UID = 1654).
USER $APP_UID

HEALTHCHECK --interval=15s --timeout=5s --start-period=20s --retries=3 \
    CMD wget -qO- http://127.0.0.1:8080/health || exit 1

ENTRYPOINT ["dotnet", "OpenPulse.Api.dll"]
