#!/bin/sh
# EstrichONE – Installation und Aktualisierung mit einem Docker-Befehl:
#
#   docker run --rm -it -v /var/run/docker.sock:/var/run/docker.sock -v /opt/estrichone:/opt/estrichone \
#     ghcr.io/florians25/estrichone-installer:latest
#
# Ohne Rückfragen:  -e ESTRICHONE_DOMAIN=estrichone.firma.de -e ESTRICHONE_NAME="Estrichbau Muster GmbH"
# Ports (Standard 8181/8143): -e ESTRICHONE_HTTP_PORT=8181 -e ESTRICHONE_HTTPS_PORT=8143
# Betriebsart: -e ESTRICHONE_MODE=proxy  – hinter Nginx Proxy Manager o. Ä.: nur HTTP auf 8181, HTTPS macht der Proxy
#              -e ESTRICHONE_MODE=direkt – Caddy macht HTTPS selbst (8143) und leitet 8181 dorthin weiter
# Erneut ausführen = auf die Version dieses Installers aktualisieren; Daten und .env bleiben erhalten.
#
# Neuinstallation aus einer Sicherung (Server ausgefallen, neue Hardware) – Notfallblatt aus dem Backup Center bereithalten:
#   docker run --rm -it -v /var/run/docker.sock:/var/run/docker.sock -v /opt/estrichone:/opt/estrichone \
#     ghcr.io/florians25/estrichone-installer:<version> restore
#   Ohne Rückfragen: -e ESTRICHONE_RESTORE_FROM=/mnt/usb/estrichone-backup (Ordner auf diesem Rechner) bzw.
#     rest:https://… / sftp:… (Zugang vom Notfallblatt), -e ESTRICHONE_RESTORE_FINGERPRINT=… (nur rest:https),
#     -e ESTRICHONE_BACKUP_PASSWORD=… (Wiederherstellungsschlüssel), optional -e ESTRICHONE_DOMAIN=… (neue Adresse).
# Deutsche Anführungszeichen („…“) in Meldungen sind beabsichtigt.
# shellcheck disable=SC1111,SC1112
set -eu

# Weitere Rechner: Archivserver bzw. Backup-Ziel (siehe peer.sh), beides zusammen als Kombiserver (kombi.sh)
RESTORE=0
case "${1:-}" in
  archiv|archive|backup-ziel|backup-target) exec estrichone-peer "$@" ;;
  # Kombiserver: Backup-Ziel und Archivserver auf einem Rechner, ein Kopplungscode (siehe kombi.sh)
  backup-archiv|backup-archive|kombi|kombiserver) exec estrichone-kombi "$@" ;;
  restore|wiederherstellen) RESTORE=1 ;;
esac

DIR=/opt/estrichone
VERSION="${INSTALLER_VERSION:?}"
API_UID=1654

fail() { echo "FEHLER: $*" >&2; exit 1; }
ask() { # ask VAR "Frage" "Standard"
  eval "current=\${$1:-}"
  if [ -z "$current" ] && [ -t 0 ]; then
    printf '%s [%s]: ' "$2" "$3"; read -r current || true
  fi
  eval "$1=\"\${current:-$3}\""
}
set_env() { # set_env SCHLÜSSEL WERT – ersetzt oder ergänzt eine Zeile in der .env
  if grep -q "^$1=" "$DIR/.env"; then sed -i "s|^$1=.*|$1=$2|" "$DIR/.env"; else echo "$1=$2" >> "$DIR/.env"; fi
}
ask_mode() { # ask_mode Standard
  ask ESTRICHONE_MODE "Betriebsart: proxy = hinter Nginx Proxy Manager o. Ä. (nur HTTP), direkt = eigenes HTTPS" "$1"
  case "$ESTRICHONE_MODE" in proxy|direkt) ;; *) fail "Betriebsart muss proxy oder direkt sein." ;; esac
}
apply_mode() { # schreibt Betriebsart, Compose-Dateien und öffentliche Adresse in die .env
  domain="$(sed -n 's/^ESTRICHONE_DOMAIN=//p' "$DIR/.env")"
  https_port="$(sed -n 's/^ESTRICHONE_HTTPS_PORT=//p' "$DIR/.env")"
  set_env ESTRICHONE_MODE "$ESTRICHONE_MODE"
  if [ "$ESTRICHONE_MODE" = "proxy" ]; then
    set_env COMPOSE_FILE compose.yml:compose.override.yml:compose.proxy.yml
    set_env ESTRICHONE_PUBLIC_URL "https://$domain"
  else
    set_env COMPOSE_FILE compose.yml:compose.override.yml
    url="https://$domain"; [ "$https_port" = "443" ] || url="$url:$https_port"
    set_env ESTRICHONE_PUBLIC_URL "$url"
  fi
}

[ -S /var/run/docker.sock ] || fail "Docker-Socket fehlt: bitte mit -v /var/run/docker.sock:/var/run/docker.sock starten."
docker version >/dev/null 2>&1 || fail "Docker ist über den Socket nicht erreichbar."
[ -d "$DIR" ] && touch "$DIR/.schreibtest" 2>/dev/null && rm -f "$DIR/.schreibtest" \
  || fail "Bitte das Installationsverzeichnis einbinden: -v /opt/estrichone:/opt/estrichone (gleicher Pfad innen und außen)."

echo "EstrichONE $VERSION – Installation nach $DIR"
REGISTRY_PREFIX="${ESTRICHONE_REGISTRY:-ghcr.io/florians25}"

# Neuinstallation aus einer Sicherung: Konfiguration (.env) aus der neuesten Sicherung holen, danach weiter wie ein Update.
if [ "$RESTORE" = "1" ]; then
  if [ -f "$DIR/.env" ] && [ "${ESTRICHONE_RESTORE_FORCE:-}" != "1" ]; then
    fail "In $DIR gibt es schon eine Installation. Wiederherstellen in eine bestehende Installation: Backup Center → Sicherungen → „Wiederherstellen“ (oder -e ESTRICHONE_RESTORE_FORCE=1)."
  fi
  echo
  echo "Wiederherstellung aus einer Sicherung – bitte das Notfallblatt bereithalten."
  ask ESTRICHONE_RESTORE_FROM "Quelle: Ordner auf diesem Rechner (z. B. /mnt/usb/estrichone-backup) oder Zugang vom Notfallblatt (rest:https://… bzw. sftp:…)" ""
  [ -n "$ESTRICHONE_RESTORE_FROM" ] || fail "Keine Quelle angegeben."
  if [ -z "${ESTRICHONE_BACKUP_PASSWORD:-}" ] && [ -t 0 ]; then
    printf 'Wiederherstellungsschlüssel (Repository-Passwort, Leerzeichen egal): '
    stty -echo 2>/dev/null || true; read -r ESTRICHONE_BACKUP_PASSWORD || true; stty echo 2>/dev/null || true; echo
  fi
  [ -n "${ESTRICHONE_BACKUP_PASSWORD:-}" ] || fail "Kein Wiederherstellungsschlüssel angegeben."
  BACKUP_IMAGE="$REGISTRY_PREFIX/estrichone-backup:$VERSION"
  docker pull -q "$BACKUP_IMAGE" >/dev/null 2>&1 || docker image inspect "$BACKUP_IMAGE" >/dev/null 2>&1 || fail "Image $BACKUP_IMAGE nicht verfügbar."
  mkdir -p "$DIR/ssh"
  RESTORE_REPO="$ESTRICHONE_RESTORE_FROM"
  set -- --rm -e RESTIC_CACHE_DIR=/tmp/cache -e BACKUP_REPOSITORY=/unused
  case "$ESTRICHONE_RESTORE_FROM" in
    /*)
      set -- "$@" -v "$ESTRICHONE_RESTORE_FROM:/restore-source:ro"
      RESTORE_REPO=/restore-source
      RESTORE_MOUNT="$ESTRICHONE_RESTORE_FROM:/restore-source:ro"
      ;;
    rest:https://*)
      ask ESTRICHONE_RESTORE_FINGERPRINT "Fingerabdruck des Backup-Ziels (vom Notfallblatt)" ""
      [ -n "$ESTRICHONE_RESTORE_FINGERPRINT" ] || fail "Ohne Fingerabdruck kann dem Backup-Ziel nicht vertraut werden."
      HOSTPORT="$(echo "$ESTRICHONE_RESTORE_FROM" | sed 's#^rest:https://##; s#^[^@]*@##; s#/.*##')"
      docker run --rm "$BACKUP_IMAGE" pin-ca "https://$HOSTPORT" "$ESTRICHONE_RESTORE_FINGERPRINT" > "$DIR/ssh/restore-ca.pem" \
        || fail "Zertifikat des Backup-Ziels nicht bestätigt (Adresse und Fingerabdruck prüfen)."
      chmod 644 "$DIR/ssh/restore-ca.pem"
      set -- "$@" -v "$DIR/ssh/restore-ca.pem:/tmp/restore-ca.pem:ro" -e RESTIC_CACERT=/tmp/restore-ca.pem
      RESTORE_CACERT=/home/backup/.ssh/restore-ca.pem
      ;;
  esac
  # Schlüssel so wie eingegeben versuchen, sonst ohne Leerzeichen (Notfallblatt gruppiert in Viererblöcke).
  found=""
  for candidate in "$ESTRICHONE_BACKUP_PASSWORD" "$(printf '%s' "$ESTRICHONE_BACKUP_PASSWORD" | tr -d ' ')"; do
    if docker run "$@" -e RESTIC_PASSWORD="$candidate" -e RESTORE_FROM="$RESTORE_REPO" "$BACKUP_IMAGE" dump-config > "$DIR/.env.wiederherstellung" 2>"$DIR/.wiederherstellung.log"; then
      found=1; ESTRICHONE_BACKUP_PASSWORD="$candidate"; break
    fi
  done
  [ -n "$found" ] || { cat "$DIR/.wiederherstellung.log" >&2; rm -f "$DIR/.env.wiederherstellung" "$DIR/.wiederherstellung.log"; \
    fail "Sicherung nicht lesbar: Quelle oder Wiederherstellungsschlüssel falsch (Meldung oben)."; }
  rm -f "$DIR/.wiederherstellung.log"
  grep -q '^POSTGRES_PASSWORD=' "$DIR/.env.wiederherstellung" || fail "Die gesicherte Konfiguration ist unvollständig."
  umask 077; mv "$DIR/.env.wiederherstellung" "$DIR/.env"; umask 022
  # Gesicherte Quelle mit dem neuen Server: Schlüssel muss zum Repository passen (falls die .env einen anderen hätte).
  set_env RESTIC_PASSWORD "$ESTRICHONE_BACKUP_PASSWORD"
  echo "Konfiguration aus der Sicherung übernommen (Domain $(sed -n 's/^ESTRICHONE_DOMAIN=//p' "$DIR/.env"))."
fi
cp /installer/compose.yml /installer/compose.override.yml /installer/compose.proxy.yml "$DIR/"
# Einfaches Aktualisieren: sudo /opt/estrichone/update.sh [VERSION] – mit geordnetem Ablauf (update-phases.sh)
cp /installer/update.sh "$DIR/update.sh" && chmod 755 "$DIR/update.sh"
cp /installer/update-phases.sh "$DIR/update-phases.sh" && chmod 644 "$DIR/update-phases.sh"
# Störungsseite für einen vorgeschalteten Caddy auf dem Server (install.sh, „Vorhandener Caddy“): Fehlt EstrichONE ganz,
# liefert er sie aus diesem Verzeichnis. Mit jedem Update erneuert; für den Benutzer caddy lesbar.
# Nur Durchgang ergänzen (Host-Caddy liest die Störungsseite), vorhandene Rechte von $DIR bleiben.
mkdir -p "$DIR/oeffentlich" && chmod a+x "$DIR" && chmod 755 "$DIR/oeffentlich"
cp /installer/stoerung.html "$DIR/oeffentlich/stoerung.html" && chmod 644 "$DIR/oeffentlich/stoerung.html"
PREVIOUS_VERSION="$( [ -f "$DIR/.env" ] && sed -n 's/^ESTRICHONE_VERSION=//p' "$DIR/.env" | tail -n 1 || true)"

if [ -f "$DIR/.env" ]; then
  echo "Vorhandene Installation gefunden – Konfiguration bleibt, Version wird auf $VERSION gesetzt."
  if grep -q '^ESTRICHONE_VERSION=' "$DIR/.env"; then
    sed -i "s|^ESTRICHONE_VERSION=.*|ESTRICHONE_VERSION=$VERSION|" "$DIR/.env"
  else
    echo "ESTRICHONE_VERSION=$VERSION" >> "$DIR/.env"
  fi
  # Ports beim Aktualisieren ändern: -e ESTRICHONE_HTTP_PORT=… / -e ESTRICHONE_HTTPS_PORT=…
  # 8180 war bis 0.1.0-preview.2 der Standard und kollidiert oft mit anderen Diensten → automatisch 8181.
  if [ -z "${ESTRICHONE_HTTP_PORT:-}" ] && grep -q '^ESTRICHONE_HTTP_PORT=8180$' "$DIR/.env"; then
    ESTRICHONE_HTTP_PORT=8181
    echo "HTTP-Port wird von 8180 auf 8181 umgestellt."
  fi
  if [ -n "${ESTRICHONE_HTTP_PORT:-}" ]; then
    sed -i "s|^ESTRICHONE_HTTP_PORT=.*|ESTRICHONE_HTTP_PORT=$ESTRICHONE_HTTP_PORT|" "$DIR/.env"
  fi
  if [ -n "${ESTRICHONE_HTTPS_PORT:-}" ]; then
    sed -i "s|^ESTRICHONE_HTTPS_PORT=.*|ESTRICHONE_HTTPS_PORT=$ESTRICHONE_HTTPS_PORT|" "$DIR/.env"
  fi
  if [ -n "${ESTRICHONE_DOMAIN:-}" ]; then
    echo "$ESTRICHONE_DOMAIN" | grep -Eq '^[A-Za-z0-9.-]+$' || fail "Ungültige Adresse: $ESTRICHONE_DOMAIN"
    set_env ESTRICHONE_DOMAIN "$ESTRICHONE_DOMAIN"
  fi
  # Betriebsart: bis 0.1.0-preview.3 gab es nur „direkt“; ältere Installationen werden einmal gefragt.
  [ -n "${ESTRICHONE_MODE:-}" ] || ESTRICHONE_MODE="$(sed -n 's/^ESTRICHONE_MODE=//p' "$DIR/.env")"
  ask_mode direkt
  apply_mode
  FIRST=0
else
  ask_mode proxy
  if [ "$ESTRICHONE_MODE" = "proxy" ]; then
    ask ESTRICHONE_DOMAIN "Domain, unter der der Proxy EstrichONE anbietet (ohne https://, z. B. estrichone.firma.de)" "localhost"
  else
    ask ESTRICHONE_DOMAIN "Adresse des Servers (Domain oder IP, ohne https://)" "localhost"
  fi
  ask ESTRICHONE_NAME "Firmenname für die Anzeige in den Apps" "EstrichONE"
  HTTP_PORT="${ESTRICHONE_HTTP_PORT:-8181}"
  HTTPS_PORT="${ESTRICHONE_HTTPS_PORT:-8143}"
  echo "$ESTRICHONE_DOMAIN" | grep -Eq '^[A-Za-z0-9.-]+$' || fail "Ungültige Adresse: $ESTRICHONE_DOMAIN"
  case "$ESTRICHONE_NAME" in *'"'*) fail "Der Firmenname darf keine Anführungszeichen enthalten." ;; esac
  PASSWORD="$(head -c 48 /dev/urandom | base64 | tr -dc 'A-Za-z0-9' | head -c 40)"
  BACKUP_PASSWORD="$(head -c 64 /dev/urandom | base64 | tr -dc 'A-Za-z0-9' | head -c 48)"
  umask 077
  sed -e "s|^ESTRICHONE_DOMAIN=.*|ESTRICHONE_DOMAIN=$ESTRICHONE_DOMAIN|" \
      -e "s|^ESTRICHONE_SERVER_NAME=.*|ESTRICHONE_SERVER_NAME=\"$ESTRICHONE_NAME\"|" \
      -e "s|^ESTRICHONE_HTTP_PORT=.*|ESTRICHONE_HTTP_PORT=$HTTP_PORT|" \
      -e "s|^ESTRICHONE_HTTPS_PORT=.*|ESTRICHONE_HTTPS_PORT=$HTTPS_PORT|" \
      -e "s|^POSTGRES_PASSWORD=.*|POSTGRES_PASSWORD=$PASSWORD|" \
      -e "s|^RESTIC_PASSWORD=.*|RESTIC_PASSWORD=$BACKUP_PASSWORD|" \
      /installer/env.example > "$DIR/.env"
  echo "ESTRICHONE_VERSION=$VERSION" >> "$DIR/.env"
  apply_mode
  umask 022
  FIRST=1
fi

# Nur an eine Adresse des Servers binden (z. B. LAN-IP, über die der Nginx Proxy Manager kommt, oder 127.0.0.1):
#   -e ESTRICHONE_BIND_ADDRESS=192.168.1.10   (leer bzw. „alle“ = alle Adressen, Standard)
if [ -n "${ESTRICHONE_BIND_ADDRESS+x}" ]; then
  case "$ESTRICHONE_BIND_ADDRESS" in
    ""|alle|all) set_env ESTRICHONE_BIND "" ;;
    *:*) echo "$ESTRICHONE_BIND_ADDRESS" | grep -Eq '^\[?[0-9A-Fa-f:]+\]?$' || fail "Ungültige Adresse: $ESTRICHONE_BIND_ADDRESS"
         set_env ESTRICHONE_BIND "[$(echo "$ESTRICHONE_BIND_ADDRESS" | tr -d '[]')]:" ;;
    *) echo "$ESTRICHONE_BIND_ADDRESS" | grep -Eq '^[0-9]{1,3}(\.[0-9]{1,3}){3}$' || fail "Ungültige Adresse: $ESTRICHONE_BIND_ADDRESS"
       set_env ESTRICHONE_BIND "$ESTRICHONE_BIND_ADDRESS:" ;;
  esac
fi
# Vorgeschalteter Proxy mit öffentlicher Adresse (z. B. Nginx Proxy Manager auf einem anderen Rechner): dessen Adresse
# vertrauen Caddy und die API gleichermaßen (X-Forwarded-For, Sperren und Rate-Limits je Client-Adresse):
#   -e ESTRICHONE_TRUSTED_PROXIES="203.0.113.5 198.51.100.0/24"   (leer = Standard der Betriebsart)
# Private Netze (Docker, LAN) bleiben in der Betriebsart proxy immer vertrauenswürdig.
if [ -n "${ESTRICHONE_TRUSTED_PROXIES+x}" ]; then
  proxies="$(echo "$ESTRICHONE_TRUSTED_PROXIES" | tr ',;' '  ' | xargs)"
  for entry in $proxies; do
    echo "$entry" | grep -Eq '^(private_ranges|[0-9]{1,3}(\.[0-9]{1,3}){3}(/[0-9]{1,2})?|[0-9A-Fa-f:]+(/[0-9]{1,3})?)$' \
      || fail "Ungültiger Eintrag in ESTRICHONE_TRUSTED_PROXIES: $entry (IP-Adresse oder Netz in CIDR-Schreibweise)"
  done
  if [ -z "$proxies" ]; then
    sed -i '/^ESTRICHONE_TRUSTED_PROXIES=/d' "$DIR/.env"
  else
    if grep -q '^ESTRICHONE_MODE=proxy' "$DIR/.env"; then
      case " $proxies " in *" private_ranges "*) ;; *) proxies="private_ranges $proxies" ;; esac
    fi
    set_env ESTRICHONE_TRUSTED_PROXIES "\"$proxies\""
  fi
fi
# Eigene Domain des Kundenportals (Webformular, Kundenportal, Freigabelinks): -e ESTRICHONE_PORTAL_DOMAIN=firma-kd.estrichone.de; „aus“ schaltet ab.
if [ -n "${ESTRICHONE_PORTAL_DOMAIN:-}" ]; then
  case "$ESTRICHONE_PORTAL_DOMAIN" in
    aus|off) sed -i '/^ESTRICHONE_PORTAL_DOMAIN=/d' "$DIR/.env" ;;
    *) echo "$ESTRICHONE_PORTAL_DOMAIN" | grep -Eq '^[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)+$' || fail "Ungültige Domain des Kundenportals: $ESTRICHONE_PORTAL_DOMAIN"
       grep -q "^ESTRICHONE_DOMAIN=$ESTRICHONE_PORTAL_DOMAIN\$" "$DIR/.env" && fail "Das Kundenportal braucht eine andere Domain als EstrichONE."
       set_env ESTRICHONE_PORTAL_DOMAIN "$ESTRICHONE_PORTAL_DOMAIN" ;;
  esac
  unset ESTRICHONE_PORTAL_DOMAIN
fi
# Die .env enthält Datenbank- und Sicherungspasswort: nur root (auch bei älteren Installationen nachziehen).
chmod 600 "$DIR/.env"

# Archivserver im selben Stack (nur ohne zweiten Rechner): -e ESTRICHONE_ARCHIVE=lokal; abschalten mit =aus
case "${ESTRICHONE_ARCHIVE:-}" in
  lokal|local) set_env COMPOSE_PROFILES archive ;;
  aus|off) sed -i '/^COMPOSE_PROFILES=/d' "$DIR/.env" ;;
esac

cd "$DIR"
set -a; . ./.env; set +a
DATA="${ESTRICHONE_DATA_DIR:-./data}"
mkdir -p "$DATA/postgres" "$DATA/caddy/data" "$DATA/caddy/config" "$DATA/files" "$DATA/config" "$DATA/backup-status" \
  "$DATA/backup-staging" "$DATA/restic-cache" "${ESTRICHONE_BACKUP_DIR:-./backup-repository}" "${ESTRICHONE_SSH_DIR:-./ssh}" \
  "${ESTRICHONE_ARCHIVE_DIR:-./archive}"
# Kopie der Konfiguration für das Backup (Teil jeder Sicherung; Grundlage für die Neuinstallation per „restore“).
(umask 077 && cp .env "$DATA/config/estrichone.env")
chown -R "$API_UID:$API_UID" "$DATA/files" "$DATA/config" "$DATA/backup-status" "$DATA/backup-staging" "$DATA/restic-cache" \
  "${ESTRICHONE_BACKUP_DIR:-./backup-repository}" "${ESTRICHONE_ARCHIVE_DIR:-./archive}"

echo "Images laden und Dienste starten …"
docker compose -p estrichone pull --quiet --ignore-pull-failures

# Aktualisierung einer laufenden Installation direkt mit dem Installer: derselbe geordnete Ablauf wie update.sh
# (Ankündigung, Update, Abschluss). Ruft update.sh den Installer auf, kündigt update.sh selbst an (…_PHASES=extern).
PHASES=0
# Gleiche Version erneut (Reparatur) tauscht keine Container – dann ohne Ankündigung.
if [ "$FIRST" = "0" ] && [ "$RESTORE" = "0" ] && [ "${ESTRICHONE_UPDATE_PHASES:-}" != "extern" ] && [ "${ESTRICHONE_UPDATE_PHASES:-}" != "aus" ] \
  && [ -n "$PREVIOUS_VERSION" ] && [ "$PREVIOUS_VERSION" != "$VERSION" ] \
  && docker compose -p estrichone ps --status running --services 2>/dev/null | grep -qx api; then
  # shellcheck disable=SC2034 # gelesen in update-phases.sh
  PHASE_FILE="$DATA/backup-status/update-maintenance.json" PHASE_FROM="$PREVIOUS_VERSION" PHASE_TARGET="$VERSION" PHASE_SOURCE="installer"
  # shellcheck disable=SC1091
  . /installer/update-phases.sh
  phase_init
  trap 'phase_abort "Update abgebrochen." 0; exit 1' INT TERM
  phase_announce
  phase_update
  PHASES=1
fi

# Datenbank zuerst starten und das Passwort aus der .env setzen. Hilft, wenn die .env neu erzeugt wurde, das
# Datenverzeichnis aber noch mit einem älteren Passwort angelegt ist (sonst: „password authentication failed“).
# Im Container ist der lokale Zugang ohne Passwort erlaubt (Standard des postgres-Images).
docker compose -p estrichone up -d --remove-orphans --wait postgres
DB_USER="${POSTGRES_USER:-estrichone}"
case "$POSTGRES_PASSWORD$DB_USER" in *"'"*|*'"'*) fail "Datenbank-Benutzer/-Passwort enthalten Anführungszeichen." ;; esac
docker compose -p estrichone exec -T postgres psql -q -v ON_ERROR_STOP=1 -U "$DB_USER" -d "${POSTGRES_DB:-estrichone}" \
  -c "ALTER USER \"$DB_USER\" PASSWORD '$POSTGRES_PASSWORD';" >/dev/null \
  || fail "Datenbank-Passwort konnte nicht abgeglichen werden (siehe: docker compose -p estrichone logs postgres)."

if [ "$RESTORE" = "1" ]; then
  echo "Sicherung wird eingespielt (Datenbank, Dateien, Fotos, Dokumente, Einstellungen, Schlüssel) …"
  set -- run --rm -e RESTORE_FROM="$RESTORE_REPO"
  [ -n "${RESTORE_MOUNT:-}" ] && set -- "$@" -v "$RESTORE_MOUNT"
  [ -n "${RESTORE_CACERT:-}" ] && set -- "$@" -e RESTIC_CACERT="$RESTORE_CACERT"
  docker compose -p estrichone --profile restore "$@" restore "${ESTRICHONE_RESTORE_SNAPSHOT:-latest}" \
    || fail "Wiederherstellung fehlgeschlagen (Meldung oben). Die Daten der Sicherung sind unverändert."
fi

if [ "$PHASES" = "1" ]; then
  if ! docker compose -p estrichone up -d --remove-orphans --wait --wait-timeout 300; then
    phase_abort "Die neue Version $VERSION startet nicht." 0
    fail "Dienste nicht bereit (docker compose -p estrichone logs api)."
  fi
  phase_finish
  trap - INT TERM
else
  docker compose -p estrichone up -d --remove-orphans
fi

URL="$ESTRICHONE_PUBLIC_URL"
echo
if [ "$ESTRICHONE_MODE" = "proxy" ]; then
  echo "EstrichONE läuft auf diesem Server unter http://<server-ip>:$ESTRICHONE_HTTP_PORT (nur HTTP, für den Proxy)."
  echo
  echo "Im Nginx Proxy Manager einen Proxy Host anlegen:"
  echo "  Domain: $ESTRICHONE_DOMAIN   →   Scheme http, Host <server-ip>, Port $ESTRICHONE_HTTP_PORT"
  [ -z "${ESTRICHONE_PORTAL_DOMAIN:-}" ] || echo "  Zweiter Proxy Host für das Kundenportal: $ESTRICHONE_PORTAL_DOMAIN   →   dasselbe Ziel, derselbe Port"
  echo "  SSL: Let's-Encrypt-Zertifikat, Force SSL, HTTP/2 und HSTS einschalten (die Anmeldung im Web braucht HTTPS)"
  echo "  Details: Block Common Exploits und Websockets Support einschalten"
  echo "  Advanced (große Videos, Chat-Echtzeit):"
  echo "    client_max_body_size 600m;  proxy_request_buffering off;  proxy_buffering off;  proxy_read_timeout 1h;"
  echo "  Port $ESTRICHONE_HTTP_PORT nur für den Proxy freigeben (Firewall bzw. -e ESTRICHONE_BIND_ADDRESS=…), siehe docs/sicherheit.md."
  echo
  echo "Danach erreichbar unter: $URL"
else
  echo "EstrichONE läuft: $URL   (HTTP-Port $ESTRICHONE_HTTP_PORT leitet weiter)"
fi

if [ "$RESTORE" = "1" ]; then
  echo
  echo "======================================================================"
  echo " Wiederherstellung abgeschlossen. Anmelden wie bisher; die Apps gleichen automatisch neu ab."
  echo " Im Backup Center prüfen: Sicherungsziele, ggf. Backup-Ziele neu koppeln, neues Notfallblatt drucken."
  echo "======================================================================"
elif [ "$FIRST" = "1" ]; then
  echo
  echo "======================================================================"
  echo " BACKUP-PASSWORT – jetzt notieren und AUSSERHALB des Servers aufbewahren:"
  echo
  echo "   $RESTIC_PASSWORD"
  echo
  echo " Ohne dieses Passwort lässt sich keine Sicherung wiederherstellen."
  echo "======================================================================"
fi

# Einrichtungscode für den ersten Administrator – nur solange der Server noch nicht eingerichtet ist.
# Abfrage im internen Netz mit diesem Image (wget aus BusyBox), damit kein weiteres Image nötig ist.
SELF="${ESTRICHONE_REGISTRY:-ghcr.io/florians25}/estrichone-installer:$VERSION"
setup_required() {
  docker run --rm --network estrichone_frontend --entrypoint wget "$SELF" -qO- http://api:8080/api/v1/server-info 2>/dev/null \
    | grep -q '"setupRequired":true'
}
CODE=""
if setup_required; then
  for _ in $(seq 1 60); do
    CODE="$(docker compose -p estrichone logs api 2>/dev/null | grep -o 'Einrichtungscode: [A-Z0-9-]*' | tail -n 1 | cut -d' ' -f2 || true)"
    [ -n "$CODE" ] && break
    sleep 2
  done
fi
if [ -n "$CODE" ]; then
  echo
  echo "Ersteinrichtung: $URL öffnen, „Einrichtung starten“ wählen und diesen Code eingeben:"
  echo
  echo "   $CODE"
fi
if [ "${COMPOSE_PROFILES:-}" = "archive" ]; then
  ACODE="$(docker compose -p estrichone logs archive 2>/dev/null | sed -n 's/.*KOPPLUNGSCODE: *\([A-Z0-9-]*\).*/\1/p' | tail -n 1)"
  echo
  echo "Archivserver im Stack aktiv. Koppeln unter System → Archiv mit Adresse „archive“${ACODE:+ und Code $ACODE}."
fi
echo
echo "Aktualisieren später mit:  sudo /opt/estrichone/update.sh   (oder: sudo /opt/estrichone/update.sh <version>)"
if ! grep -Eq '^ESTRICHONE_AUTO_UPDATE=(sicherheit|patch)$' "$DIR/.env"; then
  echo "Sicherheitsupdates automatisch einspielen (empfohlen, nachts 02:00-05:00):"
  echo "                            sudo /opt/estrichone/update.sh --automatik sicherheit"
fi
[ "$ESTRICHONE_MODE" = "proxy" ] || case "$ESTRICHONE_DOMAIN" in
  localhost|*[0-9].[0-9]*) echo; echo "Hinweis: Für $ESTRICHONE_DOMAIN stellt Caddy ein eigenes Zertifikat aus – der Browser warnt einmal." ;;
esac
