FROM --platform=linux/amd64 mcr.microsoft.com/dotnet/sdk:10.0-noble-aot AS build
WORKDIR /src

COPY src/ModemExporter/ModemExporter.csproj src/ModemExporter/
RUN dotnet restore src/ModemExporter/ModemExporter.csproj -r linux-x64
COPY src/ModemExporter/ src/ModemExporter/
RUN dotnet publish src/ModemExporter/ModemExporter.csproj -c Release -r linux-x64 \
    --self-contained true --no-restore -o /out

FROM --platform=linux/amd64 mcr.microsoft.com/dotnet/runtime-deps:10.0-noble-chiseled-aot AS runtime
WORKDIR /app
COPY --from=build /out/ ./
USER $APP_UID
EXPOSE 9467
ENTRYPOINT ["./ModemExporter"]
