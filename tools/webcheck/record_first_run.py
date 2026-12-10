"""Record a new player's first minute of a Unity WebGL build in a desktop browser (mouse and keyboard).

A fresh browser profile has no save, so the build opens the first run (FTUE). The page is recorded from opening, the
loader included, in a 907x510 window at DPR 1 (the small CrazyGames iframe). The scripted player:
  1. waits on the controls picture for a moment (nothing moves until the first step);
  2. holds the left mouse button and leads the hero along a figure-eight, as the picture shows;
  3. then kites with WASD; on a LevelUp (the HUD's level pill is covered) it reads the step for a moment and
     clicks the middle card;
  4. uses the ultimate (Space) a few seconds after the first card, when its ring is up.

Usage:
    python tools/webcheck/record_first_run.py <url> [chrome|msedge] [out dir] [seconds of play] [--viewport 907x510]

Writes <out dir>/first_run_<browser>.webm (Playwright's recording), an .mp4 copy when ffmpeg is on PATH, and
timeline.json with the moments of each step (seconds from page open).
"""
import argparse
import io
import json
import math
import os
import shutil
import subprocess
import time

from PIL import Image, ImageStat
from playwright.sync_api import sync_playwright

parser = argparse.ArgumentParser()
parser.add_argument('url')
parser.add_argument('channel', nargs='?', default='chrome', choices=['chrome', 'msedge', 'chromium'])
parser.add_argument('out_dir', nargs='?', default='Builds/webcheck/first_run')
parser.add_argument('seconds', nargs='?', type=float, default=60.0, help='seconds of play after the loader hides')
parser.add_argument('--viewport', default='907x510', help='CSS viewport, DPR is always 1')
args = parser.parse_args()
os.makedirs(args.out_dir, exist_ok=True)
width, height = (int(v) for v in args.viewport.lower().split('x'))

# The yellow level pill at the top-left of the HUD (share of the window): bright in the fight, gone under a LevelUp
# (the mean brightness of the whole frame barely changes: the night arena is dark already).
LEVEL_PILL = (0.066, 0.024, 0.127, 0.059)
# Middle card of the LevelUp row, as a share of the window (landscape).
CARD_AT = (0.5, 0.52)

timeline = []
t_open = 0.0


def mark(event):
    timeline.append({'t': round(time.time() - t_open, 2), 'event': event})
    print(f"{timeline[-1]['t']:7.2f} s  {event}")


def wait_loader(page, timeout_s):
    start = time.time()
    while time.time() - start < timeout_s:
        hidden = page.evaluate("() => { const b = document.querySelector('#unity-loading-bar'); return !b || b.style.display === 'none'; }")
        if hidden:
            return True
        page.wait_for_timeout(100)
    return False


def hud_covered(page):
    png = page.screenshot(type='png')
    image = Image.open(io.BytesIO(png)).convert('RGB')
    w, h = image.size
    box = (int(LEVEL_PILL[0] * w), int(LEVEL_PILL[1] * h), int(LEVEL_PILL[2] * w), int(LEVEL_PILL[3] * h))
    r, g, b = ImageStat.Stat(image.crop(box)).mean
    return r < 80 and g < 80


with sync_playwright() as p:
    launch = {'headless': True, 'args': ['--enable-gpu', '--ignore-gpu-blocklist', '--autoplay-policy=no-user-gesture-required']}
    if args.channel != 'chromium':
        launch['channel'] = args.channel
    browser = p.chromium.launch(**launch)
    context = browser.new_context(viewport={'width': width, 'height': height}, device_scale_factor=1,
                                  record_video_dir=args.out_dir, record_video_size={'width': width, 'height': height})
    page = context.new_page()
    t_open = time.time()
    page.goto(args.url, wait_until='load', timeout=120000)
    mark('page loaded')
    if not wait_loader(page, 90):
        mark('loader never hid')
    else:
        mark('loader hidden: first run starts')
        play_start = time.time()

        page.wait_for_timeout(2500)
        mark('controls picture read, first step with the mouse')
        cx, cy = width * 0.5, height * 0.5
        page.mouse.move(cx + 160, cy)
        page.mouse.down()
        steps = 70
        for i in range(steps + 1):
            a = 2 * math.pi * i / steps
            page.mouse.move(cx + 160 * math.cos(a), cy + 90 * math.sin(2 * a))
            page.wait_for_timeout(90)
        page.mouse.up()
        mark('mouse released, keys from now')

        keys = ['d', 's', 'a', 'w']
        k = 0
        cards = 0
        ultimate_at = None
        while time.time() - play_start < args.seconds:
            key = keys[k % 4]
            page.keyboard.down(key)
            page.wait_for_timeout(800)
            page.keyboard.up(key)
            k += 1

            if hud_covered(page):
                cards += 1
                mark(f'LevelUp {cards}: cards up')
                page.wait_for_timeout(1800)
                page.mouse.click(width * CARD_AT[0], height * CARD_AT[1])
                mark(f'LevelUp {cards}: middle card clicked')
                page.wait_for_timeout(600)
                if ultimate_at is None:
                    ultimate_at = time.time() + 3.0

            if ultimate_at is not None and time.time() >= ultimate_at:
                page.keyboard.press('Space')
                mark('ultimate (Space)')
                ultimate_at = float('inf')
        mark('recording ends')

    video = page.video
    context.close()
    browser.close()
    src = video.path()

name = f'first_run_{args.channel}'
webm = os.path.join(args.out_dir, name + '.webm')
shutil.move(src, webm)
with open(os.path.join(args.out_dir, 'timeline.json'), 'w', encoding='utf-8') as f:
    json.dump({'url': args.url, 'channel': args.channel, 'viewport': args.viewport, 'timeline': timeline}, f, indent=2)
if shutil.which('ffmpeg'):
    mp4 = os.path.join(args.out_dir, name + '.mp4')
    subprocess.run(['ffmpeg', '-y', '-loglevel', 'error', '-i', webm, '-c:v', 'libx264', '-pix_fmt', 'yuv420p',
                    '-crf', '20', mp4], check=False)
print('video:', webm)
