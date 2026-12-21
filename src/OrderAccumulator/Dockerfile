# Local development image for the OrderAccumulator (build context: repository root).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY global.json ./
COPY src/OrderAccumulator/OrderAccumulator.csproj src/OrderAccumulator/
RUN dotnet restore src/OrderAccumulator/OrderAccumulator.csproj
COPY src/OrderAccumulator/ src/OrderAccumulator/
RUN dotnet publish src/OrderAccumulator/OrderAccumulator.csproj -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# FIX session store: a new named volume mounted here inherits this owner.
RUN mkdir fix-store && chown $APP_UID fix-store
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "OrderAccumulator.dll"]
