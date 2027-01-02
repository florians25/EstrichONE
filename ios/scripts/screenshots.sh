#!/bin/bash
# Screenshots der App im Demomodus (Simulator), hell und dunkel. Die App zeigt die Bildschirme selbst nacheinander
# (Screenshot-Modus, nur Debug-Builds: EstrichONE/Support/ScreenshotMode.swift) und meldet über eine Datei in ihrem
# Datencontainer, wann ein Bildschirm steht; das Skript nimmt ihn auf und gibt das Zeichen zum Weitermachen.
# Stürzt die App ab oder hängt ein Bildschirm, wird das gemeldet (mit Absturzbericht) und mit dem nächsten weitergemacht.
#
#   ios/scripts/screenshots.sh <simulator-udid> <präfix> <bildschirme,kommagetrennt> <zielordner> [dunkel: 1|0]
set -uo pipefail

UDID=$1
PREFIX=$2
SCENES=$3
OUT=$4
DARK=${5:-1}
# Ohne Dunkelmodus (DARK=0): diese Bildschirme (kommagetrennt) trotzdem auch dunkel aufnehmen.
DARK_SCENES=${DARK_SCENES:-}
BUNDLE=de.estrichone.EstrichONE
SCENE_TIMEOUT=45
# Ab dieser Wartezeit hält das Skript fest, woran die App hängt (einmal je Bildschirm).
HANG_AFTER=15
sampled=""
# Diese Bildschirme (kommagetrennt) gezielt vermessen, zum Beispiel wenn ein langes Formular beim Öffnen stockt.
PROFILE_SCENES=${PROFILE_SCENES:-}
# Erster Bildschirm nach dem Start: Anmeldung der Demo und erster Abgleich dauern auf langsamen Runnern länger.
FIRST_TIMEOUT=100
fresh=1
# Bildschirm, der nach einer Zeitüberschreitung schon einmal neu versucht wurde.
retried=""
# Obergrenze je Gerät, damit die CI auch bei mehreren hängenden Bildschirmen zügig fertig wird.
TOTAL_TIMEOUT=${TOTAL_TIMEOUT:-720}

mkdir -p "$OUT"
xcrun simctl ui "$UDID" appearance light
DATA=$(xcrun simctl get_app_container "$UDID" "$BUNDLE" data)
STATE="$DATA/Documents/shot-state"
NEXT="$DATA/Documents/shot-next"
mkdir -p "$DATA/Documents"

orientation() { cat "$DATA/Documents/shot-orientation" 2>/dev/null || echo unbekannt; }

running() { pgrep -f "EstrichONE.app/EstrichONE" >/dev/null 2>&1; }

crash_report() {
  local report
  # shellcheck disable=SC2012 # Dateinamen ohne Sonderzeichen; neuester Bericht zuerst.
  report=$(ls -t "$HOME"/Library/Logs/DiagnosticReports/EstrichONE* 2>/dev/null | head -1)
  if [ -n "$report" ]; then
    echo "::group::Absturzbericht $(basename "$report")"
    head -c 12000 "$report"
    echo
    echo "::endgroup::"
  fi
}

# Woran die App gerade arbeitet: Aufrufe des Hauptthreads, damit ein hängender Bildschirm nicht nur als „langsam“ auffällt.
hang_report() {
  local pid
  pid=$(pgrep -f "EstrichONE.app/EstrichONE" | head -1)
  [ -n "$pid" ] || return 0
  [ "${3:-}" = quiet ] || echo "::warning::$PREFIX: Bildschirm '$1' braucht länger als $HANG_AFTER s."
  echo "::group::Hauptthread bei '$1'"
  sample "$pid" "${2:-2}" -mayDie -file "$OUT/../hang-$PREFIX.txt" >/dev/null 2>&1
  # Nur der Hauptthread und nur Zweige mit spürbarem Anteil (ab 20 Messungen).
  sed -n '/Call graph:/,/^$/p' "$OUT/../hang-$PREFIX.txt" 2>/dev/null \
    | awk '/^    [0-9]+ Thread_/ { on = /main-thread/ } on { line = $0; gsub(/[+!:|]/, " ", line); split(line, part, " "); if (part[1] >= 20) print }' \
    | sed -E 's/  \[0x[0-9a-f,x. ]+\]//' | cut -c1-320 | head -400
  sed -n '/Sort by top of stack/,/^$/p' "$OUT/../hang-$PREFIX.txt" 2>/dev/null | cut -c1-200 | head -40
  grep -o 'EstrichONE[^(]*(in EstrichONE[^)]*)' "$OUT/../hang-$PREFIX.txt" 2>/dev/null | sort | uniq -c | sort -rn | head -40
  echo "::endgroup::"
}

# Startet die App mit den noch fehlenden Bildschirmen.
launch() {
  rm -f "$STATE" "$NEXT" "$DATA/Documents/shot-orientation"
  fresh=1
  # APPSTORE=1: Aufnahmen für den App Store ohne Demo-Kennzeichnung.
  local store
  store=$( [ "${APPSTORE:-0}" = "1" ] && echo YES || echo NO )
  xcrun simctl launch --terminate-running-process "$UDID" "$BUNDLE" \
    -EstrichShots "$1" -EstrichAppStore "$store" -AppleLanguages "(de)" -AppleLocale de_DE >/dev/null
}

IFS=',' read -r -a LIST <<< "$SCENES"

# „…-quer“ (iPad): PRE_ROTATED=1, wenn die App das Querformat selbst anfragt (CI), sonst ersatzweise
# Simulator-Fenster öffnen und per Tastenkürzel (⌘→ / ⌘←) drehen; simctl kann nicht drehen.
PRE_ROTATED=${PRE_ROTATED:-0}
ROTATED=$PRE_ROTATED
if [ "$PRE_ROTATED" = 0 ] && [[ ",$SCENES," == *-quer,* ]]; then
  open -a Simulator --args -CurrentDeviceUDID "$UDID" || true
  sleep 6
fi
rotate() {
  osascript -e 'tell application "Simulator" to activate' -e 'delay 1' \
    -e "tell application \"System Events\" to key code $1 using command down" >/dev/null 2>&1 \
    || echo "::warning::$PREFIX: Drehen des Simulators nicht möglich (Bedienungshilfen-Recht für osascript?)"
  sleep 3
}
# Ersatzweg über das Menü „Device“ des Simulators (wenn der Tastendruck nicht ankam).
rotate_menu() {
  osascript -e 'tell application "Simulator" to activate' -e 'delay 1' \
    -e "tell application \"System Events\" to tell process \"Simulator\" to click menu item \"$1\" of menu \"Device\" of menu bar 1" \
    >/dev/null 2>&1 || echo "::warning::$PREFIX: Simulator-Menü Device > $1 nicht erreichbar."
  sleep 3
}
start=$(date +%s)
count=0
index=0
launch "$SCENES"
waiting_since=$(date +%s)
while [ $index -lt ${#LIST[@]} ]; do
  if [ $(( $(date +%s) - start )) -gt "$TOTAL_TIMEOUT" ]; then
    echo "::warning::$PREFIX: nach $TOTAL_TIMEOUT s abgebrochen – ${LIST[$index]} und folgende fehlen."
    break
  fi
  state=$(cat "$STATE" 2>/dev/null || true)
  case "$state" in
    ready:*)
      name=${state#ready:}
      rm -f "$STATE"
      fresh=0
      # Meldung für einen schon aufgenommenen Bildschirm (App nach einem Neustart wieder am Anfang): weiter ohne Aufnahme.
      pending=",$(IFS=','; echo "${LIST[*]:$index}"),"
      if [[ "$pending" != *",$name,"* ]]; then
        echo "  $PREFIX: '$name' schon aufgenommen, weiter."
        touch "$NEXT"
        waiting_since=$(date +%s)
        sleep 0.2
        continue
      fi
      # „…-quer“: ins Querformat drehen (bleibt für folgende „-quer“-Bildschirme), sonst zurück ins Hochformat.
      if [ "$PRE_ROTATED" = 0 ]; then
        if [[ "$name" == *-quer ]] && [ $ROTATED = 0 ]; then rotate 124; ROTATED=1; fi
        if [[ "$name" != *-quer ]] && [ $ROTATED = 1 ]; then rotate 123; ROTATED=0; fi
      fi
      # Steht der Simulator trotzdem hochkant (Tastendruck nicht angekommen), noch einmal drehen.
      for attempt in 1 2 3; do
        if [ "$PRE_ROTATED" = 1 ] || [[ "$name" != *-quer ]] || [[ "$(orientation)" != portrait* ]]; then break; fi
        if [ "$attempt" = 2 ]; then rotate_menu "Rotate Right"; else rotate 124; fi
      done
      # „…-gross“: mit sehr großer Schrift (Bedienungshilfen) aufnehmen.
      if [[ "$name" == *-gross ]]; then
        xcrun simctl ui "$UDID" content_size accessibility-large >/dev/null 2>&1
        sleep 2
      fi
      xcrun simctl io "$UDID" screenshot --type=png "$OUT/$PREFIX-$name-hell.png" >/dev/null 2>&1
      if [ "$DARK" = "1" ] || [[ ",$DARK_SCENES," == *",$name,"* ]]; then
        xcrun simctl ui "$UDID" appearance dark
        sleep 1.2
        xcrun simctl io "$UDID" screenshot --type=png "$OUT/$PREFIX-$name-dunkel.png" >/dev/null 2>&1
        xcrun simctl ui "$UDID" appearance light
        sleep 0.4
      fi
      # simctl nimmt im Querformat das hochkant liegende Bild des Displays auf: nach der Ausrichtung, die die App meldet,
      # aufrecht drehen.
      turn=0
      case "$(orientation)" in
        landscapeLeft) turn=90 ;;
        landscapeRight) turn=270 ;;
        *) if [[ "$name" == *-quer ]]; then echo "::warning::$PREFIX: $name im Hochformat aufgenommen ($(orientation))."; fi ;;
      esac
      if [ $turn != 0 ]; then
        for file in "$OUT/$PREFIX-$name-hell.png" "$OUT/$PREFIX-$name-dunkel.png"; do
          if [ -f "$file" ]; then sips -r $turn "$file" >/dev/null; fi
        done
      fi
      if [[ "$name" == *-gross ]]; then
        xcrun simctl ui "$UDID" content_size large >/dev/null 2>&1
        sleep 1
      fi
      count=$((count + 1))
      stall=$(cat "$DATA/Documents/shot-stall" 2>/dev/null || echo 0)
      echo "  $PREFIX: $name ($(( $(date +%s) - start )) s, längster Stillstand $stall ms)"
      # Weiter in der Liste bis hinter diesen Bildschirm.
      while [ $index -lt ${#LIST[@]} ] && [ "${LIST[$index]}" != "$name" ]; do index=$((index + 1)); done
      index=$((index + 1))
      touch "$NEXT"
      waiting_since=$(date +%s)
      ;;
    done)
      break
      ;;
  esac
  if [ $fresh = 0 ] && [ $index -lt ${#LIST[@]} ] && [ "$sampled" != "${LIST[$index]}" ] \
    && [[ ",$PROFILE_SCENES," == *",${LIST[$index]},"* ]]; then
    sampled=${LIST[$index]}
    hang_report "$sampled" 10 quiet
  fi
  if [ $fresh = 0 ] && [ $index -lt ${#LIST[@]} ] && [ "$sampled" != "${LIST[$index]}" ] \
    && [ $(( $(date +%s) - waiting_since )) -gt $HANG_AFTER ]; then
    sampled=${LIST[$index]}
    hang_report "$sampled"
  fi
  limit=$SCENE_TIMEOUT
  if [ $fresh = 1 ]; then limit=$FIRST_TIMEOUT; fi
  if [ $index -lt ${#LIST[@]} ] && { ! running || [ $(( $(date +%s) - waiting_since )) -gt $limit ]; }; then
    scene=${LIST[$index]}
    if running && [ "$retried" != "$scene" ]; then
      # Einmal neu starten und denselben Bildschirm noch einmal versuchen (erster Start nach dem Booten ist oft zäh).
      echo "  $PREFIX: '$scene' noch nicht fertig, neuer Versuch."
      retried=$scene
      launch "$(IFS=','; echo "${LIST[*]:$index}")"
      waiting_since=$(date +%s)
      sleep 0.2
      continue
    fi
    if running; then
      echo "::warning::$PREFIX: Bildschirm '$scene' wurde nicht fertig (Zeitüberschreitung) – weiter mit dem nächsten."
      xcrun simctl io "$UDID" screenshot --type=png "$OUT/$PREFIX-$scene-haengt.png" >/dev/null 2>&1
    else
      echo "::warning::$PREFIX: Die App ist bei '$scene' abgestürzt – weiter mit dem nächsten."
      crash_report
    fi
    index=$((index + 1))
    if [ $index -lt ${#LIST[@]} ]; then
      rest=$(IFS=','; echo "${LIST[*]:$index}")
      launch "$rest"
      waiting_since=$(date +%s)
    fi
  fi
  sleep 0.2
done
xcrun simctl terminate "$UDID" "$BUNDLE" >/dev/null 2>&1 || true
echo "$PREFIX: $count Bildschirme in $(( $(date +%s) - start )) s"
