"""Drive a Unity WebGL build in Chrome on an Android phone over CDP: open it, take screenshots, tap, hold the
joystick, measure Unity frames and read console warnings and errors.

Setup (adb is in the Unity Android SDK: <Unity>/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools):
    adb forward tcp:9333 localabstract:chrome_devtools_remote     # Chrome DevTools of the phone on 127.0.0.1:9333
    adb reverse tcp:8125 tcp:8125                                 # the phone reaches the PC server as localhost:8125
    python tools/webcheck/serve_br.py Builds/<folder> 8125         # keep running
Chrome must be open on the phone and in the foreground: a hidden tab does not render. Clean up afterwards:
adb reverse --remove tcp:8125, adb forward --remove tcp:9333.
Several devices: give each its own DevTools port (adb -s <serial> forward tcp:9334 ...) and pick it with the
PHONE_CDP_PORT environment variable (default 9333). Wi-Fi adb works the same way (adb pair, then adb connect).
Only the build's tab (localhost / 127.0.0.1) is used; the device's other tabs are never read. If Chrome refuses to
open a tab ("Could not create a Tab", e.g. behind its sign-in screen), open the address with an Android intent.

Usage:
    python tools/webcheck/phone_cdp.py load <url> <out dir> [--dpr X] [--fresh] [--nocache]
                                                                     open the build with the frame and console hooks
                                                                     (reloads the build's tab on any local port, or
                                                                     opens a new one: other tabs are left alone; brings
                                                                     it to the front, a tab behind another gets about
                                                                     one frame a second), wait for the loader, screenshot.
                                                                     --dpr: emulate window.devicePixelRatio X while it
                                                                     loads (CrazyGames sets 1 or the native ratio); the
                                                                     template reads it once, so the canvas keeps it after
                                                                     the script exits. --fresh: clear the build's storage
                                                                     first (always the first run, FTUE); --nocache: load
                                                                     past the HTTP cache (cold entry), other sites'
                                                                     cache untouched
    python tools/webcheck/phone_cdp.py shot <out dir> <name> [n] [gap s]
    python tools/webcheck/phone_cdp.py tap <x> <y>                  CSS px of the page
    python tools/webcheck/phone_cdp.py drag <x0> <y0> <dx> <dy> <seconds> <out dir> <tag>
                                                                     hold a touch drag (the joystick), screenshots while held
    python tools/webcheck/phone_cdp.py frames <seconds>             Unity frames over the next N seconds
    python tools/webcheck/phone_cdp.py log                          console warnings, errors, quality ladder steps and auto-pauses since load
    python tools/webcheck/phone_cdp.py info                         viewport, canvas, DPR, GPU
    python tools/webcheck/phone_cdp.py blank                        stop the build: its tab goes to about:blank (load reuses it)
    python tools/webcheck/phone_cdp.py trace [seconds] [out.json]   Chrome trace: how busy the build's main thread and
                                                                     the GPU process threads are, and on what (only these
                                                                     two processes are kept; others are dropped unread);
                                                                     long_tasks: the longest main-thread tasks (45 ms+),
                                                                     what ran inside and what the GPU process did meanwhile

- A new address (another port) has its own storage, so the build opens the first run at once (FTUE).
- Frames are counted like check_webgl.py: a requestAnimationFrame / setTimeout callback that issues WebGL draws
  is one Unity frame; main_thread_ms is its cost on the CPU. The hooks only count, they do not change rendering.
- Screenshots are in device pixels (CSS px x devicePixelRatio), clipped to the visible part of the canvas.
"""
import asyncio
import base64
import json
import os
import sys
import time

from playwright.async_api import async_playwright

CDP_URL = 'http://127.0.0.1:' + os.environ.get('PHONE_CDP_PORT', '9333')
LOCAL_ORIGINS = ('http://localhost:', 'http://127.0.0.1:')
# Where the 'blank' command parks the build's tab; 'load' takes that tab again (Chrome on Android refuses new tabs
# over CDP).
BLANK_URL = 'about:blank#projectb-build'

HOOK_JS = r"""
(() => {
  const P = WebGL2RenderingContext.prototype;
  let drew = false;
  for (const name of ['drawElements', 'drawArrays', 'drawElementsInstanced', 'drawArraysInstanced', 'drawRangeElements']) {
    const orig = P[name];
    if (orig) P[name] = function(...a) { drew = true; return orig.apply(this, a); };
  }
  const frames = []; window.__unityFrames = frames;
  const wrap = (fn, via) => function(...a) {
    drew = false; const t = performance.now();
    try { return fn.apply(this, a); }
    finally { if (drew) { frames.push(t, performance.now() - t, via); if (frames.length > 60000) frames.splice(0, 30000); } }
  };
  const raf = window.requestAnimationFrame.bind(window);
  window.requestAnimationFrame = (fn) => raf(wrap(fn, 0));
  const st = window.setTimeout.bind(window);
  window.setTimeout = (fn, ms, ...rest) => st(typeof fn === 'function' ? wrap(fn, 1) : fn, ms, ...rest);
  const log = []; window.__log = log; const t0 = performance.now();
  const stamp = () => +((performance.now() - t0) / 1000).toFixed(2);
  for (const k of ['error', 'warn']) {
    const o = console[k].bind(console);
    console[k] = (...a) => { try { log.push({ t: stamp(), k, m: a.map(String).join(' ').slice(0, 400) }); } catch (e) {} return o(...a); };
  }
  // Quality ladder decisions and auto-pauses (DevLog in probe builds) are kept too: the log shows when and why the
  // level changed or the run paused.
  const info = console.log.bind(console);
  console.log = (...a) => { try { const m = a.map(String).join(' ');
    if (m.indexOf('[GraphicsQuality]') >= 0) log.push({ t: stamp(), k: 'gfx', m: m.slice(0, 400) });
    else if (m.indexOf('[WebBrowserLifecycle]') >= 0 || m.indexOf('[HiddenPageRunGuard]') >= 0)
      log.push({ t: stamp(), k: 'pause', m: m.slice(0, 400) }); } catch (e) {} return info(...a); };
  window.addEventListener('error', e => log.push({ t: stamp(), k: 'pageerror', m: String(e.message).slice(0, 400) }));
})();
"""

FRAMES_JS = """(seconds) => new Promise(resolve => {
  const f = window.__unityFrames, since = performance.now();
  if (!f) { resolve('no hook: open the build with the load command first'); return; }
  setTimeout(() => {
    const starts = [], main = [], gaps = [];
    for (let i = 0; i + 2 < f.length; i += 3) if (f[i] >= since) { starts.push(f[i]); main.push(f[i + 1]); }
    for (let i = 1; i < starts.length; i++) gaps.push(starts[i] - starts[i - 1]);
    const stats = (a) => { if (!a.length) return null; a = a.slice().sort((x, y) => x - y);
      const q = (p) => +a[Math.min(a.length - 1, Math.floor(a.length * p))].toFixed(2);
      return { n: a.length, p50: q(0.5), p95: q(0.95), p99: q(0.99), max: +a[a.length - 1].toFixed(2) }; };
    resolve({ seconds, fps: +(starts.length / seconds).toFixed(1), interval_ms: stats(gaps), main_thread_ms: stats(main) });
  }, seconds * 1000);
})"""

INFO_JS = """() => { const c = document.querySelector('canvas'); const r = c.getBoundingClientRect();
  const g = document.createElement('canvas').getContext('webgl2'); const e = g && g.getExtension('WEBGL_debug_renderer_info');
  return { url: location.href, inner: [innerWidth, innerHeight], dpr: devicePixelRatio, canvas_css: [r.x, r.y, r.width, r.height],
           canvas_px: [c.width, c.height], gpu: e ? g.getParameter(e.UNMASKED_RENDERER_WEBGL) : null, ua: navigator.userAgent }; }"""

LOADER_HIDDEN_JS = """() => { const b = document.querySelector('#unity-loading-bar');
  return !!document.querySelector('canvas') && (!b || b.style.display === 'none'); }"""

VISIBLE_CANVAS_JS = """() => { const r = document.querySelector('canvas').getBoundingClientRect();
  return { x: Math.max(0, r.x), y: Math.max(0, r.y), w: Math.min(r.width, innerWidth), h: Math.min(r.height, innerHeight) }; }"""


def origin(url):
    parts = url.split('/')
    return '/'.join(parts[:3]) if len(parts) >= 3 else url


async def pick_page(browser, load_url=None):
    pages = [pg for ctx in browser.contexts for pg in ctx.pages]
    if load_url:
        # The build's own tab if it is open (any local port: a new port must not leave the old build running in a
        # tab of its own); otherwise a new tab, so the user's tabs are left alone.
        for pg in pages:
            if pg.url.startswith(origin(load_url)) or pg.url.startswith(LOCAL_ORIGINS) or pg.url == BLANK_URL:
                return pg
        try:
            return await browser.contexts[0].new_page()
        except Exception as error:
            sys.exit(f'Chrome did not open a tab ({error}). Open the address with an intent, then run load again:\n'
                     f'  adb shell am start -a android.intent.action.VIEW -d {load_url} '
                     f'-n com.android.chrome/com.google.android.apps.chrome.Main')
    # Other commands work only in the build's tab (served from this PC through adb reverse): the device's
    # other tabs are never read or touched.
    for pg in pages:
        if pg.url.startswith(LOCAL_ORIGINS):
            return pg
    sys.exit('no tab with the build (localhost / 127.0.0.1): open it with the load command first')


async def screenshot(cdp, page, path):
    r = await page.evaluate(VISIBLE_CANVAS_JS)
    shot = await cdp.send('Page.captureScreenshot', {
        'format': 'png', 'clip': {'x': r['x'], 'y': r['y'], 'width': r['w'], 'height': r['h'], 'scale': 1}})
    with open(path, 'wb') as f:
        f.write(base64.b64decode(shot['data']))


async def touch(cdp, kind, points):
    await cdp.send('Input.dispatchTouchEvent', {'type': kind, 'touchPoints': [{'x': x, 'y': y, 'id': 1} for x, y in points]})


async def main():
    if len(sys.argv) < 2:
        sys.exit(__doc__)
    cmd, args = sys.argv[1], sys.argv[2:]
    async with async_playwright() as p:
        browser = await p.chromium.connect_over_cdp(CDP_URL)
        page = await pick_page(browser, args[0] if cmd == 'load' else None)
        cdp = await page.context.new_cdp_session(page)

        if cmd == 'load':
            url, out, flags = args[0], args[1], args[2:]
            os.makedirs(out, exist_ok=True)
            # A reused or new tab can sit behind another one: Chrome then gives the build about one frame a second,
            # and under the debugger the page still answers visibilityState "visible" and hasFocus() true.
            await page.bring_to_front()
            await cdp.send('Page.enable')
            if '--fresh' in flags:
                await cdp.send('Storage.clearDataForOrigin', {'origin': origin(url), 'storageTypes': 'all'})
            if '--nocache' in flags:
                # Cold entry: this page loads past the HTTP cache; the browser's cache for other sites stays as it is.
                await cdp.send('Network.enable')
                await cdp.send('Network.setCacheDisabled', {'cacheDisabled': True})
            if '--dpr' in flags:
                ratio = float(flags[flags.index('--dpr') + 1])
                await cdp.send('Emulation.setDeviceMetricsOverride',
                               {'width': 0, 'height': 0, 'deviceScaleFactor': ratio, 'mobile': True})
            script = await cdp.send('Page.addScriptToEvaluateOnNewDocument', {'source': HOOK_JS})
            start = time.time()
            await cdp.send('Page.navigate', {'url': url})
            await asyncio.sleep(2)
            await cdp.send('Page.removeScriptToEvaluateOnNewDocument', {'identifier': script['identifier']})
            loaded = None
            while time.time() - start < 120:
                try:
                    if await page.evaluate(LOADER_HIDDEN_JS):
                        loaded = round(time.time() - start, 1)
                        break
                except Exception:
                    pass  # the page is still navigating
                await asyncio.sleep(0.25)
            print('loader hidden after', loaded, 's from navigation')
            await asyncio.sleep(3)
            await screenshot(cdp, page, os.path.join(out, '00_loaded.png'))
            print(json.dumps(await page.evaluate(INFO_JS)))
            print('log:', json.dumps(await page.evaluate('() => window.__log || null'), ensure_ascii=False))

        elif cmd == 'shot':
            out, name = args[0], args[1]
            count = int(args[2]) if len(args) > 2 else 1
            gap = float(args[3]) if len(args) > 3 else 0.4
            os.makedirs(out, exist_ok=True)
            for i in range(count):
                await screenshot(cdp, page, os.path.join(out, f'{name}_{i:02d}.png' if count > 1 else f'{name}.png'))
                await asyncio.sleep(gap)
            print('shots', count)

        elif cmd == 'tap':
            x, y = float(args[0]), float(args[1])
            await touch(cdp, 'touchStart', [(x, y)])
            await asyncio.sleep(0.08)
            await touch(cdp, 'touchEnd', [])
            print('tapped', x, y)

        elif cmd == 'drag':
            x0, y0, dx, dy, seconds = (float(v) for v in args[:5])
            out, tag = args[5], args[6]
            os.makedirs(out, exist_ok=True)
            await touch(cdp, 'touchStart', [(x0, y0)])
            for k in range(1, 9):
                await touch(cdp, 'touchMove', [(x0 + dx * k / 8, y0 + dy * k / 8)])
                await asyncio.sleep(0.02)
            start, i = time.time(), 0
            while time.time() - start < seconds:
                # A tiny jitter keeps the touch alive; a screenshot every third step.
                await touch(cdp, 'touchMove', [(x0 + dx + (i % 2) * 0.5, y0 + dy)])
                if i % 3 == 0:
                    await screenshot(cdp, page, os.path.join(out, f'{tag}_{i // 3:02d}.png'))
                i += 1
                await asyncio.sleep(0.3)
            await touch(cdp, 'touchEnd', [])
            print('drag held', round(time.time() - start, 1), 's')

        elif cmd == 'frames':
            print(json.dumps(await page.evaluate(FRAMES_JS, float(args[0]))))

        elif cmd == 'log':
            print(json.dumps(await page.evaluate('() => window.__log || null'), ensure_ascii=False))

        elif cmd == 'info':
            print(json.dumps(await page.evaluate(INFO_JS)))

        elif cmd == 'blank':
            # Only the build's tab (pick_page): the game stops rendering and the device cools down between runs.
            await page.goto(BLANK_URL)
            print('build tab is blank')

        elif cmd == 'trace':
            seconds = float(args[0]) if args else 3.0
            summary = await trace_summary(cdp, page, seconds)
            text = json.dumps(summary, indent=1)
            if len(args) > 1:
                os.makedirs(os.path.dirname(os.path.abspath(args[1])), exist_ok=True)
                with open(args[1], 'w', encoding='utf-8') as f:
                    f.write(text)
            print(text)

        else:
            sys.exit(__doc__)


TASK_NAMES = ('ThreadControllerImpl::RunTask', 'RunTask')
# Main-thread tasks listed one by one: the longest few, from this length up.
LONG_TASKS = 12
LONG_TASK_MIN_US = 45000
TRACE_CATEGORIES = ['toplevel', 'devtools.timeline', 'disabled-by-default-devtools.timeline', 'gpu', 'v8', 'cc', 'viz',
                    '__metadata']


async def trace_summary(cdp, page, seconds):
    """Chrome trace of the build's renderer and the GPU process: how busy each main thread is and on what.

    The trace is browser-wide, so events of every other process are dropped as they arrive, unread: only the build's
    renderer (found by its localhost frame) and the GPU process are kept. Nothing else is summarised or written.
    """
    collected, done = [], asyncio.Event()
    cdp.on('Tracing.dataCollected', lambda e: collected.extend(e.get('value', [])))
    cdp.on('Tracing.tracingComplete', lambda e: done.set())
    await cdp.send('Tracing.start', {'transferMode': 'ReportEvents',
                                     'traceConfig': {'includedCategories': TRACE_CATEGORIES, 'recordMode': 'recordContinuously'}})
    await asyncio.sleep(seconds)
    await cdp.send('Tracing.end')
    await asyncio.wait_for(done.wait(), 60)

    renderer_pid, gpu_pid = None, None
    for e in collected:
        if e.get('name') == 'TracingStartedInBrowser':
            for frame in (e.get('args', {}).get('data', {}) or {}).get('frames', []) or []:
                if str(frame.get('url', '')).startswith(LOCAL_ORIGINS):
                    renderer_pid = frame.get('processId')
        elif e.get('ph') == 'M' and e.get('name') == 'process_name' and e.get('args', {}).get('name') == 'GPU Process':
            gpu_pid = e.get('pid')
    keep = {renderer_pid, gpu_pid} - {None}
    events = [e for e in collected if e.get('pid') in keep]
    collected.clear()

    threads = {}
    for e in events:
        if e.get('ph') == 'M' and e.get('name') == 'thread_name':
            threads[(e['pid'], e['tid'])] = e.get('args', {}).get('name', '')
    span = [e['ts'] for e in events if e.get('ph') in ('X', 'B', 'E', 'I', 'i') and 'ts' in e]
    window_us = (max(span) - min(span)) if span else seconds * 1e6

    def thread_events(pid, wanted):
        tids = [tid for (p, tid), name in threads.items() if p == pid and name == wanted]
        if not tids:
            return None
        return [e for e in events if e.get('pid') == pid and e.get('tid') == tids[0] and e.get('ph') == 'X' and 'dur' in e]

    def tasks_of(mine):
        # RunTask and ThreadControllerImpl::RunTask nest: merge them into one list of top-level tasks.
        spans = sorted((e['ts'], e['ts'] + e['dur']) for e in mine if e.get('name') in TASK_NAMES)
        merged = []
        for start, end in spans:
            if merged and start <= merged[-1][1]:
                merged[-1][1] = max(merged[-1][1], end)
            else:
                merged.append([start, end])
        return merged

    def inner_top(mine, start, end, count):
        totals = {}
        for e in mine:
            if e['ts'] >= start and e['ts'] + e['dur'] <= end and e.get('name') not in TASK_NAMES:
                totals[e['name']] = totals.get(e['name'], 0.0) + e['dur']
        return [[name, round(t / 1000.0, 1)] for name, t in sorted(totals.items(), key=lambda kv: -kv[1])[:count]]

    def thread_report(mine):
        if mine is None:
            return None
        busy = sum(end - start for start, end in tasks_of(mine))
        totals = {}
        for e in mine:
            row = totals.setdefault(e['name'], [0.0, 0])
            row[0] += e['dur']
            row[1] += 1
        top = sorted(totals.items(), key=lambda kv: -kv[1][0])[:30]
        return {'busy_pct': round(100.0 * busy / window_us, 1),
                'top_ms_per_s': [[name, round(t / 1000.0 / (window_us / 1e6), 2), n] for name, (t, n) in top]}

    renderer_main = thread_events(renderer_pid, 'CrRendererMain')
    gpu_main = thread_events(gpu_pid, 'CrGpuMain')
    # The longest main-thread tasks (hitches): what ran inside, and what the GPU process main thread did meanwhile
    # (a WebGL call that needs an answer, such as a shader link status, waits for it).
    long_tasks = []
    if renderer_main:
        t0 = min(e['ts'] for e in renderer_main)
        tasks = sorted(tasks_of(renderer_main), key=lambda se: -(se[1] - se[0]))[:LONG_TASKS]
        for start, end in sorted(tasks):
            if end - start < LONG_TASK_MIN_US:
                continue
            long_tasks.append({'at_s': round((start - t0) / 1e6, 2), 'ms': round((end - start) / 1000.0, 1),
                               'inside': inner_top(renderer_main, start, end, 8),
                               'gpu_main': inner_top(gpu_main, start, end, 6) if gpu_main else None})

    frames = sum(1 for e in events if e.get('pid') == renderer_pid and e.get('name') == 'FireAnimationFrame')
    return {'seconds': round(window_us / 1e6, 2), 'animation_frames_per_s': round(frames / (window_us / 1e6), 1),
            'renderer_found': renderer_pid is not None, 'gpu_found': gpu_pid is not None,
            'renderer_main': thread_report(renderer_main),
            'gpu_main': thread_report(gpu_main),
            'gpu_viz': thread_report(thread_events(gpu_pid, 'VizCompositorThread')),
            'long_tasks': long_tasks}


if __name__ == '__main__':
    asyncio.run(main())
