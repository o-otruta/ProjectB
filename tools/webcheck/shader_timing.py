"""Load a Unity WebGL build and measure where WebGL shader compile/link time goes until the loader hides.

Usage: python tools/webcheck/shader_timing.py <url> <chrome|msedge|chromium> <out json> [program ids to dump]
Patches WebGL2 calls in the page: compileShader, linkProgram, the first status queries and long draw calls
(ANGLE may compile at first draw), and attributes the time to programs tagged by uniform names in their source.
A comma-separated list of program ids (from a previous run) dumps their GLSL next to the json.
Each run uses a fresh browser profile, so every run is a cold start; run twice per build and compare.
"""
import json
import re
import sys
import time

from playwright.sync_api import sync_playwright

url, channel, out_path = sys.argv[1], sys.argv[2], sys.argv[3]

INIT_JS = r"""
(() => {
  const P = WebGL2RenderingContext.prototype;
  const now = () => performance.now();
  const src = new WeakMap();      // shader -> source
  const progShaders = new WeakMap(); // program -> [shader]
  const progInfo = new WeakMap(); // program -> info
  const all = [];
  let current = null;
  window.__sh = { all, parallel: false, hidden: null, compileMs: 0 };
  const info = (p) => { let i = progInfo.get(p); if (!i) { i = { id: all.length, ms: 0, link: 0, status: 0, draw: 0, fs: '', vs: '', firstDraw: true, t: 0 }; progInfo.set(p, i); all.push(i); } return i; };
  const wrap = (name, fn) => { const orig = P[name]; P[name] = function(...a) { return fn.call(this, orig, a); }; };
  wrap('getExtension', function(orig, a) { const r = orig.apply(this, a); if (a[0] === 'KHR_parallel_shader_compile' && r) window.__sh.parallel = true; return r; });
  wrap('shaderSource', function(orig, a) { src.set(a[0], a[1]); return orig.apply(this, a); });
  wrap('attachShader', function(orig, a) { const l = progShaders.get(a[0]) || []; l.push(a[1]); progShaders.set(a[0], l); return orig.apply(this, a); });
  wrap('compileShader', function(orig, a) { const t = now(); const r = orig.apply(this, a); window.__sh.compileMs += now() - t; return r; });
  wrap('linkProgram', function(orig, a) {
    const i = info(a[0]); i.t = now();
    for (const s of (progShaders.get(a[0]) || [])) { const text = src.get(s) || ''; if (text.indexOf('#define FRAGMENT') >= 0 || text.indexOf('gl_Position') < 0) i.fs += text; else i.vs += text; }
    const t = now(); const r = orig.apply(this, a); const d = now() - t; i.link += d; i.ms += d; window.__sh.compileMs += d; return r; });
  wrap('getProgramParameter', function(orig, a) {
    const t = now(); const r = orig.apply(this, a); const d = now() - t;
    if (d > 0.5) { const i = info(a[0]); i.status += d; i.ms += d; window.__sh.compileMs += d; }
    return r; });
  wrap('getShaderParameter', function(orig, a) { const t = now(); const r = orig.apply(this, a); const d = now() - t; if (d > 0.5) window.__sh.compileMs += d; return r; });
  wrap('useProgram', function(orig, a) { current = a[0]; return orig.apply(this, a); });
  for (const name of ['drawElements', 'drawArrays', 'drawElementsInstanced', 'drawArraysInstanced', 'drawRangeElements']) {
    if (!P[name]) continue;
    wrap(name, function(orig, a) {
      const t = now(); const r = orig.apply(this, a); const d = now() - t;
      if (current && d > 2) { const i = info(current); i.draw += d; i.ms += d; window.__sh.compileMs += d; }
      return r; });
  }
})();
"""

TAGS_JS = r"""
() => {
  const sh = window.__sh;
  const rows = sh.all.map(i => {
    const text = i.fs || i.vs;
    const names = Array.from(new Set((text.match(/\b_[A-Z][A-Za-z0-9_]+/g) || []))).slice(0, 12);
    const flags = [];
    if (/unity_FogParams|unity_FogColor/.test(text)) flags.push('fog');
    if (/gl_InstanceID|unity_InstanceID|UNITY_SUPPORT_INSTANCING|unity_Builtins0Array|UnityInstancing/.test(text)) flags.push('inst');
    if (/_MainLightShadowmapTexture|_MainLightWorldToShadow/.test(text)) flags.push('shadow');
    if (/_AdditionalLightsPosition/.test(text)) flags.push('addl');
    return { id: i.id, ms: +i.ms.toFixed(1), link: +i.link.toFixed(1), status: +i.status.toFixed(1), draw: +i.draw.toFixed(1),
             fsLen: i.fs.length, vsLen: i.vs.length, flags: flags.join(','), names: names.join(' '),
             fsHash: (() => { let h = 0; for (let k = 0; k < i.fs.length; k++) h = (h * 31 + i.fs.charCodeAt(k)) | 0; return h; })(),
             vsHash: (() => { let h = 0; for (let k = 0; k < i.vs.length; k++) h = (h * 31 + i.vs.charCodeAt(k)) | 0; return h; })(),
             head: i.fs.slice(0, 300) };
  });
  rows.sort((a, b) => b.ms - a.ms);
  return { parallel: sh.parallel, programs: sh.all.length, compileMs: +sh.compileMs.toFixed(1), top: rows };
}
"""


with sync_playwright() as p:
    launch = {'headless': True, 'args': ['--enable-gpu', '--ignore-gpu-blocklist', '--autoplay-policy=no-user-gesture-required']}
    if channel != 'chromium':
        launch['channel'] = channel
    browser = p.chromium.launch(**launch)
    context = browser.new_context(viewport={'width': 907, 'height': 510}, device_scale_factor=1)
    context.add_init_script(INIT_JS)
    page = context.new_page()
    t0 = time.time()
    page.goto(url, wait_until='load', timeout=120000)
    t_load = time.time() - t0
    start = time.time()
    hidden = None
    while time.time() - start < 90:
        if page.evaluate("() => { const b = document.querySelector('#unity-loading-bar'); return !b || b.style.display === 'none'; }"):
            hidden = round(time.time() - start, 2)
            break
        page.wait_for_timeout(50)
    at_hidden = page.evaluate(TAGS_JS)
    dump_ids = [int(x) for x in (sys.argv[4].split(',') if len(sys.argv) > 4 else [])]
    if dump_ids:
        texts = page.evaluate("(ids) => ids.map(id => { const i = window.__sh.all[id]; return i ? [i.vs, i.fs] : ['', '']; })", dump_ids)
        for pid, (vs_text, fs_text) in zip(dump_ids, texts):
            open(out_path + f'.p{pid}.vs.glsl', 'w', encoding='utf-8').write(vs_text)
            open(out_path + f'.p{pid}.fs.glsl', 'w', encoding='utf-8').write(fs_text)
    page.wait_for_timeout(5000)
    after = page.evaluate(TAGS_JS)
    browser.close()

result = {'url': url, 'load_event_s': round(t_load, 2), 'loader_hidden_after_load_s': hidden,
          'at_hidden': at_hidden, 'five_s_later': {k: after[k] for k in ('programs', 'compileMs')}}
with open(out_path, 'w', encoding='utf-8') as f:
    json.dump(result, f, ensure_ascii=False, indent=1)
print(json.dumps({k: result[k] for k in ('load_event_s', 'loader_hidden_after_load_s')}),
      'parallel', at_hidden['parallel'], 'programs', at_hidden['programs'], 'compileMs', at_hidden['compileMs'],
      '| 5 s later', result['five_s_later'])
for r in at_hidden['top'][:25]:
    print(f"{r['ms']:8.1f} ms id={r['id']:3d} fs={r['fsLen']:6d}/{r['fsHash']:11d} vs={r['vsLen']:6d}/{r['vsHash']:11d} {r['names'][:60]}")
