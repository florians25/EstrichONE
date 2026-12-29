# syntax=docker/dockerfile:1
# EstrichONE Hosting-Konsole – Build-Kontext ist die Repository-Wurzel.
#   docker build -f docker/hosting.Dockerfile -t ghcr.io/florians25/estrichone-hosting:<version> .
# Enthält: Konsole (ASP.NET Core), Weboberfläche (OpenUI5, self-hosted), Docker-CLI mit Compose-Plugin,
# die Compose-Vorlagen der Suite (eine Quelle: deploy/compose*.yml) und den Installer (… install).

FROM node:26-bookworm@sha256:46b1474ea201f33d5e7e48161021d9951de265d886ec0e638ebfb430ac3e84be AS ui
WORKDIR /src/hosting/ui
COPY hosting/ui/package.json hosting/ui/package-lock.json ./
RUN npm ci --no-audit --no-fund
# Logo unverändert aus branding/ (aktueller Stand des Logo-Pakets)
COPY branding/ /src/branding/
COPY hosting/ui/ ./
RUN npm run lint && npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0@sha256:20ea3ff66cb468380b277c332b64cf816a385e44179a11f43fbd9385de4b0f60 AS build
WORKDIR /src
COPY global.json ./
COPY hosting/Directory.Build.props hosting/Directory.Packages.props hosting/
COPY hosting/src/EstrichOne.Hosting/EstrichOne.Hosting.csproj hosting/src/EstrichOne.Hosting/
RUN dotnet restore hosting/src/EstrichOne.Hosting/EstrichOne.Hosting.csproj
COPY hosting/src/ hosting/src/
ARG ESTRICHONE_VERSION=0.1.0
RUN rm -rf hosting/src/EstrichOne.Hosting/wwwroot && dotnet publish hosting/src/EstrichOne.Hosting/EstrichOne.Hosting.csproj \
      --configuration Release --no-restore --output /app -p:Version=${ESTRICHONE_VERSION} -p:UseAppHost=false

FROM docker:29.10.2-cli@sha256:cc8dfc3346c62e18fef4a763004e6a4a09edbe23c2796b5a531bc416fea27439 AS dockercli

FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:482bca7e7729e4a3231f67968b91a9ae167943e8d9f1c9b3e8f4ec0216c3afeb
# Docker-CLI und Compose-Plugin (statische Binärdateien) – gesteuert wird der Docker-Daemon des Hosts über den Socket.
COPY --from=dockercli /usr/local/bin/docker /usr/local/bin/docker
COPY --from=dockercli /usr/local/libexec/docker/cli-plugins/docker-compose /usr/local/libexec/docker/cli-plugins/docker-compose
WORKDIR /app
COPY --from=build /app ./
COPY --from=ui /src/hosting/ui/dist ./wwwroot/
# Vorlagen je Instanz: identisch mit dem Docker-Installer der Suite
COPY deploy/compose.yml deploy/compose.proxy.yml docker/installer/compose.override.yml ./templates/
# Installer: Compose-Datei der Konsole + Skript
COPY hosting/deploy/compose.yml hosting/deploy/env.example /opt/estrichone-hosting/
COPY hosting/deploy/install.sh /usr/local/bin/estrichone-hosting-install
# Verwaltungsbefehl für den Server (Ein-Befehl-Installation: curl … hosting/install.sh | sudo bash)
COPY hosting/install.sh /opt/estrichone-hosting/estrichone-hosting
COPY hosting/deploy/entrypoint.sh /usr/local/bin/estrichone-hosting
ARG ESTRICHONE_VERSION=0.1.0
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_gcServer=0 \
    DOCKER_CONFIG=/tmp/docker \
    HOSTING_IMAGE_VERSION=${ESTRICHONE_VERSION} \
    TZ=Europe/Berlin
EXPOSE 8080
HEALTHCHECK --interval=15s --timeout=5s --start-period=20s --retries=3 \
  CMD ["dotnet", "/app/EstrichOne.Hosting.dll", "healthcheck"]
ENTRYPOINT ["estrichone-hosting"]
