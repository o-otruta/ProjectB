#!/usr/bin/env bash
# Dense-scene benchmark on a phone or tablet over CDP (see README.md, "Телефон").
#
# Usage: tools/webcheck/dense_bench.sh <build folder> <out dir>
#
# Serves the build on PORT, opens it in the device's build tab, starts a run on MAP with the probe (from the hub or
# the run a checkpoint restored), waits out the quality ladder's start window, stages the dense scene and measures
# live frames. The build needs the probe: a release+probe or Development build.
#
# Environment (defaults in brackets):
#   MINUTE [10]  ENEMIES [200]  LEVEL [5]   run minute (10:00 was wave 34), enemies kept alive by the top-up,
#                  ability level of the staged build
#   BOT [1]        1: the balance bot moves the hero and collects pickups (close to real play); 0: the hero stands
#                  in god mode and pickups pile up (heavier than real play)
#   GFX [auto]     auto: the quality ladder decides; a number fixes that level
#   WARM [auto: 50, fixed: 25]   seconds after staging before measuring (the ladder needs a few windows)
#   RUNS [5]       live windows of 10 s
#   PLAN []        a phone_probe.py parts plan (JSON) to run after the live windows, in the same scene
#   CPU [0]        frames of Unity markers to record after the live windows ("cpu start", Development builds only;
#                  with SERIAL the finger is down for it too); the split goes to cpu.txt
#   STOP [1]       1: restore the probe toggles and blank the build tab at the end (the device cools down)
#   PORT [8125]    local server port (the device needs adb reverse tcp:PORT tcp:PORT); a port another server
#                  already holds serves that server's build instead, so the script stops when the port is taken
#   MAP [night_forest]   map of the run (poison_swamp...)
#   PLAY_TAP [197 197]   CSS px of PLAY in the hub, only for a build whose hub has no probe: the default is the
#                  landscape hub at 1280x760; the portrait hub of a Galaxy S10 (411x771) has it at 205 729
#   SERIAL []      adb serial of the device: with it every live window also counts the frames SurfaceFlinger shows
#                  (sf_frames.py) and holds a finger down for the window, as a player on the joystick does (without
#                  a touch Android keeps Chrome on the little cores: backlog task 57)
#   TOUCH [1000,650]   device px of that finger (a 2 px swipe; on a phone in portrait pick a spot of the arena)
#   PHONE_CDP_PORT [9334]
#
# The start window matters: steps the ladder takes in the first 30 s of a run become the device's start level, so
# the script waits 32 s in the run's opening before staging. Staging at once would save the dense scene's level.
set -u
cd "$(dirname "$0")/../.."
BUILD="$1"; OUT="$2"
MINUTE="${MINUTE:-10}"; ENEMIES="${ENEMIES:-200}"; LEVEL="${LEVEL:-5}"; BOT="${BOT:-1}"; GFX="${GFX:-auto}"
RUNS="${RUNS:-5}"; PLAN="${PLAN:-}"; CPU="${CPU:-0}"; STOP="${STOP:-1}"; PORT="${PORT:-8125}"; PLAY_TAP="${PLAY_TAP:-197 197}"
MAP="${MAP:-night_forest}"; SERIAL="${SERIAL:-}"; TOUCH="${TOUCH:-1000,650}"
if [ "$GFX" = "auto" ]; then WARM="${WARM:-50}"; else WARM="${WARM:-25}"; fi
export PYTHONIOENCODING=utf-8 PHONE_CDP_PORT="${PHONE_CDP_PORT:-9334}"
PY="${PY:-tools/.venv/Scripts/python.exe}"
probe() { "$PY" tools/webcheck/phone_probe.py cmd "$@"; }
cdp() { "$PY" tools/webcheck/phone_cdp.py "$@"; }
mkdir -p "$OUT"

if curl -s -o /dev/null http://127.0.0.1:$PORT/; then echo "port $PORT is taken by another server: stop it or set PORT"; exit 1; fi
"$PY" tools/webcheck/serve_br.py "$BUILD" "$PORT" > "$OUT/server.log" 2>&1 &
SERVER=$!
trap 'kill $SERVER 2>/dev/null' EXIT
until curl -s -o /dev/null -w "%{http_code}" http://127.0.0.1:$PORT/ | grep -q 200; do sleep 1; done
cdp load "http://localhost:$PORT/" "$OUT" 2>&1 | head -1
sleep 4

# A run on MAP: the probe starts it from the hub or restarts the run a checkpoint restored. A hub without the probe
# (older builds): PLAY (PLAY_TAP).
for i in 1 2 3 4 5 6 7 8; do
  case "$(probe "run $MAP" 2>&1)" in
    ok) break;;
    *missing*|*unknown*) cdp tap $PLAY_TAP >/dev/null; sleep 4;;
    *) echo "probe cannot start $MAP"; exit 1;;
  esac
done
# The hub's status names its scene; the run's does not.
for i in $(seq 1 30); do case "$(probe status 2>&1)" in *'"scene"'*|*missing*) sleep 1;; *) break;; esac; done
case "$(probe status 2>&1)" in *'"scene"'*|*missing*) echo "no run with the probe: did the build load (adb reverse tcp:$PORT)?"; exit 1;; esac
probe "god 1" >/dev/null
# Some phones (Galaxy S10) blur the page whenever a debugger detaches, and every probe command detaches: without
# this the run pauses after each command. "resume" undoes a pause that came before.
probe "autopause 0" >/dev/null
probe resume >/dev/null
echo "run started: $(probe gfx | cut -c1-110)"
sleep 32
if [ "$GFX" != "auto" ]; then probe "gfx auto 0" >/dev/null; probe "gfx level $GFX" >/dev/null; fi

"$PY" tools/webcheck/phone_probe.py stage "$OUT/dense" "$MINUTE" "$ENEMIES" "$LEVEL" 2>&1 | tail -1 | cut -c1-80
[ "$BOT" = "1" ] && probe "bot 1" >/dev/null
# A LevelUp left open stops the clock (auto-pick is on after staging, but one modal can already be up); the probe
# picks a card, so the layout of the orientation does not matter.
for k in 1 2 3 4 5 6; do
  ts=$(probe status | "$PY" -c "import sys,json; print(json.loads(sys.stdin.read())['timeScale'])")
  [ "$ts" != "0" ] && break
  probe pick >/dev/null; probe resume >/dev/null; sleep 2.5
done
sleep "$WARM"

for k in $(seq 1 "$RUNS"); do
  echo "  $(probe gfx | cut -c1-120)"
  if [ -n "$SERIAL" ]; then
    # The finger goes down a second before the window (sf_frames.py waits it out), the count starts with the window.
    "$PY" tools/webcheck/sf_frames.py "$SERIAL" 10 --touch "$TOUCH" > "$OUT/sf_$k.json" &
    SF=$!
    sleep 1
  fi
  "$PY" tools/webcheck/phone_probe.py live "$OUT/dense" 10 | "$PY" -c "
import sys, json
d = json.loads(sys.stdin.read()); f = d['frames']; s = d['status']
print('fps', f['fps'], '| frame p50/p95', f['interval_ms']['p50'], f['interval_ms']['p95'],
      '| main p50/p95', f['main_thread_ms']['p50'], f['main_thread_ms']['p95'], '| alive', s['alive'])"
  if [ -n "$SERIAL" ]; then wait $SF; echo "    shown: $(cat "$OUT/sf_$k.json")"; fi
done
if [ "$CPU" != "0" ]; then
  # The recorders keep the last CPU frames: wait as if the device ran 20 fps (a weak device in a fight), finger down.
  if [ -n "$SERIAL" ]; then "$PY" tools/webcheck/sf_frames.py "$SERIAL" $(( CPU / 20 + 3 )) --touch "$TOUCH" > "$OUT/sf_cpu.json" & SF=$!; sleep 1; fi
  probe "cpu start $CPU" >/dev/null
  sleep $(( CPU / 20 + 1 ))
  probe "cpu read 16" | tee "$OUT/cpu.txt"
  [ -n "$SERIAL" ] && wait $SF
fi
if [ -n "$PLAN" ]; then
  "$PY" tools/webcheck/phone_probe.py parts "$OUT/parts" 8 "$PLAN" > "$OUT/parts.log" 2>&1
  tail -n 40 "$OUT/parts.log"
fi

if [ "$STOP" = "1" ]; then
  probe restore >/dev/null; probe "gfx auto 1" >/dev/null
  echo "after: $(probe gfx | cut -c1-160)"
  cdp blank
fi
