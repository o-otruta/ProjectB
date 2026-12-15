"""Where the entry into the game goes: one timeline of a Unity WebGL build's load, on the PC or on a phone.

Phases (ms from navigation): the Build/ downloads (resource timing), WebAssembly compile, createUnityInstance resolved
(the engine and the Boot scene are up: a portal loader that waits for this promise hides here), the hand-off to the
game's own loading screen (projectBLoader.handOff, 21.17), the Boot shader warmup (WebShaderWarmup draws into a 4x4
target), the start scene's load frame, its first frames until projectBLoader.hide() (BootRouter: game ready), and the
first seconds after it: GPU program links and long frames. Unity's own unityInstance.GetMetricsInfo() is saved too.

Usage:
    python tools/webcheck/load_timeline.py pc <url> <out.json> [--runs N] [--channel chrome|msedge] [--mbps X] [--viewport 907x510] [--no-precompile]
        each run: a new browser profile (first visit: HTTP and shader program caches empty), then a reload in the same
        profile (repeat visit of a player who has not finished the first run: program cache warm). --mbps emulates the
        network (download Mbit/s, upload a quarter of it, 40 ms latency).
    python tools/webcheck/load_timeline.py phone <url> <out.json> [--runs N] [--mbps X]
        the same on Chrome of an Android device over CDP (setup as phone_cdp.py: adb forward, adb reverse, serve_br.py,
        PHONE_CDP_PORT). The first visit clears the build's storage, skips the HTTP cache and salts every shader source,
        so Chrome's program caches miss even on a browser that has seen this build; the repeat visit keeps the salt.

The hooks only count; they do not change rendering. Frames are rAF / setTimeout callbacks, as in phone_cdp.py.
"""
import argparse
import asyncio
import json
import os
import random
import shutil
import sys
import tempfile
import time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

HOOK = r"""
(() => {
  const now = () => performance.now();
  const r1 = (v) => Math.round(v * 10) / 10;
  const L = window.__lt = { marks: {}, progress: [], frames: [], links: [], wasm: [], console: [], long: [], outside: null };
  const mark = (k) => { if (L.marks[k] === undefined) L.marks[k] = r1(now()); };
  const P = WebGL2RenderingContext.prototype;
  const salt = SALT;
  if (salt) { const ss = P.shaderSource; P.shaderSource = function(sh, src) { return ss.call(this, sh, src + '\n// ' + salt + '\n'); }; }

  // GL work of the current task: inside a rAF / setTimeout callback (a frame) or outside (engine start in a promise).
  const fresh = () => ({ draws: 0, tiny: 0, links: 0, linkMs: 0, tex: 0, texBytes: 0, buf: 0, bufBytes: 0, syncMs: 0, compileMs: 0 });
  let cur = null; const out = fresh(); L.outside = out;
  const acc = () => cur || out;
  let tinyViewport = false;
  const vp = P.viewport; P.viewport = function(x, y, w, h) { tinyViewport = w <= 4 && h <= 4; return vp.call(this, x, y, w, h); };
  for (const name of ['drawElements', 'drawArrays', 'drawElementsInstanced', 'drawArraysInstanced', 'drawRangeElements']) {
    const o = P[name]; if (!o) continue;
    P[name] = function(...a) { const c = acc(); c.draws++; if (tinyViewport) c.tiny++; return o.apply(this, a); };
  }
  // Calls that wait for the GPU process (a round trip): COMPILE_STATUS waits for the shader's compile.
  for (const name of ['getShaderParameter', 'getError', 'getParameter', 'getActiveUniform', 'getActiveAttrib', 'getUniformLocation',
                      'getAttribLocation', 'getUniformBlockIndex', 'getActiveUniformBlockParameter', 'getActiveUniforms',
                      'getShaderInfoLog', 'getProgramInfoLog', 'checkFramebufferStatus', 'readPixels', 'getBufferSubData',
                      'clientWaitSync', 'finish', 'getQueryParameter', 'getSyncParameter', 'getInternalformatParameter']) {
    const o = P[name]; if (!o) continue;
    P[name] = function(...a) { const t = now(); try { return o.apply(this, a); } finally { const d = now() - t; const c = acc(); c.syncMs += d;
      if (name === 'getShaderParameter' && a[1] === 0x8B81) c.compileMs += d; } };
  }
  const pend = new WeakMap();
  // Which program linked: the first material properties of its UnityPerMaterial block and the source lengths, enough
  // to tell GroundFX from URP Lit when a variant compiles after the loader.
  const srcOf = new WeakMap(), attached = new WeakMap();
  const ss0 = P.shaderSource; P.shaderSource = function(sh, src) { srcOf.set(sh, src); return ss0.call(this, sh, src); };
  const at0 = P.attachShader; P.attachShader = function(p, sh) { let a = attached.get(p); if (!a) { a = []; attached.set(p, a); }
    a.push(sh); return at0.call(this, p, sh); };
  const fingerprint = (p) => { const a = attached.get(p) || []; let props = '';
    for (const sh of a) { const m = (srcOf.get(sh) || '').match(/UnityPerMaterial\s*\{([^}]*)\}/);
      if (m) { props = (m[1].match(/\b_\w+/g) || []).slice(0, 6).join(','); break; } }
    return props + '|' + a.map(sh => (srcOf.get(sh) || '').length).join('/'); };
  // The hidden context of the precompile (ProjectBShaderPrecompile.jslib) is not Unity's: its links are not counted.
  const lp = P.linkProgram; P.linkProgram = function(p) { if (!(this.canvas && this.canvas.__pbPrecompile)) pend.set(p, now()); return lp.call(this, p); };
  const gpp = P.getProgramParameter; P.getProgramParameter = function(p, pname) {
    const r = gpp.call(this, p, pname);
    if (pname === 0x8B82) { const s = pend.get(p); if (s !== undefined) { const d = now() - s; const c = acc(); c.links++; c.linkMs += d;
      L.links.push([r1(s), r1(d), cur ? 1 : 0, fingerprint(p)]); pend.delete(p); } }
    return r; };
  // Unity passes the whole wasm heap with an offset, so sizes come from the arguments: texture texels (width x height
  // of the upload) and buffer bytes (the explicit length, else the size or the view).
  const num = (v) => typeof v === 'number' ? v : 0;
  const texDims = { texImage2D: [3, 4], compressedTexImage2D: [3, 4], texImage3D: [3, 4], compressedTexImage3D: [3, 4],
                    texSubImage2D: [4, 5], compressedTexSubImage2D: [4, 5], texSubImage3D: [5, 6], compressedTexSubImage3D: [5, 6] };
  for (const name in texDims) {
    const o = P[name]; if (!o) continue; const [wi, hi] = texDims[name];
    P[name] = function(...a) { const c = acc(); c.tex++; c.texBytes += num(a[wi]) * num(a[hi]); return o.apply(this, a); };
  }
  const bd = P.bufferData; P.bufferData = function(...a) { const c = acc(); c.buf++;
    c.bufBytes += a.length >= 5 ? num(a[4]) : typeof a[1] === 'number' ? a[1] : (a[1] && a[1].byteLength) || 0; return bd.apply(this, a); };
  const bs = P.bufferSubData; P.bufferSubData = function(...a) { const c = acc(); c.buf++;
    c.bufBytes += a.length >= 5 ? num(a[4]) : (a[2] && a[2].byteLength) || 0; return bs.apply(this, a); };

  let bar = null;
  // 21.17: the game's own loading screen takes over (projectBLoader.handOff: visibility hidden), then the game is
  // ready (projectBLoader.hide: display none).
  const checkLoader = () => { bar = bar || document.querySelector('#unity-loading-bar');
    if (bar && bar.style.visibility === 'hidden') mark('loaderHandOff');
    if (bar && bar.style.display === 'none') mark('loaderHidden'); };
  const wrap = (fn, via) => function(...args) {
    const prev = cur; const c = cur = fresh(); const t = now();
    try { return fn.apply(this, args); }
    finally {
      const d = now() - t; cur = prev;
      if (c.draws || c.links || c.tex || c.buf || d > 30) {
        if (c.draws > c.tiny) mark('firstScreenDraw');
        L.frames.push([r1(t), r1(d), via, c.draws, c.tiny, c.links, r1(c.linkMs), c.tex, c.texBytes, c.buf, c.bufBytes, r1(c.syncMs), r1(c.compileMs)]);
        if (L.frames.length > 40000) L.frames.splice(0, 20000);
      }
      if (L.marks.loaderHidden === undefined) checkLoader();
    } };
  const raf = window.requestAnimationFrame.bind(window);
  window.requestAnimationFrame = (fn) => raf(wrap(fn, 0));
  const st = window.setTimeout.bind(window);
  window.setTimeout = (fn, ms, ...rest) => st(typeof fn === 'function' ? wrap(fn, 1) : fn, ms, ...rest);

  for (const k of ['instantiateStreaming', 'instantiate', 'compileStreaming', 'compile']) {
    const o = WebAssembly[k]; if (!o) continue;
    WebAssembly[k] = function(...a) { const t = now(); const r = o.apply(this, a);
      r.then(() => L.wasm.push([k, r1(t), r1(now())]), () => L.wasm.push([k + ':failed', r1(t), r1(now())])); return r; };
  }

  // createUnityInstance: wrapped when the template's loader.js has loaded (capture runs before the script's onload).
  document.addEventListener('load', (e) => {
    const el = e.target;
    if (L.hooked || !el || el.tagName !== 'SCRIPT' || !/loader\.js/.test(el.src) || typeof window.createUnityInstance !== 'function') return;
    L.hooked = true; mark('loaderJs');
    const orig = window.createUnityInstance;
    window.createUnityInstance = function(canvas, config, onProgress) {
      mark('createCalled');
      return orig.call(this, canvas, config, (v) => { L.progress.push([r1(now()), v]); if (onProgress) onProgress(v); })
        .then((inst) => { mark('instanceReady'); window.__ltInst = inst; return inst; });
    };
  }, true);

  for (const k of ['log', 'info', 'warn', 'error']) {
    const o = console[k].bind(console);
    console[k] = (...a) => { try { if (L.console.length < 400) L.console.push([r1(now()), k, a.map(String).join(' ').slice(0, 240)]); } catch (e) {} return o(...a); };
  }
  window.addEventListener('error', (e) => L.console.push([r1(now()), 'pageerror', String(e.message).slice(0, 240)]));
  try { new PerformanceObserver((list) => { for (const e of list.getEntries()) L.long.push([r1(e.startTime), r1(e.duration)]); })
    .observe({ type: 'longtask', buffered: true }); } catch (e) {}
})();
"""

COLLECT_JS = r"""() => {
  const L = window.__lt; if (!L) return null;
  const res = performance.getEntriesByType('resource').filter(e => /\/Build\//.test(e.name)).map(e => ({
    name: e.name.split('/').pop(), start: Math.round(e.startTime), responseStart: Math.round(e.responseStart),
    end: Math.round(e.responseEnd), transfer: e.transferSize, encoded: e.encodedBodySize, decoded: e.decodedBodySize }));
  const nav = performance.getEntriesByType('navigation')[0];
  let metrics = null; try { metrics = window.__ltInst ? window.__ltInst.GetMetricsInfo() : null; } catch (e) { metrics = String(e); }
  const g = document.createElement('canvas').getContext('webgl2'); const ext = g && g.getExtension('WEBGL_debug_renderer_info');
  const c = document.querySelector('canvas');
  return { marks: L.marks, progress: L.progress, frames: L.frames, links: L.links, wasm: L.wasm, console: L.console,
    long: L.long, outside: L.outside, res, metrics, precompile: window.__pbPrecompile || null,
    nav: nav ? { dcl: Math.round(nav.domContentLoadedEventEnd), load: Math.round(nav.loadEventEnd) } : null,
    env: { ua: navigator.userAgent, dpr: devicePixelRatio, inner: [innerWidth, innerHeight], canvas: c ? [c.width, c.height] : null,
           gpu: ext ? g.getParameter(ext.UNMASKED_RENDERER_WEBGL) : null, cores: navigator.hardwareConcurrency,
           parallelCompile: !!(g && g.getExtension('KHR_parallel_shader_compile')),
           memory: navigator.deviceMemory || null } };
}"""

# frame tuple: t, ms, via, draws, tiny, links, linkMs, tex uploads, texels, buffer uploads, buffer bytes,
# ms in calls waiting for the GPU process (sync), of them COMPILE_STATUS waits
T, MS, VIA, DRAWS, TINY, LINKS, LINKMS, TEX, TEXB, BUF, BUFB, SYNCMS, COMPMS = range(13)


def summarize(d, after_window_s=10.0):
    m = d['marks']
    frames = d['frames']
    res = {}
    for r in d['res']:
        n = r['name']
        key = 'loader' if 'loader.js' in n else 'framework' if 'framework' in n else 'wasm' if '.wasm' in n else 'data' if '.data' in n else n
        res[key] = r
    downloads_end = max((res[k]['end'] for k in ('framework', 'wasm', 'data') if k in res), default=None)
    total_transfer = sum(res[k]['transfer'] or res[k]['encoded'] or 0 for k in res)

    ready = m.get('instanceReady')
    hidden = m.get('loaderHidden')
    hand_off = m.get('loaderHandOff')
    # The start scene's load: the frame that uploads the most texels before the loader hides (arena, atlases). With
    # the game's own loading screen (21.17) its first frame uploads the UI theme's fonts and sprites, so the search
    # starts at the hand-off.
    window_frames = [f for f in frames if max(ready or 0, hand_off or 0) <= f[T] and (hidden is None or f[T] < hidden)]
    scene = max(window_frames, key=lambda f: (f[TEXB], f[MS])) if window_frames else None
    # The Boot warmup: frames with draws into a 4x4 target before that frame.
    warm_frames = [f for f in frames if f[TINY] > 0 and (scene is None or f[T] < scene[T])]
    warm_start = warm_frames[0][T] if warm_frames else None
    warm_end = (warm_frames[-1][T] + warm_frames[-1][MS]) if warm_frames else None
    scene_end = scene[T] + scene[MS] if scene else None

    def links_between(a, b):
        sel = [l for l in d['links'] if (a is None or l[0] >= a) and (b is None or l[0] < b)]
        return {'n': len(sel), 'ms': round(sum(l[1] for l in sel))}

    after = [f for f in frames if hidden is not None and hidden <= f[T] < hidden + after_window_s * 1000 and f[DRAWS] > 0]
    gaps = [after[i][T] - after[i - 1][T] for i in range(1, len(after))]
    s = {
        'env': d['env'],
        'nav_load_ms': d['nav']['load'] if d['nav'] else None,
        'downloads': {k: {'start': r['start'], 'end': r['end'], 'MB': round((r['transfer'] or r['encoded'] or 0) / 1e6, 2),
                          'decoded_MB': round((r['decoded'] or 0) / 1e6, 1)} for k, r in res.items()},
        'downloads_end_ms': downloads_end,
        'transfer_MB': round(total_transfer / 1e6, 2),
        'wasm': d['wasm'],
        'create_called_ms': m.get('createCalled'),
        'instance_ready_ms': ready,
        'outside_frames': d['outside'],
        'warmup': {'start': warm_start, 'end': round(warm_end, 1) if warm_end else None,
                   'ms': round(warm_end - warm_start) if warm_frames else None, 'frames': len(warm_frames),
                   'links': sum(f[LINKS] for f in warm_frames), 'link_ms': round(sum(f[LINKMS] for f in warm_frames)),
                   'busy_ms': round(sum(f[MS] for f in warm_frames)),
                   'sync_ms': round(sum(f[SYNCMS] for f in warm_frames)), 'compile_status_ms': round(sum(f[COMPMS] for f in warm_frames))},
        'start_scene_load_frame': {'t': scene[T], 'ms': scene[MS], 'links': scene[LINKS], 'link_ms': scene[LINKMS],
                                   'sync_ms': scene[SYNCMS], 'compile_status_ms': scene[COMPMS],
                                   'tex': scene[TEX], 'tex_Mpx': round(scene[TEXB] / 1e6, 1), 'buf': scene[BUF],
                                   'buf_MB': round(scene[BUFB] / 1e6, 1)} if scene else None,
        'scene_end_to_loader_hidden': {
            'ms': round(hidden - scene_end) if hidden and scene_end else None,
            'links': sum(f[LINKS] for f in frames if scene_end and hidden and scene_end <= f[T] < hidden),
            'link_ms': round(sum(f[LINKMS] for f in frames if scene_end and hidden and scene_end <= f[T] < hidden))},
        'first_screen_draw_ms': m.get('firstScreenDraw'),
        # 21.17: the HTML loader hands over to the game's loading screen (BootLoadingScreen) on Boot's first frame.
        'loader_hand_off_ms': hand_off,
        # From instance ready to the first frame of the game's loading screen: on CrazyGames this stays black.
        'ready_to_hand_off_ms': round(hand_off - ready) if hand_off and ready else None,
        'own_loading_screen_ms': round(hidden - m['loaderHandOff']) if hidden and m.get('loaderHandOff') else None,
        'loader_hidden_ms': hidden,
        'black_gap_after_instance_ready_ms': round(hidden - ready) if hidden and ready else None,
        'links': {'before_ready': links_between(None, ready), 'ready_to_hidden': links_between(ready, hidden),
                  'after_hidden': links_between(hidden, None)},
        f'first_{after_window_s:g}s_after_loader': {
            'frames': len(after), 'gaps_over_50ms': sum(1 for g in gaps if g > 50), 'gaps_over_100ms': sum(1 for g in gaps if g > 100),
            'worst_gap_ms': round(max(gaps)) if gaps else None, 'worst_main_ms': max((f[MS] for f in after), default=None)},
        'unity_metrics': d['metrics'],
        'precompile': d.get('precompile'),
        'long_frames_before_hidden': [[f[T], f[MS], f[LINKS], f[LINKMS], f[TEX], round(f[TEXB] / 1e6, 1), f[BUF], round(f[BUFB] / 1e6, 1)]
                                      for f in frames if f[MS] > 100 and (hidden is None or f[T] < hidden)],
        'errors': [c for c in d['console'] if c[1] in ('error', 'pageerror')][:10],
    }
    return s


def network_conditions(mbps):
    return {'offline': False, 'latency': 40, 'downloadThroughput': mbps * 1e6 / 8, 'uploadThroughput': mbps * 1e6 / 32}


async def wait_loaded(evaluate, timeout_s=120.0, settle_s=11.0):
    """evaluate: an async callable taking a function source (a Playwright page's evaluate or BuildTab.evaluate)."""
    start = time.time()
    while time.time() - start < timeout_s:
        try:
            marks = await asyncio.wait_for(evaluate('() => window.__lt ? window.__lt.marks : null'), 5)
            if marks and marks.get('loaderHidden') is not None:
                break
        except Exception:
            pass  # still navigating
        await asyncio.sleep(0.25)
    await asyncio.sleep(settle_s)  # the first seconds after the loader: late links and hitches
    return await evaluate(COLLECT_JS)


async def run_pc(args):
    from playwright.async_api import async_playwright
    width, height = (int(v) for v in args.viewport.lower().split('x'))
    results = []
    async with async_playwright() as p:
        for run in range(args.runs):
            profile = tempfile.mkdtemp(prefix='pb_load_')
            try:
                ctx = await p.chromium.launch_persistent_context(
                    profile, channel=args.channel, headless=True,
                    args=['--enable-gpu', '--ignore-gpu-blocklist', '--autoplay-policy=no-user-gesture-required'],
                    viewport={'width': width, 'height': height}, device_scale_factor=1)
                page = ctx.pages[0] if ctx.pages else await ctx.new_page()
                if args.no_precompile:
                    await page.add_init_script('window.__pbPrecompileDisabled = true;')
                await page.add_init_script(HOOK.replace('SALT', 'null'))
                cdp = await ctx.new_cdp_session(page)
                if args.mbps:
                    await cdp.send('Network.enable')
                    await cdp.send('Network.emulateNetworkConditions', network_conditions(args.mbps))
                for visit in ('first', 'repeat'):
                    await page.goto(args.url, wait_until='commit')
                    raw = await wait_loaded(page.evaluate)
                    results.append({'run': run, 'visit': visit, 'summary': summarize(raw), 'raw': raw})
                    print_short(run, visit, results[-1]['summary'])
                await ctx.close()
            finally:
                shutil.rmtree(profile, ignore_errors=True)
    return results


async def run_phone(args):
    # Bare CDP on the build's tab only (cdp_raw, task 58): Playwright's session slows the tablet by a third.
    from cdp_raw import BLANK_URL, BuildTab, origin
    results = []
    async with BuildTab.open(args.url) as tab:
        await tab.bring_to_front()
        await tab.send('Page.enable')
        await tab.send('Network.enable')
        if args.mbps:
            await tab.send('Network.emulateNetworkConditions', network_conditions(args.mbps))
        for run in range(args.runs):
            salt = json.dumps('pb-load-%d' % random.randrange(1 << 30))
            script = await tab.send('Page.addScriptToEvaluateOnNewDocument', {'source': HOOK.replace('SALT', salt)})
            for visit in ('first', 'repeat'):
                if visit == 'first':
                    await tab.send('Storage.clearDataForOrigin', {'origin': origin(args.url), 'storageTypes': 'all'})
                await tab.send('Network.setCacheDisabled', {'cacheDisabled': visit == 'first'})
                await tab.bring_to_front()
                await tab.send('Page.navigate', {'url': args.url})
                await asyncio.sleep(1.0)
                raw = await wait_loaded(tab.evaluate)
                results.append({'run': run, 'visit': visit, 'summary': summarize(raw), 'raw': raw})
                print_short(run, visit, results[-1]['summary'])
            await tab.send('Page.removeScriptToEvaluateOnNewDocument', {'identifier': script['identifier']})
            await tab.send('Page.navigate', {'url': BLANK_URL})  # stop the build between runs: the device cools down
            await asyncio.sleep(5)
    return results


def print_short(run, visit, s):
    w = s['warmup']
    sc = s['start_scene_load_frame'] or {}
    print(f"run {run} {visit}: downloads end {s['downloads_end_ms']} ms ({s['transfer_MB']} MB), "
          f"instance ready {s['instance_ready_ms']}, warmup {w['start']}..{w['end']} ({w['ms']} ms, {w['links']} links), "
          f"scene frame {sc.get('t')} +{sc.get('ms')} ms, hand-off {s.get('loader_hand_off_ms')} "
          f"(+{s.get('ready_to_hand_off_ms')} ms after ready), loader hidden {s['loader_hidden_ms']}, "
          f"ready to hidden {s['black_gap_after_instance_ready_ms']} ms, links {s['links']}"
          + (f", precompile {s['precompile']}" if s.get('precompile') else ''), flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('target', choices=['pc', 'phone'])
    parser.add_argument('url')
    parser.add_argument('out')
    parser.add_argument('--runs', type=int, default=3)
    parser.add_argument('--channel', default='chrome', choices=['chrome', 'msedge'])
    parser.add_argument('--mbps', type=float, default=0.0)
    parser.add_argument('--viewport', default='907x510')
    parser.add_argument('--no-precompile', action='store_true', help='pc: turn off the desktop shader precompile (A/B)')
    args = parser.parse_args()
    results = asyncio.run(run_pc(args) if args.target == 'pc' else run_phone(args))
    os.makedirs(os.path.dirname(os.path.abspath(args.out)), exist_ok=True)
    with open(args.out, 'w', encoding='utf-8') as f:
        json.dump(results, f, ensure_ascii=False)
    print('saved', args.out)


if __name__ == '__main__':
    main()
