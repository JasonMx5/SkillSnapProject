FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY . .
RUN dotnet restore SkillSnap.sln
# Publish only the API project; because of the project reference, it automatically builds and embeds the client assets into wwwroot
RUN dotnet publish SkillSnap.Api/SkillSnap.Api.csproj \
    --configuration Release \
    --output /out/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

COPY --from=build /out/publish/ ./

ENV ASPNETCORE_HTTP_PORTS=10000
EXPOSE 10000

ENTRYPOINT ["sh", "-c", "dotnet SkillSnap.Api.dll --urls http://0.0.0.0:${PORT:-10000}"]