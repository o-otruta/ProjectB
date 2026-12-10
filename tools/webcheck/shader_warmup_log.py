"""Record which shader variants a Development Web build compiles after the HTML loader is gone (the hitches the
shader warmup removes), and how long the loader and the first seconds of play take.

Setup as for phone_cdp.py (adb forward / reverse, serve_br.py, PHONE_CDP_PORT). The build needs
ShaderWarmupConfig.logCompilesInDevelopmentBuilds on: Unity then prints one "Uploaded shader variant to the GPU
driver" line per GPU program it creates.

Usage:
    python tools/webcheck/shader_warmup_log.py load <url> <out dir> [--cold] [phone_cdp load flags]
        open the build like phone_cdp.py load, plus the shader hook. --cold = first visit: clears the site's storage,
        skips the HTTP cache and appends a unique comment to every shader source, so Chrome's program caches miss
        (a real first visit; the user's other sites and caches are not touched). --fresh alone = a new player whose
        browser has already compiled these shaders (Chrome's program cache is warm).
    python tools/webcheck/shader_warmup_log.py save <out dir> [window s]
        after playing (staging scenes with phone_probe.py): writes shader_log.json (raw data) and late_uploads.txt
        (upload lines printed after the loader hid) and prints the report: loader time, GPU program links before /
        after the loader, Unity's compile time after it, frames of the first [window] seconds (default 10).

late_uploads.txt goes into tools/webcheck/shader_variants_web.txt through ProjectB/Rendering/Import Web Shader Log…,
then ProjectB/Rendering/Rebuild Web Shader Warmup writes ShaderWarmupConfig.
"""
import asyncio
import json
import os
import random
import re
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import phone_cdp  # noqa: E402

HOOK = r"""
(() => {
  const P = WebGL2RenderingContext.prototype;
  const salt = SALT;
  if (salt) { const ss = P.shaderSource; P.shaderSource = function(sh, src) { return ss.call(this, sh, src + '\n// ' + salt + '\n'); }; }
  // Main-thread wait for each program link: linkProgram -> first LINK_STATUS query.
  const links = []; window.__glLinks = links;
  const lp = P.linkProgram, gpp = P.getProgramParameter; const pend = new WeakMap();
  P.linkProgram = function(p) { pend.set(p, performance.now()); return lp.call(this, p); };
  P.getProgramParameter = function(p, pname) {
    const r = gpp.call(this, p, pname);
    if (pname === 0x8B82) { const s = pend.get(p); if (s !== undefined) { links.push([+(s / 1000).toFixed(3), +(performance.now() - s).toFixed(1)]); pend.delete(p); } }
    return r; };
  const sl = []; window.__shaderLog = sl;
  for (const k of ['log', 'info', 'debug']) { const o = console[k].bind(console);
    console[k] = (...a) => { try { const m = a.map(String).join(' ');
      if (m.indexOf('shader variant') >= 0) sl.push([+(performance.now() / 1000).toFixed(3), m.slice(0, 600)]); } catch (e) {}
      return o(...a); }; }
  const iv = setInterval(() => { const b = document.querySelector('#unity-loading-bar');
    if (document.querySelector('canvas') && b && b.style.display === 'none') { window.__loaderHiddenAt = performance.now() / 1000; clearInterval(iv); } }, 50);
})();
"""

UPLOAD = re.compile(r'time: ([0-9.eE+-]+) ms')


def stats(values):
    if not values:
        return None
    a = sorted(values)
    q = lambda p: round(a[min(len(a) - 1, int(len(a) * p))], 1)
    return {'n': len(a), 'p50': q(0.5), 'p95': q(0.95), 'max': round(a[-1], 1)}


async def save(out, window):
    from playwright.async_api import async_playwright
    async with async_playwright() as p:
        browser = await p.chromium.connect_over_cdp(phone_cdp.CDP_URL)
        page = await phone_cdp.pick_page(browser)
        d = await page.evaluate('() => ({links: window.__glLinks || [], log: window.__shaderLog || [], '
                                'frames: window.__unityFrames || [], loader: window.__loaderHiddenAt || null})')
    os.makedirs(out, exist_ok=True)
    with open(os.path.join(out, 'shader_log.json'), 'w', encoding='utf-8') as f:
        json.dump(d, f, ensure_ascii=False)
    loader = d['loader'] or 0.0
    uploads = [(t, m) for t, m in d['log'] if 'Uploaded shader variant' in m]
    late = [(t, m) for t, m in uploads if t >= loader]
    with open(os.path.join(out, 'late_uploads.txt'), 'w', encoding='utf-8') as f:
        f.write(''.join(m.strip() + '\n' for _, m in late))
    unity_ms = lambda rows: round(sum(float(UPLOAD.search(m).group(1)) for _, m in rows if UPLOAD.search(m)))

    f = d['frames']
    starts = [f[i] / 1000 for i in range(0, len(f) - 2, 3)]
    main = [f[i + 1] for i in range(0, len(f) - 2, 3)]
    idx = [i for i, s in enumerate(starts) if loader <= s < loader + window and i > 0]
    gaps = [(starts[i] - starts[i - 1]) * 1000 for i in idx]
    report = {
        'loader_hidden_s': round(loader, 2),
        'links_before_loader': {'n': sum(1 for l in d['links'] if l[0] < loader),
                                'ms': round(sum(l[1] for l in d['links'] if l[0] < loader))},
        'links_after_loader': {'n': sum(1 for l in d['links'] if l[0] >= loader),
                               'ms': round(sum(l[1] for l in d['links'] if l[0] >= loader))},
        'uploads_before_loader': {'n': len(uploads) - len(late), 'unity_ms': unity_ms([u for u in uploads if u[0] < loader])},
        'uploads_after_loader': {'n': len(late), 'unity_ms': unity_ms(late),
                                 'first_window': sum(1 for t, _ in late if t < loader + window)},
        'warmup': [m.strip() for _, m in d['log'] if 'WebShaderWarmup' in m],
        f'first_{window:g}s': {'interval_ms': stats(gaps), 'main_ms': stats([main[i] for i in idx]),
                              'frames_over_50ms': sum(1 for g in gaps if g > 50),
                              'frames_over_100ms': sum(1 for g in gaps if g > 100)},
    }
    print(json.dumps(report, indent=1, ensure_ascii=False))


def main():
    if len(sys.argv) < 3 or sys.argv[1] not in ('load', 'save'):
        sys.exit(__doc__)
    if sys.argv[1] == 'save':
        asyncio.run(save(sys.argv[2], float(sys.argv[3]) if len(sys.argv) > 3 else 10.0))
        return
    url, out, flags = sys.argv[2], sys.argv[3], sys.argv[4:]
    salt = json.dumps('pb-salt-%d' % random.randrange(1 << 30)) if '--cold' in flags else 'null'
    phone_cdp.HOOK_JS = HOOK.replace('SALT', salt) + phone_cdp.HOOK_JS
    passed = [f for f in flags if f != '--cold'] + (['--fresh', '--nocache'] if '--cold' in flags else [])
    sys.argv = [sys.argv[0], 'load', url, out] + passed
    asyncio.run(phone_cdp.main())


if __name__ == '__main__':
    main()
