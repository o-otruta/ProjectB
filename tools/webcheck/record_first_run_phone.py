"""Record a new player's first minute of a Unity WebGL build on an Android phone in portrait (touch).

The phone's own screen recorder (adb screenrecord) films everything from opening the page, the loader included. The
build's storage is cleared first, so the build opens the first run (FTUE). The scripted player:
  1. waits on the controls picture for a moment (nothing moves until the first step);
  2. puts a finger down and leads the hero along a figure-eight, as the picture shows (real touches: adb input
     motionevent, the floating joystick);
  3. then runs in short drags; on a LevelUp (the HUD's level pill is covered) it reads the step for a moment and taps
     the middle card;
  4. taps the ultimate a few seconds after the first card, when its ring is up.
Card and ultimate taps go through Chrome DevTools (Input.dispatchTouchEvent at page coordinates); movement uses the
device's touchscreen.

Setup as for phone_cdp.py (DevTools forward on PHONE_CDP_PORT, adb reverse of the server port, Chrome in front).

Usage:
    python tools/webcheck/record_first_run_phone.py <url> <out dir> [seconds of play] --serial <adb serial>

Writes <out dir>/first_run_phone.mp4 and timeline.json (seconds from the start of the recording).
"""
import argparse
import asyncio
import json
import math
import os
import subprocess
import time

from playwright.async_api import async_playwright

from phone_cdp import CDP_URL, LOADER_HIDDEN_JS, VISIBLE_CANVAS_JS, origin, pick_page

ADB_DEFAULT = r'C:\Program Files\Unity\Hub\Editor\6000.5.5f1\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe'
DEVICE_VIDEO = '/sdcard/projectb_first_run.mp4'
# Portrait layout, as shares of the visible canvas.
LEVEL_PILL = (0.03, 0.066, 0.13, 0.079)   # the yellow level pill under the timer
MIDDLE_CARD = (0.5, 0.49)
ULTIMATE = (0.876, 0.878)

parser = argparse.ArgumentParser()
parser.add_argument('url')
parser.add_argument('out_dir')
parser.add_argument('seconds', nargs='?', type=float, default=60.0, help='seconds of play after the loader hides')
parser.add_argument('--serial', required=True)
parser.add_argument('--adb', default=ADB_DEFAULT)
args = parser.parse_args()
os.makedirs(args.out_dir, exist_ok=True)

timeline = []
t_rec = 0.0


def mark(event):
    timeline.append({'t': round(time.time() - t_rec, 2), 'event': event})
    print(f"{timeline[-1]['t']:7.2f} s  {event}")


def adb(*cmd, wait=True):
    full = [args.adb, '-s', args.serial, *cmd]
    return subprocess.run(full, capture_output=True, text=True) if wait else subprocess.Popen(full)


def screen_size():
    out = adb('shell', 'wm', 'size').stdout
    sizes = [line.split(':')[1].strip() for line in out.splitlines() if 'size' in line]
    w, h = sizes[-1].split('x')   # the override size when there is one
    return int(w), int(h)


def finger(script):
    """Runs a list of (kind, x, y) touchscreen events and sleeps in one adb shell call."""
    parts = []
    for step in script:
        parts.append(f'sleep {step[1]}' if step[0] == 'sleep' else f'input motionevent {step[0]} {int(step[1])} {int(step[2])}')
    adb('shell', '; '.join(parts))


async def level_pill_covered(cdp, canvas):
    import base64
    import io
    from PIL import Image, ImageStat
    x0, y0, x1, y1 = LEVEL_PILL
    clip = {'x': canvas['x'] + x0 * canvas['w'], 'y': canvas['y'] + y0 * canvas['h'],
            'width': (x1 - x0) * canvas['w'], 'height': (y1 - y0) * canvas['h'], 'scale': 1}
    shot = await cdp.send('Page.captureScreenshot', {'format': 'png', 'clip': clip})
    r, g, b = ImageStat.Stat(Image.open(io.BytesIO(base64.b64decode(shot['data']))).convert('RGB')).mean
    return r < 80 and g < 80


async def tap(cdp, canvas, share):
    x, y = canvas['x'] + share[0] * canvas['w'], canvas['y'] + share[1] * canvas['h']
    await cdp.send('Input.dispatchTouchEvent', {'type': 'touchStart', 'touchPoints': [{'x': x, 'y': y, 'id': 7}]})
    await asyncio.sleep(0.08)
    await cdp.send('Input.dispatchTouchEvent', {'type': 'touchEnd', 'touchPoints': []})


async def main():
    global t_rec
    sw, sh = screen_size()
    cx, cy = sw * 0.5, sh * 0.66
    adb('shell', 'rm', '-f', DEVICE_VIDEO)
    async with async_playwright() as p:
        browser = await p.chromium.connect_over_cdp(CDP_URL)
        page = await pick_page(browser, args.url)
        cdp = await page.context.new_cdp_session(page)
        await page.bring_to_front()
        await cdp.send('Page.enable')
        await cdp.send('Storage.clearDataForOrigin', {'origin': origin(args.url), 'storageTypes': 'all'})
        await cdp.send('Page.navigate', {'url': 'about:blank#projectb-build'})
        await asyncio.sleep(1.0)

        recorder = adb('shell', 'screenrecord', '--bit-rate', '12000000', '--time-limit', '180', DEVICE_VIDEO, wait=False)
        await asyncio.sleep(1.0)
        t_rec = time.time()
        mark('recording starts')
        await cdp.send('Page.navigate', {'url': args.url})
        while time.time() - t_rec < 120:
            try:
                if await page.evaluate(LOADER_HIDDEN_JS):
                    break
            except Exception:
                pass
            await asyncio.sleep(0.2)
        mark('loader hidden: first run starts')
        play_start = time.time()
        canvas = await page.evaluate(VISIBLE_CANVAS_JS)

        await asyncio.sleep(2.5)
        mark('controls picture read, finger down on a figure-eight')
        loop = [('DOWN', cx + 170, cy)]
        steps = 28
        for i in range(1, steps + 1):
            a = 2 * math.pi * i / steps
            loop.append(('MOVE', cx + 170 * math.cos(a), cy + 110 * math.sin(2 * a)))
        loop.append(('UP', cx + 170, cy))
        finger(loop)
        mark('finger up, short drags from now')

        directions = [(0, -1), (1, 0), (0, 1), (-1, 0)]
        k = 0
        cards = 0
        ultimate_at = None
        while time.time() - play_start < args.seconds:
            dx, dy = directions[k % 4]
            k += 1
            finger([('DOWN', cx, cy), ('MOVE', cx + dx * 60, cy + dy * 60), ('MOVE', cx + dx * 150, cy + dy * 150),
                    ('sleep', 1.2), ('UP', cx + dx * 150, cy + dy * 150)])
            if await level_pill_covered(cdp, canvas):
                cards += 1
                mark(f'LevelUp {cards}: cards up')
                await asyncio.sleep(1.8)
                await tap(cdp, canvas, MIDDLE_CARD)
                mark(f'LevelUp {cards}: middle card tapped')
                await asyncio.sleep(0.6)
                if ultimate_at is None:
                    ultimate_at = time.time() + 3.0
            if ultimate_at is not None and time.time() >= ultimate_at:
                await tap(cdp, canvas, ULTIMATE)
                mark('ultimate tapped')
                ultimate_at = float('inf')
        mark('recording ends')

    adb('shell', 'pkill', '-INT', 'screenrecord')
    try:
        recorder.wait(timeout=15)
    except subprocess.TimeoutExpired:
        recorder.kill()
    await asyncio.sleep(1.5)
    local = os.path.join(args.out_dir, 'first_run_phone.mp4')
    adb('pull', DEVICE_VIDEO, local)
    adb('shell', 'rm', '-f', DEVICE_VIDEO)
    with open(os.path.join(args.out_dir, 'timeline.json'), 'w', encoding='utf-8') as f:
        json.dump({'url': args.url, 'serial': args.serial, 'screen': [sw, sh], 'canvas_css': canvas,
                   'timeline': timeline}, f, indent=2)
    print('video:', local)


if __name__ == '__main__':
    asyncio.run(main())
