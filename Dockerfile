# Multi-stage build for the Talent Acquisition Platform (not exercised in the authoring environment: build it once in staging).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props ./
COPY src/ src/
RUN dotnet publish src/TalentAcquisition.Web/TalentAcquisition.Web.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
# Uploaded CVs/videos live on a mounted volume, never inside the image and never under wwwroot.
RUN mkdir -p /data/uploads /data/keys && chown -R app:app /data
USER app
ENV ASPNETCORE_URLS=http://+:8080 \
    FileStorage__RootPath=/data/uploads \
    DataProtection__KeysPath=/data/keys \
    ASPNETCORE_ENVIRONMENT=Production
COPY --from=build /app/publish .
EXPOSE 8080
ENTRYPOINT ["dotnet", "TalentAcquisition.Web.dll"]
