# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Сначала копируем только описание зависимостей, чтобы слой restore
# переиспользовался при изменении исходного кода.
COPY Directory.Build.props ./
COPY .editorconfig ./
COPY src/ChatApi/ChatApi.csproj src/ChatApi/
COPY src/ChatApi/packages.lock.json src/ChatApi/
RUN dotnet restore src/ChatApi/ChatApi.csproj --locked-mode

# physical-schema.sql встроен в сборку как EmbeddedResource.
COPY docs/data/physical-schema.sql docs/data/physical-schema.sql
COPY src/ChatApi/ src/ChatApi/
RUN dotnet publish src/ChatApi/ChatApi.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app ./

# Приложение не работает под root; каталог keys должен быть доступен для записи.
RUN useradd --system --create-home --uid 1001 appuser \
    && mkdir -p /app/keys \
    && chown -R appuser:appuser /app

USER appuser

ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_gcServer=0 \
    DOTNET_EnableDiagnostics=0

EXPOSE 8080

HEALTHCHECK --interval=15s --timeout=5s --retries=6 --start-period=40s \
    CMD curl -fsS http://127.0.0.1:8080/health || exit 1

ENTRYPOINT ["dotnet", "ChatApi.dll"]
