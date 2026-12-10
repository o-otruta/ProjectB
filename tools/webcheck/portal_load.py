"""Load timeline of a game page on a portal (CrazyGames) in Chrome on an Android device: for our build once it is on
the portal, and for other games to compare with.

Usage (setup as phone_cdp.py: adb forward to PHONE_CDP_PORT; the game page must already be open in a tab):
    python tools/webcheck/portal_load.py <url substring of the tab> <out dir> [--seconds 40] [--runs 1] [--serial <adb serial>]
                                         [--tap-text "Play now"] [--dismiss-aria Close] [--clear-origin https://<game files host>]...

Each run reloads the tab twice:
- first visit: the browser's HTTP cache is cleared (Network.clearBrowserCache: all sites, also the wasm code cache),
  the storage of each --clear-origin is cleared (Unity's IndexedDB data cache, Cache Storage, service workers), and
  every shader source is salted, so Chrome's program caches miss;
- repeat visit: same salt, caches as the first visit left them.
--tap-text: the portal starts the game only on a tap of this button; the script taps its centre (a real touch) and times
count from the tap. On Android the portal shows a "Play in the app" banner over the lower half of the page, and its edge
covers the centre of "Play now": the script first closes it (the button labelled --dismiss-aria, "Close"), then taps.
The portal starts loading the game in a hidden iframe as soon as the page opens, before the tap: requests before the
tap are reported separately.

The game runs in nested cross-origin iframes (out-of-process frames), so everything goes through Playwright, which
attaches to them: the load_timeline.py hook is added to the whole browser context while connected (it goes away with
the connection), requests come from Playwright's request events. Recorded per visit: requests (start, end, body
bytes), the hook in the game frame (WebAssembly compile, createUnityInstance and GetMetricsInfo for Unity games, GPU
program links, frames), a screenshot every 0.5 s with contact sheets (to read when the game is visibly ready) and,
with --serial, PSS of Chrome's processes after the visit (dumpsys meminfo).
"""
import argparse
import asyncio
import base64
import json
import os
import random
import re
import subprocess
import sys
import time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import load_timeline as lt  # noqa: E402
import phone_cdp  # noqa: E402

ADB = os.environ.get('ADB', r'C:\Program Files\Unity\Hub\Editor\6000.5.5f1\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe')

FRAME_JS = """() => { const L = window.__lt; if (!L) return null;
  return { href: location.href, frames: L.frames.length, links: L.links.length, marks: L.marks, origin: performance.timeOrigin }; }"""

FIND_TEXT_JS = """([text, aria]) => { const all = document.querySelectorAll('button, a, div[role=button]');
  for (const el of all) { const t = (el.innerText || '').trim().toLowerCase(), l = (el.getAttribute('aria-label') || '').toLowerCase();
    if (text ? t === text.toLowerCase() : l === aria.toLowerCase()) { const r = el.getBoundingClientRect();
    if (r.width > 0 && r.height > 0) return { x: r.x + r.width / 2, y: r.y + r.height / 2 }; } }
  return null; }"""


def chrome_pss(serial):
    """PSS (MB) of Chrome's processes from dumpsys meminfo: the browser, the GPU process (privileged) and renderers."""
    if not serial:
        return None
    out = subprocess.run([ADB, '-s', serial, 'shell', 'dumpsys', 'meminfo'], capture_output=True, text=True, timeout=60).stdout
    out = out.split('Total PSS by process:')[1].split('Total PSS by OOM')[0]  # processes repeat in the RSS and OOM sections
    rows = {}
    for m in re.finditer(r'([\d,]+)K: (com\.android\.chrome[^\s]*) \(pid (\d+)', out):
        rows[f'{m.group(2)}#{m.group(3)}'] = round(int(m.group(1).replace(',', '')) / 1024)
    renderers = sorted((v for k, v in rows.items() if 'sandboxed_process' in k), reverse=True)
    gpu = [v for k, v in rows.items() if 'privileged_process' in k]
    browser = [v for k, v in rows.items() if k.split('#')[0] == 'com.android.chrome']
    return {'renderers_MB': renderers[:5], 'gpu_MB': max(gpu) if gpu else None, 'browser_MB': browser[0] if browser else None}


def contact_sheets(shots, out_dir, per_sheet=24):
    try:
        from PIL import Image, ImageDraw
    except ImportError:
        return []
    paths = []
    for s in range(0, len(shots), per_sheet):
        chunk = shots[s:s + per_sheet]
        ims = [Image.open(p) for _, p in chunk]
        w, h = ims[0].size
        tw, th = 240, int(h * 240 / w)
        cols = 6
        rows = (len(ims) + cols - 1) // cols
        sheet = Image.new('RGB', (cols * tw, rows * (th + 18)), 'black')
        d = ImageDraw.Draw(sheet)
        for i, ((t, _), im) in enumerate(zip(chunk, ims)):
            x, y = (i % cols) * tw, (i // cols) * (th + 18)
            sheet.paste(im.resize((tw, th)), (x, y + 18))
            d.text((x + 4, y + 2), f'{t:5.1f} s', fill='yellow')
        path = os.path.join(out_dir, f'sheet_{s // per_sheet:02d}.jpg')
        sheet.save(path, quality=80)
        paths.append(path)
    return paths


async def tap(cdp, pos):
    await cdp.send('Input.dispatchTouchEvent', {'type': 'touchStart', 'touchPoints': [{'x': pos['x'], 'y': pos['y'], 'id': 1}]})
    await asyncio.sleep(0.06)
    await cdp.send('Input.dispatchTouchEvent', {'type': 'touchEnd', 'touchPoints': []})


async def find(page, text=None, aria=None):
    try:
        return await page.evaluate(FIND_TEXT_JS, [text, aria])
    except Exception:
        return None


async def visit(page, cdp, url, out_dir, cold, seconds, serial, tap_text, clear_origins, dismiss_aria):
    os.makedirs(out_dir, exist_ok=True)
    if cold:
        await cdp.send('Network.clearBrowserCache')
        for o in clear_origins:
            await cdp.send('Storage.clearDataForOrigin', {'origin': o, 'storageTypes': 'all'})
    finished = []
    on_done = lambda r: finished.append(r)  # noqa: E731
    page.on('requestfinished', on_done)
    await page.bring_to_front()
    wall0 = time.time()
    await cdp.send('Page.navigate', {'url': url})
    tap_wall = None
    if tap_text:
        while time.time() - wall0 < 30 and not await find(page, text=tap_text):
            await asyncio.sleep(0.2)
        await asyncio.sleep(1.5)  # hydration; the app banner slides in after the button shows
        if dismiss_aria:
            pos = await find(page, aria=dismiss_aria)
            if pos:
                await tap(cdp, pos)
                await asyncio.sleep(0.6)
        pos = await find(page, text=tap_text)
        if pos:
            await tap(cdp, pos)
            tap_wall = time.time()
    base = tap_wall or wall0
    shots = []
    size = await page.evaluate('() => [innerWidth, innerHeight]')
    while time.time() - base < seconds:
        t = time.time() - base
        try:
            shot = await cdp.send('Page.captureScreenshot', {'format': 'jpeg', 'quality': 45,
                                                             'clip': {'x': 0, 'y': 0, 'width': size[0], 'height': size[1], 'scale': 0.5}})
            path = os.path.join(out_dir, f'shot_{t:05.1f}.jpg')
            with open(path, 'wb') as f:
                f.write(base64.b64decode(shot['data']))
            shots.append((round(t, 1), path))
        except Exception:
            pass
        await asyncio.sleep(max(0.0, 0.5 - (time.time() - base - t)))
    page.remove_listener('requestfinished', on_done)

    best, best_frame = None, None
    rank = lambda i: ('game-files' in i['href'], i['links'], i['frames'])  # noqa: E731
    for fr in page.frames:
        try:
            info = await fr.evaluate(FRAME_JS)
        except Exception:
            continue
        if info and (best is None or rank(info) > rank(best)):
            best, best_frame = info, fr
    raw = await best_frame.evaluate(lt.COLLECT_JS) if best_frame else None
    mem = chrome_pss(serial)

    rows = []
    for r in finished:
        try:
            tm = r.timing
            sz = await r.sizes()
        except Exception:
            continue
        start = tm['startTime'] / 1000.0  # epoch seconds
        rows.append({'url': r.url[:160], 'frame': (r.frame.url[:80] if r.frame else None), 'type': r.resource_type,
                     't': round((start - base) * 1000), 't_end': round((start - base) * 1000 + max(tm['responseEnd'], 0)),
                     'bytes': sz.get('responseBodySize', 0) + sz.get('responseHeadersSize', 0)})
    rows.sort(key=lambda r: r['t'])
    after_tap = [r for r in rows if r['t'] >= -200] if tap_wall else rows
    before_tap = [r for r in rows if r['t'] < -200 and 'game-files' in r['url']] if tap_wall else []
    big = [{'url': r['url'], 't': r['t'], 't_end': r['t_end'], 'MB': round(r['bytes'] / 1e6, 2)} for r in after_tap if r['bytes'] > 300_000]
    game_offset = round((best['origin'] / 1000.0 - base) * 1000) if best else None  # game frame's time origin after the tap
    result = {
        'cold': cold, 'tap_s_after_navigate': round(tap_wall - wall0, 2) if tap_wall else None,
        'requests_after_tap': len(after_tap), 'MB_after_tap': round(sum(r['bytes'] for r in after_tap) / 1e6, 2),
        'big_files_after_tap': big, 'game_files_before_tap': len(before_tap),
        'game_MB_before_tap': round(sum(r['bytes'] for r in before_tap) / 1e6, 2), 'last_big_end_ms': max((b['t_end'] for b in big), default=None),
        'game_frame': best and best['href'][:160], 'game_frame_origin_ms': game_offset,
        'frame_origins': sorted({'/'.join(f.url.split('/')[:3]) for f in page.frames if f.url.startswith('http')}),
        'memory': mem, 'shots': len(shots), 'sheets': contact_sheets(shots, out_dir),
        'timeline': lt.summarize(raw) if raw else None,
    }
    with open(os.path.join(out_dir, 'visit.json'), 'w', encoding='utf-8') as f:
        json.dump({'result': result, 'requests': rows, 'raw': raw}, f, ensure_ascii=False)
    return result


async def run_once(a, run):
    from playwright.async_api import async_playwright
    salt = json.dumps('pb-portal-%d' % random.randrange(1 << 30))
    async with async_playwright() as p:
        browser = await p.chromium.connect_over_cdp(phone_cdp.CDP_URL)
        page = next((pg for ctx in browser.contexts for pg in ctx.pages if a.match in pg.url), None)
        if page is None:
            sys.exit(f'no tab whose address contains {a.match!r}')
        url = page.url
        await page.context.add_init_script(lt.HOOK.replace('SALT', salt))
        cdp = await page.context.new_cdp_session(page)
        await cdp.send('Page.enable')
        await cdp.send('Network.enable')
        for name, cold in (('first', True), ('repeat', False)):
            res = await visit(page, cdp, url, os.path.join(a.out, f'run{run}_{name}'), cold, a.seconds, a.serial, a.tap_text, a.clear_origin, a.dismiss_aria)
            tl = res['timeline'] or {}
            print(f"run {run} {name}: tap {res['tap_s_after_navigate']} s after navigate; after the tap {res['requests_after_tap']} requests, "
                  f"{res['MB_after_tap']} MB (game files before the tap: {res['game_files_before_tap']}, {res['game_MB_before_tap']} MB), last big file ends {res['last_big_end_ms']} ms; game frame origin {res['game_frame_origin_ms']} ms; "
                  f"unity ready {tl.get('instance_ready_ms')}, first screen draw {tl.get('first_screen_draw_ms')}, links {tl.get('links')}; "
                  f"memory {res['memory']}", flush=True)
            print('  game frame:', res['game_frame'], flush=True)
            print('  big files:', json.dumps(res['big_files_after_tap'])[:1200], flush=True)
            print('  sheets:', res['sheets'], flush=True)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('match')
    ap.add_argument('out')
    ap.add_argument('--seconds', type=float, default=40)
    ap.add_argument('--runs', type=int, default=1)
    ap.add_argument('--serial')
    ap.add_argument('--tap-text')
    ap.add_argument('--clear-origin', action='append', default=[])
    ap.add_argument('--dismiss-aria', default='Close')
    a = ap.parse_args()
    for run in range(a.runs):
        asyncio.run(run_once(a, run))


if __name__ == '__main__':
    main()
