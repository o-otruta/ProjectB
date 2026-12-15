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
import urllib.request

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import load_timeline as lt  # noqa: E402
import cdp_raw  # noqa: E402
from portal_load import ADB, FIND_TEXT_JS, tap  # noqa: E402

NEW_TAB_URL = 'data:text/html,projectb-blank'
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


async def build_target(a):
    """Our build's tab, as a bare CDP target. --new-tab: close the build's tabs and open a fresh one by an intent."""
    if not a.new_tab:
        target = cdp_raw.find_build_target(a.target)
        if target is None:
            sys.exit('no tab with the build: open it with phone_cdp.py load first')
        return target
    # A reused tab process keeps the previous run's memory for a while (PSS before, the RSS peak): close the build's
    # tabs and open a new one, so the game gets a renderer of its own.
    for t in cdp_raw._http('/json/list'):
        url = t.get('url', '')
        if t.get('type') == 'page' and (url.startswith(cdp_raw.LOCAL_ORIGINS) or url == cdp_raw.BLANK_URL
                                        or url.startswith(NEW_TAB_URL)):
            with urllib.request.urlopen(cdp_raw.CDP_HTTP + '/json/close/' + t['id'], timeout=10):
                pass  # the reply is plain text ("Target is closing"), not JSON
    await asyncio.sleep(3)
    subprocess.run([ADB, '-s', a.serial, 'shell', 'am', 'start', '-a', 'android.intent.action.VIEW', '-d', NEW_TAB_URL,
                    '-n', 'com.android.chrome/com.google.android.apps.chrome.Main'], capture_output=True, timeout=30)
    for _ in range(60):
        await asyncio.sleep(0.5)
        target = next((t for t in cdp_raw._http('/json/list')
                       if t.get('type') == 'page' and t.get('url', '').startswith(NEW_TAB_URL)), None)
        if target:
            return target
    sys.exit('Chrome opened no new tab: open one by hand and run without --new-tab')


async def measure_ours(a):
    """Our build over a bare CDP socket to its tab only (cdp_raw, task 58): Playwright attaches to every tab."""
    async with cdp_raw.BuildTab(await build_target(a)) as tab:
        await tab.bring_to_front()
        await tab.send('Page.enable')
        await tab.send('Page.navigate', {'url': 'about:blank'})
        await asyncio.sleep(8)
        snap_a = pss(a.serial)
        await tab.send('Network.clearBrowserCache')
        for o in (a.clear_origin or [cdp_raw.origin(a.target)]):
            await tab.send('Storage.clearDataForOrigin', {'origin': o, 'storageTypes': 'all'})
        # The hook keeps unityInstance for GetMetricsInfo.
        script = await tab.send('Page.addScriptToEvaluateOnNewDocument',
                                {'source': lt.HOOK.replace('SALT', json.dumps('mem%d' % time.time()))})
        sampler = Sampler(a.serial)
        sampler.start()
        await tab.send('Page.navigate', {'url': a.target})
        t0 = time.time()
        while time.time() - t0 < a.seconds:
            await asyncio.sleep(0.5)
        snap_c = pss(a.serial)
        sampler.stop.set()
        sampler.join()
        frames = []
        try:
            frames.append(await asyncio.wait_for(tab.evaluate(FRAME_MEM), 10))
        except Exception:
            pass
        await tab.send('Page.removeScriptToEvaluateOnNewDocument', {'identifier': script['identifier']})
        try:  # stop the game: the build's tab goes blank
            await tab.send('Page.navigate', {'url': cdp_raw.BLANK_URL})
        except Exception:
            pass
    return report(a, snap_a, snap_a, snap_c, sampler, t0, frames)


async def measure_portal(a):
    """A game on a portal page. Still Playwright: it reads the game's cross-origin iframe."""
    from playwright.async_api import async_playwright
    async with async_playwright() as p:
        browser = await p.chromium.connect_over_cdp(cdp_raw.CDP_HTTP)
        page = next((pg for ctx in browser.contexts for pg in ctx.pages if a.target in pg.url), None)
        if page is None:
            sys.exit(f'no tab whose address contains {a.target!r}')
        url = page.url.split('?')[0]
        cdp = await page.context.new_cdp_session(page)
        await page.bring_to_front()
        await cdp.send('Page.enable')
        await page.goto('about:blank', wait_until='commit', timeout=15000)
        await asyncio.sleep(8)
        snap_a = pss(a.serial)
        await cdp.send('Network.clearBrowserCache')
        for o in (a.clear_origin or [cdp_raw.origin(url)]):
            await cdp.send('Storage.clearDataForOrigin', {'origin': o, 'storageTypes': 'all'})
        sampler = Sampler(a.serial)
        sampler.start()
        await cdp.send('Page.navigate', {'url': url})
        t0 = time.time()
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
        try:  # stop the game: the portal page goes back to its "Play now" state
            await page.goto(url, wait_until='commit', timeout=15000)
        except Exception:
            pass
    return report(a, snap_a, snap_b, snap_c, sampler, t0, frames)


def report(a, snap_a, snap_b, snap_c, sampler, t0, frames):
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
    res = asyncio.run(measure_portal(a) if a.portal else measure_ours(a))
    os.makedirs(os.path.dirname(os.path.abspath(a.out)), exist_ok=True)
    with open(a.out, 'w', encoding='utf-8') as f:
        json.dump(res, f, ensure_ascii=False)
    short = {k: v for k, v in res.items() if k not in ('snapshots', 'rss_samples', 'frames')}
    short['frames'] = [(f['canvas'], round(f['jsUsedMB'] or 0), f['wasmMB'] and round(f['wasmMB'])) for f in res['frames']]
    print(json.dumps(short, ensure_ascii=False))


if __name__ == '__main__':
    main()
