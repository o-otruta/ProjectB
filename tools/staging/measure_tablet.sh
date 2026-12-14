#!/usr/bin/env bash
# Frame cost of a map on the tablet (Adreno 610) for a Development WebGL build that is already served:
#   py -3 tools/webcheck/serve_br.py Builds/<folder> <port>        (keep running, one port per build)
#   TABLET_SERIAL=<serial> bash tools/staging/measure_tablet.sh <port> <out dir> [map id] [env|combat]
# env (default): no enemies, the bot walks the hero over the map. combat: the probe's "stage 4 60 5" scene (4:00,
# 60 enemies kept topped up, the reaction build, god mode) with the hero standing in it.
# Measure the previous and the new build in one series. Afterwards: phone_probe.py cmd restore, phone_cdp.py blank,
# adb reverse --remove tcp:<port>, adb forward --remove tcp:9334, stop the servers.
# TABLET_SERIAL: the tablet serial as `adb devices -l` lists it (its mDNS name over Wi-Fi adb); CDP_PORT picks
# another forward port (two devices at once); LEVEL the graphics level held during the measurement (3: full
# resolution with the baked floor; the tablet itself calibrates to 6).
set -u
PORT=$1; OUT=$2; MAP=${3:-poison_swamp}; MODE=${4:-env}
cd "$(dirname "$0")/../.."
ADB="/c/Program Files/Unity/Hub/Editor/6000.5.5f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb.exe"
S=${TABLET_SERIAL:?set TABLET_SERIAL to the tablet serial from adb devices -l}
PY=${WEBCHECK_PY:-~/Documents/VSEKit/.venv/Scripts/python.exe}
LEVEL=${LEVEL:-3}
CDP=${CDP_PORT:-9334}
export PYTHONIOENCODING=utf-8 PHONE_CDP_PORT=$CDP
"$ADB" -s "$S" forward tcp:$CDP localabstract:chrome_devtools_remote >/dev/null
"$ADB" -s "$S" reverse tcp:$PORT tcp:$PORT >/dev/null
mkdir -p "$OUT"
$PY tools/webcheck/phone_cdp.py load http://localhost:$PORT/ "$OUT" > "$OUT/load.txt" 2>&1
: > "$OUT/setup.txt"
probe() { $PY tools/webcheck/phone_probe.py cmd "$1" >> "$OUT/setup.txt" 2>&1; }
probe "run $MAP"; probe "autopause 0"; probe "god 1"
sleep 8
probe "resume"; probe "gfx auto 0"; probe "gfx level $LEVEL"
if [ "$MODE" = combat ]; then
  $PY tools/webcheck/phone_probe.py stage "$OUT" 4 60 5 >> "$OUT/setup.txt" 2>&1
  probe "gfx auto 0"; probe "gfx level $LEVEL"
  sleep 5
else
  probe "spawns frozen"; probe "clear"; probe "bot 1"
  sleep 15
fi
probe "gfx"; probe "floorinfo"; probe "decorstats"; probe "status"; probe "lightstats"
: > "$OUT/frames.jsonl"
for i in 1 2 3; do $PY tools/webcheck/phone_cdp.py frames 10 >> "$OUT/frames.jsonl" 2>&1; done
probe "floorinfo"; probe "decorstats"; probe "lightstats"
head -2 "$OUT/load.txt"
cat "$OUT/frames.jsonl"
grep -o "lights mean [^\"]*" "$OUT/setup.txt"
# Floor bake: frames tracked, cost per bake frame and the first-visit compile peak.
grep -o "track [^;]*; baking in [^;]*; max [0-9.]* ms" "$OUT/setup.txt"
