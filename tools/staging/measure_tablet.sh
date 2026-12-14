#!/usr/bin/env bash
# Frame cost of a map on the tablet (Adreno 610) for a Development WebGL build that is already served:
#   py -3 tools/webcheck/serve_br.py Builds/<folder> <port>        (keep running, one port per build)
#   TABLET_SERIAL=<serial> bash tools/staging/measure_tablet.sh <port> <out dir> [map id]
# Measure the previous and the new build in one series. Afterwards: phone_probe.py cmd restore, phone_cdp.py blank,
# adb reverse --remove tcp:<port>, adb forward --remove tcp:9334, stop the servers.
# TABLET_SERIAL: the tablet serial as `adb devices -l` lists it (its mDNS name over Wi-Fi adb).
set -u
PORT=$1; OUT=$2; MAP=${3:-poison_swamp}
cd "$(dirname "$0")/../.."
ADB="/c/Program Files/Unity/Hub/Editor/6000.5.5f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb.exe"
S=${TABLET_SERIAL:?set TABLET_SERIAL to the tablet serial from adb devices -l}
PY=${WEBCHECK_PY:-~/Documents/VSEKit/.venv/Scripts/python.exe}
export PYTHONIOENCODING=utf-8 PHONE_CDP_PORT=9334
"$ADB" -s "$S" forward tcp:9334 localabstract:chrome_devtools_remote >/dev/null
"$ADB" -s "$S" reverse tcp:$PORT tcp:$PORT >/dev/null
mkdir -p "$OUT"
$PY tools/webcheck/phone_cdp.py load http://localhost:$PORT/ "$OUT" > "$OUT/load.txt" 2>&1
: > "$OUT/setup.txt"
probe() { $PY tools/webcheck/phone_probe.py cmd "$1" >> "$OUT/setup.txt" 2>&1; }
probe "run $MAP"; probe "autopause 0"; probe "god 1"
sleep 8
probe "resume"; probe "spawns frozen"; probe "clear"; probe "gfx auto 0"; probe "gfx level 3"; probe "bot 1"
sleep 15
probe "gfx"; probe "floorinfo"; probe "decorstats"; probe "status"
: > "$OUT/frames.jsonl"
for i in 1 2 3; do $PY tools/webcheck/phone_cdp.py frames 10 >> "$OUT/frames.jsonl" 2>&1; done
probe "floorinfo"
head -2 "$OUT/load.txt"
cat "$OUT/frames.jsonl"
# Floor bake: frames tracked, cost per bake frame and the first-visit compile peak.
grep -o "track [^;]*; baking in [^;]*; max [0-9.]* ms" "$OUT/setup.txt"
