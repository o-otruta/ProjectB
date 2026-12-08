"""Open a Unity WebGL build in a real browser, play the first run with the keyboard, collect console errors
and measure Unity frames.

Usage:
    python tools/webcheck/check_webgl.py <url> [chrome|msedge|chromium] [out dir] [seconds] [--viewport 907x510] [--uncapped]

- A fresh browser profile has no save, so Boot opens the first run at once (FTUE).
- 907x510 at DPR 1 is the small CrazyGames iframe.
- Frames are Unity's own: every requestAnimationFrame / setTimeout callback that issues WebGL draw calls is one
  player-loop frame (frames_via counts which of the two). The game sets Application.targetFrameRate = 60, and Unity
  6000.5 holds it by skipping display refreshes in requestAnimationFrame, so the interval sits near 16.7 ms.
  The cost of a frame is main_thread_ms. GPU time is not visible here, only as longer intervals.
  (Before 08.12.2026 this script timed the browser's own requestAnimationFrame, i.e. the display refresh rate.)
- --uncapped adds --disable-gpu-vsync --disable-frame-rate-limit (useful only for builds with targetFrameRate -1).
"""
import argparse
import json
import os
import time

from playwright.sync_api import sync_playwright

parser = argparse.ArgumentParser(description='Smoke-test a Unity WebGL build in Chrome / Edge.')
parser.add_argument('url')
parser.add_argument('channel', nargs='?', default='chrome', choices=['chrome', 'msedge', 'chromium'])
parser.add_argument('out_dir', nargs='?', default='Builds/webcheck/latest')
parser.add_argument('seconds', nargs='?', type=float, default=150.0, help='how long to play the first run')
parser.add_argument('--viewport', default='907x510', help='CSS viewport, DPR is always 1')
parser.add_argument('--uncapped', action='store_true', help='turn off vsync and the browser frame rate limit')
args = parser.parse_args()
os.makedirs(args.out_dir, exist_ok=True)
width, height = (int(v) for v in args.viewport.lower().split('x'))

# Installed before the page loads: marks every callback that draws as one Unity frame
# (start, duration, 0 = requestAnimationFrame / 1 = setTimeout).
FRAME_HOOK_JS = r"""
(() => {
  const P = WebGL2RenderingContext.prototype;
  let drew = false;
  for (const name of ['drawElements', 'drawArrays', 'drawElementsInstanced', 'drawArraysInstanced', 'drawRangeElements']) {
    const orig = P[name];
    if (orig) P[name] = function(...a) { drew = true; return orig.apply(this, a); };
  }
  const frames = [];
  window.__unityFrames = frames;
  const wrap = (fn, via) => function(...a) {
    drew = false;
    const t = performance.now();
    try { return fn.apply(this, a); }
    finally { if (drew) { frames.push(t, performance.now() - t, via); if (frames.length > 60000) frames.splice(0, 30000); } }
  };
  const raf = window.requestAnimationFrame.bind(window);
  window.requestAnimationFrame = (fn) => raf(wrap(fn, 0));
  const st = window.setTimeout.bind(window);
  window.setTimeout = (fn, ms, ...rest) => st(typeof fn === 'function' ? wrap(fn, 1) : fn, ms, ...rest);
})();
"""

FRAMES_JS = """(seconds) => new Promise(resolve => {
  const f = window.__unityFrames, since = performance.now();
  let displayLast = since; const display = [];
  const tick = (t) => { display.push(t - displayLast); displayLast = t; if (display.length < 120) requestAnimationFrame(tick); };
  requestAnimationFrame(tick);
  setTimeout(() => {
    const starts = [], main = [], gaps = [], via = { requestAnimationFrame: 0, setTimeout: 0 };
    for (let i = 0; i + 2 < f.length; i += 3) if (f[i] >= since) {
      starts.push(f[i]); main.push(f[i + 1]); via[f[i + 2] ? 'setTimeout' : 'requestAnimationFrame']++; }
    for (let i = 1; i < starts.length; i++) gaps.push(starts[i] - starts[i - 1]);
    const stats = (a) => { if (!a.length) return null; a = a.slice().sort((x, y) => x - y);
      const q = (p) => +a[Math.min(a.length - 1, Math.floor(a.length * p))].toFixed(2);
      return { n: a.length, p50: q(0.5), p95: q(0.95), p99: q(0.99), max: +a[a.length - 1].toFixed(2) }; };
    const d = display.slice(1).sort((x, y) => x - y);
    resolve({ seconds, fps: +(starts.length / seconds).toFixed(1), interval_ms: stats(gaps), main_thread_ms: stats(main),
              frames_via: via, display_refresh_ms: d.length ? +d[Math.floor(d.length / 2)].toFixed(2) : null });
  }, seconds * 1000);
})"""

GPU_JS = """() => { const c = document.createElement('canvas'); const gl = c.getContext('webgl2');
  if (!gl) return 'no webgl2'; const e = gl.getExtension('WEBGL_debug_renderer_info');
  return e ? gl.getParameter(e.UNMASKED_RENDERER_WEBGL) : gl.getParameter(gl.RENDERER); }"""

log = []
summary = {'url': args.url, 'channel': args.channel, 'viewport': args.viewport, 'uncapped': args.uncapped,
           'errors': [], 'page_errors': [], 'warnings': 0}


def on_console(msg):
    entry = {'t': round(time.time() - t0, 2), 'type': msg.type, 'text': msg.text[:500]}
    log.append(entry)
    if msg.type == 'error':
        summary['errors'].append(entry)
    elif msg.type == 'warning':
        summary['warnings'] += 1


def on_page_error(err):
    entry = {'t': round(time.time() - t0, 2), 'text': str(err)[:500]}
    log.append({'type': 'pageerror', **entry})
    summary['page_errors'].append(entry)


def wait_loader(page, timeout_s):
    start = time.time()
    while time.time() - start < timeout_s:
        hidden = page.evaluate("() => { const b = document.querySelector('#unity-loading-bar'); return !b || b.style.display === 'none'; }")
        if hidden:
            return round(time.time() - start, 2)
        page.wait_for_timeout(100)
    return None


with sync_playwright() as p:
    flags = ['--enable-gpu', '--ignore-gpu-blocklist', '--autoplay-policy=no-user-gesture-required']
    if args.uncapped:
        flags += ['--disable-gpu-vsync', '--disable-frame-rate-limit']
    launch = {'headless': True, 'args': flags}
    if args.channel != 'chromium':
        launch['channel'] = args.channel
    browser = p.chromium.launch(**launch)
    context = browser.new_context(viewport={'width': width, 'height': height}, device_scale_factor=1)
    context.add_init_script(FRAME_HOOK_JS)
    page = context.new_page()
    page.on('console', on_console)
    page.on('pageerror', on_page_error)
    t0 = time.time()
    page.goto(args.url, wait_until='load', timeout=120000)
    summary['gpu'] = page.evaluate(GPU_JS)
    summary['first_load_to_game_s'] = wait_loader(page, 90)
    page.wait_for_timeout(1500)
    page.screenshot(path=os.path.join(args.out_dir, '01_start.png'))

    # Kite in a slow circle, pick the first card on every LevelUp, use the ultimate now and then.
    keys = ['w', 'd', 's', 'a']
    start = time.time()
    shot = 1
    k = 0
    frames = None
    while time.time() - start < args.seconds:
        key = keys[k % 4]
        page.keyboard.down(key)
        page.wait_for_timeout(900)
        page.keyboard.up(key)
        k += 1
        page.keyboard.press('1')
        if k % 6 == 0:
            page.keyboard.press('Space')
        elapsed = time.time() - start
        if frames is None and elapsed > 60:
            frames = page.evaluate(FRAMES_JS, 5)
        if elapsed > shot * 40:
            shot += 1
            page.screenshot(path=os.path.join(args.out_dir, f'{shot:02d}_play_{int(elapsed)}s.png'))
    summary['unity_frames_at_60s'] = frames
    page.screenshot(path=os.path.join(args.out_dir, '90_end_of_play.png'))

    # Reload: the saved progress (IndexedDB) must load without errors too.
    page.reload(wait_until='load', timeout=120000)
    summary['reload_to_game_s'] = wait_loader(page, 90)
    page.wait_for_timeout(8000)
    page.screenshot(path=os.path.join(args.out_dir, '91_after_reload.png'))
    summary['console_messages'] = len(log)
    browser.close()

with open(os.path.join(args.out_dir, 'console.json'), 'w', encoding='utf-8') as f:
    json.dump(log, f, ensure_ascii=False, indent=1)
with open(os.path.join(args.out_dir, 'summary.json'), 'w', encoding='utf-8') as f:
    json.dump(summary, f, ensure_ascii=False, indent=1)
print(json.dumps({k: v for k, v in summary.items() if k not in ('errors', 'page_errors')}, ensure_ascii=False))
print('errors', len(summary['errors']), 'page_errors', len(summary['page_errors']))
for e in (summary['errors'] + summary['page_errors'])[:20]:
    print(' ', e)
