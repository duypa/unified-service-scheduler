# Build from the repository root: docker build -f src/UnifiedServiceScheduler.Api/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source

# Project files first, so packages are downloaded again only when they change.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/UnifiedServiceScheduler.Domain/*.csproj src/UnifiedServiceScheduler.Domain/
COPY src/UnifiedServiceScheduler.Application/*.csproj src/UnifiedServiceScheduler.Application/
COPY src/UnifiedServiceScheduler.Infrastructure/*.csproj src/UnifiedServiceScheduler.Infrastructure/
COPY src/UnifiedServiceScheduler.Api/*.csproj src/UnifiedServiceScheduler.Api/
RUN dotnet restore src/UnifiedServiceScheduler.Api

COPY src/ src/
RUN dotnet publish src/UnifiedServiceScheduler.Api --no-restore --configuration Release --output /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENTRYPOINT ["dotnet", "UnifiedServiceScheduler.Api.dll"]
