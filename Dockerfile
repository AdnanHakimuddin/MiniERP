# ---- build ----
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Copy project files first so the restore layer is cached until a dependency changes.
COPY Directory.Build.props ./
COPY src/MiniERP.Domain/MiniERP.Domain.csproj src/MiniERP.Domain/
COPY src/MiniERP.Application/MiniERP.Application.csproj src/MiniERP.Application/
COPY src/MiniERP.Infrastructure/MiniERP.Infrastructure.csproj src/MiniERP.Infrastructure/
COPY src/MiniERP.Api/MiniERP.Api.csproj src/MiniERP.Api/
RUN dotnet restore src/MiniERP.Api/MiniERP.Api.csproj

COPY src/ src/
RUN dotnet publish src/MiniERP.Api/MiniERP.Api.csproj -c Release -o /app/publish --no-restore

# ---- runtime ----
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080
RUN mkdir -p /app/logs && chown -R app:app /app/logs
COPY --from=build /app/publish .
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "MiniERP.Api.dll"]
