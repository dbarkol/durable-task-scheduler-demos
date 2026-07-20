# PriorAuth.Worker — hosts the orchestrator + activities.
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY dotnet/ ./
RUN dotnet restore src/PriorAuth.Worker/PriorAuth.Worker.csproj \
 && dotnet publish src/PriorAuth.Worker/PriorAuth.Worker.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/runtime:8.0
WORKDIR /app
COPY --from=build /app ./
ENTRYPOINT ["dotnet", "PriorAuth.Worker.dll"]
