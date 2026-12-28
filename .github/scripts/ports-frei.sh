#!/usr/bin/env bash
# Ports 80 und 443 auf dem GitHub-Rechner freimachen: Manche Images bringen einen laufenden Webserver mit, dann startet Caddy
# nicht. Zeigt, wer den Port belegt, und hält nur bekannte Webserver-Dienste an.
set -uo pipefail
belegt() { sudo ss -Hltnp '( sport = :80 or sport = :443 )'; }
[ -n "$(belegt)" ] || { echo "Ports 80 und 443 sind frei."; exit 0; }
echo "Belegt durch:"; belegt
for dienst in nginx apache2 httpd caddy lighttpd haproxy; do
  if systemctl is-active --quiet "$dienst"; then echo "Halte $dienst an."; sudo systemctl stop "$dienst"; fi
done
[ -z "$(belegt)" ] || { echo "Weiterhin belegt:"; belegt; sudo docker ps --format '{{.Names}} {{.Ports}}'; }
