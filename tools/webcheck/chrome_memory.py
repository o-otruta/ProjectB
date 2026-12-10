"""Memory of a game in Chrome on an Android device, measured the same way for our build and for a game on a portal page
(CrazyGames): the budget check for devices with 4 GB of memory.

Usage (setup as phone_cdp.py: adb forward to PHONE_CDP_PORT; for our build adb reverse to the local server):
    python tools/webcheck/chrome_memory.py http://localhost:8125/ <out.json> --serial <adb serial>
    python tools/webcheck/chrome_memory.py crazygames.com/game/<game> <out.json> --portal --serial <adb serial> \
        --clear-origin https://<game>.game-files.crazygames.com --clear-origin https://games.crazygames.com

Cold visit (HTTP cache and the storage of the origins cleared). Back-to-back runs of our build: pass --new-tab, or the
tab's process still holds the previous run's memory and the game's growth and RSS peak read wrong. Snapshots of PSS per Chrome process (dumpsys meminfo,
the "Total PSS by process" section): A — the tab is blank; B — the portal page before "Play now" (for our build B = A);
C — --seconds after the tap or navigation. RSS per process every 0.25 s (adb ps) in between gives the peak.

The game's cost is the renderer processes that grew or appeared from B to C, and the growth of the GPU process. Totals
over all of Chrome do not work: while the game grows, Android compresses the memory of background tabs, and the total
barely moves. A portal game runs in its own process (cross-origin iframe), so its "before" is 0 and its "after" includes
an empty renderer's own cost; our build reuses the tab's process. Compare the "after" PSS of the game's process.
RSS counts shared libraries in every process: do not add it to PSS.
"""
import argparse
import asyncio
import json
import os
import re
import subprocess
import sys
import threading
import time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import load_timeline as lt  # noqa: E402
import phone_cdp  # noqa: E402
from portal_load import ADB, FIND_TEXT_JS, tap  # noqa: E402

FRAME_MEM = """() => { const c = document.querySelector('canvas'); const m = performance.memory || {};
  let u = null; try { u = window.__ltInst ? window.__ltInst.GetMetricsInfo() : null } catch (e) {}
  return { href: location.href, canvas: c ? [c.width, c.height] : null, jsUsedMB: m.usedJSHeapSize / 1e6, jsTotalMB: m.totalJSHeapSize / 1e6,
           wasmMB: u ? u.totalWASMHeapSize / 1e6 : null }; }"""


def pss(serial):
    """PSS (MB) per Chrome process: {pid: (kind, MB)}. Processes repeat in the RSS and OOM sections: read one section."""
    out = subprocess.run([ADB, '-s', serial, 'shell', 'dumpsys', 'meminfo'], capture_output=True, text=True, timeout=90).stdout
    out = out.split('Total PSS by process:')[1].split('Total PSS by OOM')[0]
    res = {}
    for m in re.finditer(r'([\d,]+)K: (com\.android\.chrome\S*) \(pid (\d+)', out):
        name = m.group(2)
        kind = 'renderer' if 'sandboxed' in name else 'gpu' if 'privileged' in name else 'browser' if name == 'com.android.chrome' else 'other'
        res[m.group(3)] = (kind, round(int(m.group(1).replace(',', '')) / 1024))
    return res


def growth(before, after, kind, min_mb=15):
    """Processes of one kind that grew by at least min_mb (or appeared) between two snapshots."""
    rows = []
    for pid, (k, v) in after.items():
        b = before.get(pid, (k, 0))[1]
        if k == kind and v - b >= min_mb:
            rows.append({'pid': pid, 'before': b, 'after': v, 'grow': v - b})
    return rows


class Sampler(threading.Thread):
    """RSS (MB) per Chrome process every 0.25 s: adb ps is fast, dumpsys is not."""

    def __init__(self, serial):
        super().__init__()
        self.serial, self.samples, self.stop = serial, [], threading.Event()

    def run(self):
        while not self.stop.is_set():
            t = time.time()
            out = subprocess.run([ADB, '-s', self.serial, 'shell', 'ps -A -o PID,RSS,NAME | grep com.android.chrome'],
                                 capture_output=True, text=True).stdout
            self.samples.append((t, {pid: int(r) // 1024 for pid, r in re.findall(r'(\d+)\s+(\d+)\s+com\.android\.chrome', out)}))
            time.sleep(max(0.0, 0.25 - (time.time() - t)))


async def find(page, text=None, aria=None):
    try:  # the page may be navigating: never wait on it for long
        return await asyncio.wait_for(page.evaluate(FIND_TEXT_JS, [text, aria]), 3)
    except Exception:
        return None


async def new_tab(browser, serial):
    """A new tab: over CDP, or (Chrome on Android often refuses Target.createTarget) through an Android intent."""
    try:
        return await browser.contexts[0].new_page()
    except Exception:
        pass
    known = {id(pg) for ctx in browser.contexts for pg in ctx.pages}
    subprocess.run([ADB, '-s', serial, 'shell', 'am', 'start', '-a', 'android.intent.action.VIEW', '-d',
                    'data:text/html,projectb-blank', '-n', 'com.android.chrome/com.google.android.apps.chrome.Main'],
                   capture_output=True, timeout=30)
    for _ in range(60):
        await asyncio.sleep(0.5)
        for ctx in browser.contexts:
            for pg in ctx.pages:
                if id(pg) not in known and pg.url.startswith('data:text/html,projectb-blank'):
                    return pg
    sys.exit('Chrome opened no new tab: open one by hand and run without --new-tab')


async def measure(a):
    from playwright.async_api import async_playwright
    async with async_playwright() as p:
        browser = await p.chromium.connect_over_cdp(phone_cdp.CDP_URL)
        if a.portal:
            page = next((pg for ctx in browser.contexts for pg in ctx.pages if a.target in pg.url), None)
            if page is None:
                sys.exit(f'no tab whose address contains {a.target!r}')
            url = page.url.split('?')[0]
        else:
            if a.new_tab:
                # A reused tab process keeps the previous run's memory for a while (PSS before, the RSS peak): close
                # the build's tabs and open a new one, so the game gets a renderer of its own.
                for pg in [pg for ctx in browser.contexts for pg in ctx.pages
                           if pg.url.startswith(phone_cdp.LOCAL_ORIGINS) or pg.url == phone_cdp.BLANK_URL]:
                    await pg.close()
                await asyncio.sleep(3)
                page = await new_tab(browser, a.serial)
            else:
                page = await phone_cdp.pick_page(browser, a.target)
            url = a.target
        cdp = await page.context.new_cdp_session(page)
        await page.bring_to_front()
        await cdp.send('Page.enable')
        await page.goto('about:blank', wait_until='commit', timeout=15000)
        await asyncio.sleep(8)
        snap_a = pss(a.serial)
        await cdp.send('Network.clearBrowserCache')
        for o in (a.clear_origin or [phone_cdp.origin(url)]):
            await cdp.send('Storage.clearDataForOrigin', {'origin': o, 'storageTypes': 'all'})
        script = None
        if not a.portal:  # the hook keeps unityInstance for GetMetricsInfo
            script = await cdp.send('Page.addScriptToEvaluateOnNewDocument', {'source': lt.HOOK.replace('SALT', json.dumps('mem%d' % time.time()))})
        sampler = Sampler(a.serial)
        sampler.start()
        await cdp.send('Page.navigate', {'url': url})
        t0, snap_b = time.time(), snap_a
        if a.portal:
            while time.time() - t0 < 30 and not await find(page, text=a.tap_text):
                await asyncio.sleep(0.2)
            await asyncio.sleep(1.5)  # the app banner slides in after the button shows; its edge covers the button
            pos = await find(page, aria=a.dismiss_aria)
            if pos:
                await tap(cdp, pos)
                await asyncio.sleep(0.6)
            await asyncio.sleep(3)
            snap_b = pss(a.serial)
            pos = await find(page, text=a.tap_text)
            if not pos:
                sampler.stop.set()
                sys.exit(f'no {a.tap_text!r} button on the page')
            t0 = time.time()
            await tap(cdp, pos)
        while time.time() - t0 < a.seconds:
            await asyncio.sleep(0.5)
        snap_c = pss(a.serial)
        sampler.stop.set()
        sampler.join()
        frames = []
        for fr in page.frames:
            try:
                frames.append(await fr.evaluate(FRAME_MEM))
            except Exception:
                pass
        if script:
            await cdp.send('Page.removeScriptToEvaluateOnNewDocument', {'identifier': script['identifier']})
        try:  # stop the game: our build's tab goes blank, a portal page goes back to its "Play now" state
            await page.goto(url if a.portal else phone_cdp.BLANK_URL, wait_until='commit', timeout=15000)
        except Exception:
            pass

    rend = growth(snap_b, snap_c, 'renderer')
    gpu = growth(snap_b, snap_c, 'gpu', min_mb=-10_000)
    pids = {r['pid'] for r in rend}
    gpu_pid = next((pid for pid, (k, _) in snap_c.items() if k == 'gpu'), None)
    before = [x for x in sampler.samples if x[0] < t0] or sampler.samples[:1]
    after = [x for x in sampler.samples if x[0] >= t0]
    peak = max(after, key=lambda x: sum(x[1].get(pid, 0) for pid in pids))
    return {
        'game_renderer_PSS_after_MB': sum(r['after'] for r in rend), 'game_renderer_PSS_grow_MB': sum(r['grow'] for r in rend),
        'game_renderers': rend, 'gpu_PSS_grow_MB': sum(g['grow'] for g in gpu), 'gpu': gpu,
        'portal_page_renderers': growth(snap_a, snap_b, 'renderer') if a.portal else [],
        'game_renderer_RSS_before_MB': sum(before[-1][1].get(pid, 0) for pid in pids),
        'game_renderer_RSS_peak_MB': sum(peak[1].get(pid, 0) for pid in pids), 'peak_s': round(peak[0] - t0, 1),
        'game_renderer_RSS_end_MB': sum(after[-1][1].get(pid, 0) for pid in pids),
        'gpu_RSS_before_MB': before[-1][1].get(gpu_pid), 'gpu_RSS_peak_MB': max(x[1].get(gpu_pid, 0) for x in after),
        'frames': [f for f in frames if f.get('canvas') or f.get('wasmMB')],
        'snapshots': {'blank': snap_a, 'before_tap': snap_b, 'loaded': snap_c}, 'rss_samples': sampler.samples,
    }


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument('target', help='our build: its URL; --portal: a substring of the open tab address')
    ap.add_argument('out')
    ap.add_argument('--serial', required=True)
    ap.add_argument('--portal', action='store_true')
    ap.add_argument('--clear-origin', action='append', default=[])
    ap.add_argument('--tap-text', default='Play now')
    ap.add_argument('--dismiss-aria', default='Close')
    ap.add_argument('--seconds', type=float, default=35)
    ap.add_argument('--new-tab', action='store_true', help='our build: close its tab and measure in a new one (fresh process)')
    a = ap.parse_args()
    res = asyncio.run(measure(a))
    os.makedirs(os.path.dirname(os.path.abspath(a.out)), exist_ok=True)
    with open(a.out, 'w', encoding='utf-8') as f:
        json.dump(res, f, ensure_ascii=False)
    short = {k: v for k, v in res.items() if k not in ('snapshots', 'rss_samples', 'frames')}
    short['frames'] = [(f['canvas'], round(f['jsUsedMB'] or 0), f['wasmMB'] and round(f['wasmMB'])) for f in res['frames']]
    print(json.dumps(short, ensure_ascii=False))


if __name__ == '__main__':
    main()
