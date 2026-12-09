#!/usr/bin/env bash
# Dense-scene benchmark on a phone or tablet over CDP (see README.md, "Телефон").
#
# Usage: tools/webcheck/dense_bench.sh <build folder> <out dir>
#
# Serves the build on 8125, opens it in the device's build tab, starts a run from the hub (the save must already
# have a finished run; a fresh save starts the FTUE run instead), waits out the quality ladder's start window,
# stages the dense scene and measures live frames. The build needs the probe: a release+probe or Development build.
#
# Environment (defaults in brackets):
#   WAVE [34]  ENEMIES [200]  LEVEL [5]   wave, enemies kept alive by the top-up, ability level of the staged build
#   BOT [1]        1: the balance bot moves the hero and collects pickups (close to real play); 0: the hero stands
#                  in god mode and pickups pile up (heavier than real play)
#   GFX [auto]     auto: the quality ladder decides; a number fixes that level
#   WARM [auto: 50, fixed: 25]   seconds after staging before measuring (the ladder needs a few windows)
#   RUNS [5]       live windows of 10 s
#   PLAN []        a phone_probe.py parts plan (JSON) to run after the live windows, in the same scene
#   STOP [1]       1: restore the probe toggles and blank the build tab at the end (the device cools down)
#   PHONE_CDP_PORT [9334]
#
# The start window matters: steps the ladder takes in the first 30 s of a run become the device's start level, so
# the script waits 32 s in the run's opening before staging. Staging at once would save the dense scene's level.
set -u
cd "$(dirname "$0")/../.."
BUILD="$1"; OUT="$2"
WAVE="${WAVE:-34}"; ENEMIES="${ENEMIES:-200}"; LEVEL="${LEVEL:-5}"; BOT="${BOT:-1}"; GFX="${GFX:-auto}"
RUNS="${RUNS:-5}"; PLAN="${PLAN:-}"; STOP="${STOP:-1}"
if [ "$GFX" = "auto" ]; then WARM="${WARM:-50}"; else WARM="${WARM:-25}"; fi
export PYTHONIOENCODING=utf-8 PHONE_CDP_PORT="${PHONE_CDP_PORT:-9334}"
PY="${PY:-$HOME/Documents/VSEKit/.venv/Scripts/python.exe}"
probe() { "$PY" tools/webcheck/phone_probe.py cmd "$@"; }
cdp() { "$PY" tools/webcheck/phone_cdp.py "$@"; }
mkdir -p "$OUT"

"$PY" tools/webcheck/serve_br.py "$BUILD" 8125 > "$OUT/server.log" 2>&1 &
SERVER=$!
trap 'kill $SERVER 2>/dev/null' EXIT
until curl -s -o /dev/null -w "%{http_code}" http://127.0.0.1:8125/ | grep -q 200; do sleep 1; done
cdp load http://localhost:8125/ "$OUT" 2>&1 | head -1
sleep 4

# The hub: PLAY (CSS px of the landscape hub at 1280x760).
for i in 1 2 3 4 5 6 7 8; do
  case "$(probe status 2>&1)" in *missing*) cdp tap 197 197 >/dev/null; sleep 4;; *) break;; esac
done
probe "god 1" >/dev/null
echo "run started: $(probe gfx | cut -c1-110)"
sleep 32
if [ "$GFX" != "auto" ]; then probe "gfx auto 0" >/dev/null; probe "gfx level $GFX" >/dev/null; fi

"$PY" tools/webcheck/phone_probe.py stage "$OUT/dense" "$WAVE" "$ENEMIES" "$LEVEL" 2>&1 | tail -1 | cut -c1-80
[ "$BOT" = "1" ] && probe "bot 1" >/dev/null
# A LevelUp left open stops the clock (auto-pick is on after staging, but one modal can already be up).
for k in 1 2 3 4 5 6; do
  ts=$(probe status | "$PY" -c "import sys,json; print(json.loads(sys.stdin.read())['timeScale'])")
  [ "$ts" != "0" ] && break
  cdp tap 284 400 >/dev/null; sleep 2.5
done
sleep "$WARM"

for k in $(seq 1 "$RUNS"); do
  echo "  $(probe gfx | cut -c1-120)"
  "$PY" tools/webcheck/phone_probe.py live "$OUT/dense" 10 | "$PY" -c "
import sys, json
d = json.loads(sys.stdin.read()); f = d['frames']; s = d['status']
print('fps', f['fps'], '| frame p50/p95', f['interval_ms']['p50'], f['interval_ms']['p95'],
      '| main p50/p95', f['main_thread_ms']['p50'], f['main_thread_ms']['p95'], '| alive', s['alive'])"
done
if [ -n "$PLAN" ]; then
  "$PY" tools/webcheck/phone_probe.py parts "$OUT/parts" 8 "$PLAN" > "$OUT/parts.log" 2>&1
  tail -n 40 "$OUT/parts.log"
fi

if [ "$STOP" = "1" ]; then
  probe restore >/dev/null; probe "gfx auto 1" >/dev/null
  echo "after: $(probe gfx | cut -c1-160)"
  cdp blank
fi
