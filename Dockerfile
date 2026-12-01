# ── Build Stage ───────────────────────────────────────────────────────────────
# The build runs natively on the CI runner. The result is portable, so only the runtime stage is arm64.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore layer: only build config and project files, so source changes keep the NuGet cache
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY PubQuizCreator.Core/PubQuizCreator.Core.csproj PubQuizCreator.Core/
COPY PubQuizCreator.Data/PubQuizCreator.Data.csproj PubQuizCreator.Data/
COPY PubQuizCreator.Services/PubQuizCreator.Services.csproj PubQuizCreator.Services/
COPY PubQuizCreator.Web/PubQuizCreator.Web.csproj PubQuizCreator.Web/
RUN dotnet restore PubQuizCreator.Web/PubQuizCreator.Web.csproj

COPY . .

RUN dotnet publish PubQuizCreator.Web/PubQuizCreator.Web.csproj \
    -c Release \
    -o /app/publish \
    --no-restore \
    -p:UseAppHost=false

# ── Runtime Stage ─────────────────────────────────────────────────────────────
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

COPY --from=build /app/publish .

# Media and templates come from mounted volumes, not the image
VOLUME ["/data/media", "/data/templates"]

ENV ASPNETCORE_URLS=http://+:8080
# Runs behind a reverse proxy: trust X-Forwarded-Proto/For so the scheme and the cookie Secure flag are correct
ENV ASPNETCORE_FORWARDEDHEADERS_ENABLED=true
EXPOSE 8080

ENTRYPOINT ["dotnet", "PubQuizCreator.Web.dll"]
