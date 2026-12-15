"""Count the frames Chrome shows on an Android device without DevTools: SurfaceFlinger's present times of the page's
layer (backlog task 58 — a DevTools session can slow the page, this one cannot).

Usage:
    python tools/webcheck/sf_frames.py <adb serial> [seconds] [--touch X,Y]

--touch holds a finger at X,Y (device pixels) for the whole window with adb input swipe, as a player on the joystick
does: without a touch Android keeps Chrome on the little cores (backlog task 57). The swipe moves 2 px, so the hero
barely moves; on a menu pick a spot without buttons.

SurfaceFlinger keeps the last ~127 present times of a layer, so the dump is read every second and merged. Chrome has
two ChromeChildSurface layers; the one with fresh frames is used. Prints fps and frame intervals (ms).
"""
import json
import os
import subprocess
import sys
import time

ADB = os.environ.get('ADB', r'C:\Program Files\Unity\Hub\Editor\6000.5.5f1\Editor\Data\PlaybackEngines\AndroidPlayer'
                            r'\SDK\platform-tools\adb.exe')
NO_TIME = 9223372036854775807


def adb(serial, *args):
    return subprocess.run([ADB, '-s', serial, *args], capture_output=True, text=True, timeout=30).stdout


def presents(serial, layer):
    lines = adb(serial, 'shell', f"dumpsys SurfaceFlinger --latency '{layer}'").split('\n')[1:]
    times = []
    for line in lines:
        cols = line.split()
        if len(cols) == 3 and cols[1].isdigit():
            t = int(cols[1])
            if 0 < t < NO_TIME:
                times.append(t)
    return times


def chrome_layer(serial):
    layers = [l.strip() for l in adb(serial, 'shell', 'dumpsys SurfaceFlinger --list').split('\n')
              if 'ChromeChildSurface' in l]
    best, newest = None, 0
    for layer in layers:
        times = presents(serial, layer)
        if times and times[-1] > newest:
            best, newest = layer, times[-1]
    if best is None:
        sys.exit('no Chrome page layer with frames: is Chrome in front and the build drawing?')
    return best


def main():
    if len(sys.argv) < 2:
        sys.exit(__doc__)
    serial = sys.argv[1]
    seconds = float(sys.argv[2]) if len(sys.argv) > 2 and not sys.argv[2].startswith('--') else 10.0
    touch = None
    if '--touch' in sys.argv:
        touch = sys.argv[sys.argv.index('--touch') + 1].split(',')
    layer = chrome_layer(serial)
    finger = None
    if touch:
        x, y = int(touch[0]), int(touch[1])
        finger = subprocess.Popen([ADB, '-s', serial, 'shell', 'input', 'swipe', str(x), str(y), str(x + 2), str(y),
                                   str(int((seconds + 2) * 1000))])
        time.sleep(1.0)  # the threads move to the big cores within a frame or two; skip the first second anyway
    seen = set()
    start = time.time()
    while True:
        seen.update(presents(serial, layer))
        if time.time() - start >= seconds:
            break
        time.sleep(1.0)
    if finger:
        finger.wait(timeout=seconds + 10)
    times = sorted(seen)
    # Only the window itself: the first dump also holds ~3 s of frames from before it.
    window_start = times[-1] - int(seconds * 1e9)
    times = [t for t in times if t >= window_start]
    gaps = sorted((b - a) / 1e6 for a, b in zip(times, times[1:]))
    if len(gaps) < 5:
        sys.exit(f'{len(gaps) + 1 if times else 0} frames in the window: is the build drawing in front?')
    q = lambda p: round(gaps[min(len(gaps) - 1, int(len(gaps) * p))], 1)  # noqa: E731
    span = (times[-1] - times[0]) / 1e9
    print(json.dumps({'layer': layer.split('#')[-1], 'touch': bool(touch), 'seconds': round(span, 1),
                      'fps': round(len(gaps) / span, 1), 'interval_ms': {'p50': q(0.5), 'p95': q(0.95),
                                                                         'max': round(gaps[-1], 1)}}))


if __name__ == '__main__':
    main()
