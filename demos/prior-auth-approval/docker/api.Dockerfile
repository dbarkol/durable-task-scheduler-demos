# PriorAuth.Api — REST BFF / DTS client.
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY dotnet/ ./
RUN dotnet restore src/PriorAuth.Api/PriorAuth.Api.csproj \
 && dotnet publish src/PriorAuth.Api/PriorAuth.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app ./
ENV ASPNETCORE_URLS=http://0.0.0.0:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "PriorAuth.Api.dll"]
