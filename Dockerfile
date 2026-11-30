FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY . .
RUN dotnet restore SkillSnap.sln
RUN dotnet publish SkillSnap.Client/SkillSnap.Client.csproj \
    --configuration Release \
    --no-restore \
    --output /out/client
RUN dotnet publish SkillSnap.Api/SkillSnap.Api.csproj \
    --configuration Release \
    --no-restore \
    --output /out/api

# Verify that ICU and WebAssembly assets were successfully compiled
RUN echo "=== Archivos ICU publicados ===" && \
    find /out/client/wwwroot -iname "*icudt*" -type f

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

COPY --from=build /out/api/ ./
COPY --from=build /out/client/wwwroot/ ./wwwroot/

ENV ASPNETCORE_HTTP_PORTS=10000
EXPOSE 10000

ENTRYPOINT ["sh", "-c", "dotnet SkillSnap.Api.dll --urls http://0.0.0.0:${PORT:-10000}"]