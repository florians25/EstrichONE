#!/bin/bash
# Dreht einen Simulator ins Quer- oder Hochformat. simctl kann nicht drehen, und Tastenkürzel an das Simulator-Fenster
# kommen auf dem CI-Runner nicht an (Bedienungshilfen-Recht für osascript fehlt). Gedreht wird daher über den UI-Test
# DeviceOrientationUITests (XCUIDevice), der vorher mit `xcodebuild build-for-testing` gebaut wurde.
#
#   ios/scripts/rotate-simulator.sh <simulator-udid> landscape|portrait <ordner mit *.xctestrun>
set -uo pipefail

UDID=$1
ORIENTATION=$2
PRODUCTS=$3

XCTESTRUN=$(find "$PRODUCTS" -maxdepth 1 -name '*.xctestrun' | head -1)
if [ -z "$XCTESTRUN" ]; then
  echo "::warning::Keine .xctestrun-Datei in $PRODUCTS, Drehen nicht möglich."
  exit 1
fi

begin=$SECONDS
TEST_RUNNER_ESTRICH_ORIENTATION=$ORIENTATION xcodebuild test-without-building -xctestrun "$XCTESTRUN" \
  -destination "id=$UDID" -parallel-testing-enabled NO -only-testing:EstrichONEUITests/DeviceOrientationUITests/testSetOrientation \
  > "${RUNNER_TEMP:-/tmp}/rotate-$ORIENTATION.log" 2>&1
status=$?
if [ $status -ne 0 ] || ! grep -q "\*\* TEST EXECUTE SUCCEEDED \*\*" "${RUNNER_TEMP:-/tmp}/rotate-$ORIENTATION.log"; then
  echo "::warning::Drehen ($ORIENTATION) über XCUIDevice fehlgeschlagen."
  grep -E "error|failed|skipped" "${RUNNER_TEMP:-/tmp}/rotate-$ORIENTATION.log" | head -20
  exit 1
fi
if grep -qiE "testSetOrientation.*skipped" "${RUNNER_TEMP:-/tmp}/rotate-$ORIENTATION.log"; then
  echo "::warning::Drehtest wurde übersprungen (Umgebungsvariable nicht angekommen)."
  exit 1
fi
echo "Simulator gedreht ($ORIENTATION) nach $(( SECONDS - begin )) s"
