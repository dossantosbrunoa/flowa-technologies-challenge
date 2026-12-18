# Local development image for the OrderGenerator API (build context: repository root).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY global.json ./
COPY src/OrderGenerator/OrderGenerator.csproj src/OrderGenerator/
RUN dotnet restore src/OrderGenerator/OrderGenerator.csproj
COPY src/OrderGenerator/ src/OrderGenerator/
RUN dotnet publish src/OrderGenerator/OrderGenerator.csproj -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# FIX session store: a new named volume mounted here inherits this owner.
RUN mkdir fix-store && chown $APP_UID fix-store
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "OrderGenerator.dll"]
