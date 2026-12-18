# Same stage names as in the API's Dockerfile, see the note there

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS base
WORKDIR /app
USER $APP_UID

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first so the package layer is cached until a project file changes
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/ShopFloor.Contracts/ShopFloor.Contracts.csproj src/ShopFloor.Contracts/
COPY src/ShopFloor.Simulator/ShopFloor.Simulator.csproj src/ShopFloor.Simulator/
RUN dotnet restore src/ShopFloor.Simulator/ShopFloor.Simulator.csproj

COPY src/ src/
RUN dotnet publish src/ShopFloor.Simulator/ShopFloor.Simulator.csproj --configuration Release --no-restore --output /app/publish

FROM base AS final
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "ShopFloor.Simulator.dll"]
