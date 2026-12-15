# EstrichONE-Installer: richtet die Suite mit einem `docker run` ein bzw. aktualisiert sie (siehe install.sh).
# Build-Kontext ist die Repository-Wurzel.
# Docker-CLI mit Compose-Plugin; Digest gepinnt, Alpine-Pakete beim Bau aktualisiert.
FROM docker:29.9.2-cli@sha256:5e6baf67325a79f64ed3bed6863954d5e05d0f3d4e57cbdb14809346814bbfdb
RUN apk upgrade --no-cache
ARG ESTRICHONE_VERSION=dev
ENV INSTALLER_VERSION=${ESTRICHONE_VERSION}
COPY deploy/compose.yml deploy/compose.proxy.yml docker/installer/compose.override.yml /installer/
COPY deploy/.env.example /installer/env.example
COPY docker/installer/update.sh docker/installer/update-phases.sh /installer/
# Eigenständige Störungsseite (web/webapp/stoerung.html) für einen vorgeschalteten Caddy auf dem Server.
COPY web/webapp/stoerung.html /installer/stoerung.html
COPY docker/installer/install.sh /usr/local/bin/estrichone-install
COPY docker/installer/peer.sh /usr/local/bin/estrichone-peer
COPY docker/installer/kombi.sh /usr/local/bin/estrichone-kombi
ENTRYPOINT ["estrichone-install"]
