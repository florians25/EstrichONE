#!/bin/bash
# Dreht einen Simulator ins Quer- oder Hochformat. simctl kann nicht drehen, und Tastenkürzel an das Simulator-Fenster
# kommen auf dem CI-Runner nicht an (Bedienungshilfen-Recht für osascript fehlt). Gedreht wird daher über den UI-Test
# DeviceOrientationUITests (XCUIDevice), der vorher mit `xcodebuild build-for-testing` gebaut wurde.
#
# XCTest stellt die Ausrichtung am Ende des Tests zurück. Der Test läuft daher im Hintergrund weiter und hält die
# Drehung, bis `ios/scripts/rotate-simulator.sh release` die Haltedatei anlegt.
#
#   ios/scripts/rotate-simulator.sh <simulator-udid> landscape|portrait <ordner mit *.xctestrun>
#   ios/scripts/rotate-simulator.sh release
set -uo pipefail

WORK=${RUNNER_TEMP:-/tmp}
HOLD="$WORK/estrich-rotation-hold"
# Startaufträge für die App (ios/scripts/screenshots.sh mit LAUNCH_FILE), ausgeführt vom Drehtest.
LAUNCH="$WORK/estrich-launch"
LOG="$WORK/rotate.log"
PIDFILE="$WORK/rotate.pid"

if [ "${1:-}" = release ]; then
  touch "$HOLD"
  if [ -f "$PIDFILE" ]; then
    pid=$(cat "$PIDFILE")
    for _ in $(seq 1 60); do kill -0 "$pid" 2>/dev/null || break; sleep 1; done
    kill "$pid" 2>/dev/null || true
    rm -f "$PIDFILE"
  fi
  grep -o "ESTRICH-ORIENTATION-[A-Z]* .*" "$LOG" | sort | uniq -c | head -5
  echo "Drehung freigegeben"
  exit 0
fi

UDID=$1
ORIENTATION=$2
PRODUCTS=$3

XCTESTRUN=$(find "$PRODUCTS" -maxdepth 1 -name '*.xctestrun' | head -1)
if [ -z "$XCTESTRUN" ]; then
  echo "::warning::Keine .xctestrun-Datei in $PRODUCTS, Drehen nicht möglich."
  exit 1
fi

rm -f "$HOLD"
begin=$SECONDS
# Ohne Simulator-Fenster (kopflos) dreht sich die Oberfläche nicht mit der Geräteausrichtung.
open -a Simulator --args -CurrentDeviceUDID "$UDID" || true
sleep 8
rm -f "$LAUNCH"
TEST_RUNNER_ESTRICH_ORIENTATION=$ORIENTATION TEST_RUNNER_ESTRICH_HOLD_FILE=$HOLD TEST_RUNNER_ESTRICH_LAUNCH_FILE=$LAUNCH xcodebuild test-without-building \
  -xctestrun "$XCTESTRUN" -destination "id=$UDID" -parallel-testing-enabled NO \
  -only-testing:EstrichONEUITests/DeviceOrientationUITests/testSetOrientation > "$LOG" 2>&1 &
echo $! > "$PIDFILE"

# Warten, bis der Test die Drehung meldet (Start des Testlaufs dauert auf dem Runner bis zu einigen Minuten).
while ! grep -q "ESTRICH-ORIENTATION-SET" "$LOG"; do
  if ! kill -0 "$(cat "$PIDFILE")" 2>/dev/null; then
    echo "::warning::Drehen ($ORIENTATION) über XCUIDevice fehlgeschlagen."
    grep -E "error|failed|skipped" "$LOG" | head -20
    rm -f "$PIDFILE"
    exit 1
  fi
  if [ $(( SECONDS - begin )) -gt 300 ]; then
    echo "::warning::Drehen ($ORIENTATION): keine Rückmeldung nach 300 s."
    "$0" release >/dev/null
    exit 1
  fi
  sleep 2
done
# Die Oberfläche braucht nach der Drehung einen Moment.
sleep 2
grep -o "ESTRICH-ORIENTATION-[A-Z]* .*" "$LOG" | head -2
echo "Simulator gedreht ($ORIENTATION) nach $(( SECONDS - begin )) s, Test hält die Drehung"
