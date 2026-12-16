"""Record the GPU programs a Web build links in desktop Chrome, for the parallel precompile of the first visit
(ProjectBShaderPrecompile.jslib, 21.17).

Usage:
    python tools/webcheck/capture_shader_programs.py <url> [--seconds 75] [--channel chrome|msedge] [--build-dir Builds/X]

Opens the build in a new browser profile (no caches, no shader salt: the sources must be byte-exact) with the precompile
turned off (window.__pbPrecompileDisabled), plays the first run with the keyboard like check_webgl.py (picks a card on
every LevelUp, so the LevelUp screen and the shader warmup's later windows are covered) and records, on Unity's own
context only:
- every linked program: its shaders (type and source) and the bindAttribLocation calls before the link, in first-link
  order, each program once;
- the context attributes and the extensions Unity asked for (getExtension), which the precompile context copies: the
  browser's program cache key includes the context's extensions.

Writes Assets/StreamingAssets/ShaderPrecompile/programs.json.gz (gzip, mtime 0) and, with --build-dir, the same file into
that build's StreamingAssets, so a built folder can be tested without a rebuild. Shader sources repeat across programs,
so each source is stored once (sources[]; programs[].s = [[type, source index]], programs[].b = [[index, name]]).

Re-capture whenever the Web shader warmup list is re-recorded (tools/webcheck/README.md): after shader changes the
recorded sources no longer match Unity's, the precompile then compiles programs nobody uses and the cache misses
(no errors, just no gain).
"""
import argparse
import asyncio
import gzip
import json
import os
import re
import shutil
import sys
import tempfile
import time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import load_timeline as lt  # noqa: E402

OUT_PATH = 'Assets/StreamingAssets/ShaderPrecompile/programs.json.gz'
WARMUP_CONFIG = 'Assets/Resources/Rendering/ShaderWarmupConfig.asset'

# Unity's context is the one on a canvas in the page; Unity's capability probes and the precompile use detached canvases.
CAPTURE_JS = r"""
(() => {
  window.__pbPrecompileDisabled = true;
  const P = WebGL2RenderingContext.prototype;
  const unity = (gl) => gl && gl.canvas && gl.canvas.isConnected && !gl.canvas.__pbPrecompile;
  const C = window.__cap = { programs: [], extensions: [], attributes: null };
  const type = new WeakMap(), src = new WeakMap(), att = new WeakMap(), binds = new WeakMap();
  const ge = P.getExtension; P.getExtension = function(name) {
    if (unity(this)) { if (C.extensions.indexOf(name) < 0) C.extensions.push(name); if (!C.attributes) C.attributes = this.getContextAttributes(); }
    return ge.call(this, name); };
  const cs = P.createShader; P.createShader = function(t) { const s = cs.call(this, t); type.set(s, t); return s; };
  const ss = P.shaderSource; P.shaderSource = function(s, text) { src.set(s, text); return ss.call(this, s, text); };
  const as = P.attachShader; P.attachShader = function(p, s) { const l = att.get(p) || []; l.push(s); att.set(p, l); return as.call(this, p, s); };
  const ds = P.detachShader; P.detachShader = function(p, s) { const l = att.get(p) || []; const i = l.indexOf(s); if (i >= 0) l.splice(i, 1); return ds.call(this, p, s); };
  const ba = P.bindAttribLocation; P.bindAttribLocation = function(p, i, n) { const l = binds.get(p) || []; l.push([i, n]); binds.set(p, l); return ba.call(this, p, i, n); };
  const tf = P.transformFeedbackVaryings; P.transformFeedbackVaryings = function(p, v, m) { C.transformFeedback = (C.transformFeedback || 0) + 1; return tf.call(this, p, v, m); };
  const lp = P.linkProgram; P.linkProgram = function(p) {
    if (unity(this)) C.programs.push({ t: performance.now(),
      s: (att.get(p) || []).map(s => [type.get(s), src.get(s)]), b: binds.get(p) || [] });
    return lp.call(this, p); };
})();
"""

GPU_JS = """() => { const g = document.createElement('canvas').getContext('webgl2'); const e = g && g.getExtension('WEBGL_debug_renderer_info');
  return g ? (e ? g.getParameter(e.UNMASKED_RENDERER_WEBGL) : g.getParameter(g.RENDERER)) : null; }"""


def warmup_variant_count():
    """Variants in ShaderWarmupConfig (both its Boot list and any later list): '- shader:' entries of the asset."""
    try:
        with open(WARMUP_CONFIG, encoding='utf-8') as f:
            return sum(1 for line in f if re.match(r'\s*- shader:', line))
    except OSError:
        return None


async def capture(args):
    from playwright.async_api import async_playwright
    profile = tempfile.mkdtemp(prefix='pb_capture_')
    try:
        async with async_playwright() as p:
            ctx = await p.chromium.launch_persistent_context(
                profile, channel=args.channel, headless=True,
                args=['--enable-gpu', '--ignore-gpu-blocklist', '--autoplay-policy=no-user-gesture-required'],
                viewport={'width': 907, 'height': 510}, device_scale_factor=1)
            page = ctx.pages[0] if ctx.pages else await ctx.new_page()
            await page.add_init_script(CAPTURE_JS)
            await page.add_init_script(lt.HOOK.replace('SALT', 'null'))
            await page.goto(args.url, wait_until='commit')
            boot = lt.summarize(await lt.wait_loaded(page.evaluate, settle_s=1))
            hidden, warmup = boot['loader_hidden_ms'], boot['warmup']
            # Play like check_webgl.py: a slow circle, a card on every LevelUp, the ultimate now and then.
            keys = ['w', 'd', 's', 'a']
            start, k = time.time(), 0
            while time.time() - start < args.seconds:
                await page.keyboard.down(keys[k % 4])
                await page.wait_for_timeout(900)
                await page.keyboard.up(keys[k % 4])
                k += 1
                await page.keyboard.press('1')
                if k % 6 == 0:
                    await page.keyboard.press('Space')
            cap = await page.evaluate('() => window.__cap')
            gpu = await page.evaluate(GPU_JS)
            await ctx.close()
    finally:
        shutil.rmtree(profile, ignore_errors=True)

    sources, index, programs, seen = [], {}, [], set()
    before_hidden = in_warmup = 0
    for pr in cap['programs']:
        key = json.dumps([pr['s'], pr['b']])
        if key in seen:
            continue
        seen.add(key)
        shaders = []
        for shader_type, text in pr['s']:
            if text not in index:
                index[text] = len(sources)
                sources.append(text)
            shaders.append([shader_type, index[text]])
        programs.append({'s': shaders, 'b': pr['b']})
        before_hidden += hidden is not None and pr['t'] <= hidden
        in_warmup += None not in (warmup['start'], warmup['end']) and warmup['start'] <= pr['t'] <= warmup['end']

    data = {'version': 1, 'captured': time.strftime('%Y-%m-%d %H:%M'), 'url': args.url, 'browser': args.channel, 'gpu': gpu,
            'attributes': cap['attributes'], 'extensions': cap['extensions'], 'sources': sources, 'programs': programs}
    raw = json.dumps(data, separators=(',', ':')).encode('utf-8')
    packed = gzip.compress(raw, compresslevel=9, mtime=0)
    targets = [OUT_PATH]
    if args.build_dir:
        targets.append(os.path.join(args.build_dir, 'StreamingAssets', 'ShaderPrecompile', 'programs.json.gz'))
    for path in targets:
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, 'wb') as f:
            f.write(packed)

    print(f"GPU: {gpu}")
    print(f"links on Unity's context: {len(cap['programs'])}, unique programs: {len(programs)} "
          f"({before_hidden} before the loader hid, {len(programs) - before_hidden} after; {in_warmup} first linked by the Boot warmup, "
          f"ShaderWarmupConfig has {warmup_variant_count()} variants)")
    print(f"unique shader sources: {len(sources)}; JSON {len(raw) / 1e6:.2f} MB, gzip {len(packed) / 1e3:.0f} KB")
    print(f"extensions ({len(cap['extensions'])}): {' '.join(cap['extensions'])}")
    print(f"attributes: {cap['attributes']}")
    if cap.get('transformFeedback'):
        print(f"WARNING: transformFeedbackVaryings called {cap['transformFeedback']} times; not replayed by the precompile")
    print('written:', ', '.join(targets))


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument('url')
    ap.add_argument('--seconds', type=float, default=75)
    ap.add_argument('--channel', default='chrome', choices=['chrome', 'msedge'])
    ap.add_argument('--build-dir', help='also write the file into this build folder (its StreamingAssets)')
    asyncio.run(capture(ap.parse_args()))


if __name__ == '__main__':
    main()
