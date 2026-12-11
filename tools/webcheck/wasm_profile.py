"""Sample the build's main thread with the V8 CPU profiler and print where the time goes, by wasm function.

Unity's markers (phone_probe.py cpu) cover only what has a marker; this sees every function. Development builds keep
the wasm function names: C# methods show up as IL2CPP names (EnemyBase_Tick_m...), engine code as C++ names
(ParticleSystemGeometryJob::RenderJob...). Works on a phone over adb (PHONE_CDP_PORT) or on any Chrome started with
--remote-debugging-port.

Usage:
    python tools/webcheck/wasm_profile.py record <seconds> <out.cpuprofile> [top]
                                            sample the build's tab (localhost / 127.0.0.1) every 200 us, save the
                                            profile (opens in Chrome DevTools > Performance) and print the summary
    python tools/webcheck/wasm_profile.py summary <file.cpuprofile> [top]
                                            self and inclusive time per function, % of the busy main thread
    python tools/webcheck/wasm_profile.py children <file.cpuprofile> <function name> [top]
                                            what the function spends its time on: the direct callees under it
    python tools/webcheck/wasm_profile.py callers <file.cpuprofile> <name prefix> [top]
                                            the nearest C# callers (names with _m) of a function

- Stop the probe's CPU recorders first: 'phone_probe.py cmd "cpu start 10 Main~Thread"' leaves one recorder. A
  recording of whole categories (cpu start ... @Render,Scripts) keeps ~1 200 recorders alive until the next start, and
  their callbacks (ProfilerRecorder::SampleCallback, emscripten_get_now) then take ~20 % of the profile.
- Names are matched exactly in 'children' (copy them from the summary); 'callers' takes a prefix.
"""
import asyncio
import collections
import json
import os
import sys

CDP_URL = 'http://127.0.0.1:' + os.environ.get('PHONE_CDP_PORT', '9333')
IDLE = ('(idle)', '(program)', '(garbage collector)')


async def record(seconds, out):
    from playwright.async_api import async_playwright
    async with async_playwright() as p:
        browser = await p.chromium.connect_over_cdp(CDP_URL)
        page = None
        for ctx in browser.contexts:
            for pg in ctx.pages:
                if pg.url.startswith('http://localhost:') or pg.url.startswith('http://127.0.0.1:'):
                    page = pg
        if page is None:
            sys.exit('no tab with the build (localhost / 127.0.0.1)')
        cdp = await page.context.new_cdp_session(page)
        await cdp.send('Profiler.enable')
        await cdp.send('Profiler.setSamplingInterval', {'interval': 200})
        await cdp.send('Profiler.start')
        await asyncio.sleep(seconds)
        profile = (await cdp.send('Profiler.stop'))['profile']
        with open(out, 'w') as f:
            json.dump(profile, f)
        return profile


class Profile:
    def __init__(self, profile):
        self.nodes = {n['id']: n for n in profile['nodes']}
        self.parent = {}
        for n in profile['nodes']:
            for c in n.get('children', []):
                self.parent[c] = n['id']
        self.counts = collections.Counter(profile['samples'])
        self.total = sum(self.counts.values())
        self.busy = sum(c for nid, c in self.counts.items() if self.name(nid) not in IDLE) or 1

    def name(self, node_id):
        return self.nodes[node_id]['callFrame']['functionName'] or '(anonymous)'

    def stack(self, node_id):
        """Function names from the leaf up to the root."""
        names = []
        while node_id is not None:
            names.append(self.name(node_id))
            node_id = self.parent.get(node_id)
        return names


def pct(count, busy):
    return f'{100.0 * count / busy:6.2f}'


def summary(prof, top):
    self_time = collections.Counter()
    total_time = collections.Counter()
    for nid, c in prof.counts.items():
        stack = prof.stack(nid)
        self_time[stack[0]] += c
        for name in set(stack):
            total_time[name] += c
    print(f'samples {prof.total}, busy {prof.busy} ({100.0 * prof.busy / max(prof.total, 1):.1f} %)')
    print('--- self, % of busy')
    for name, c in self_time.most_common(top):
        if name not in IDLE:
            print(pct(c, prof.busy), ' ', name[:150])
    print('--- inclusive, % of busy')
    for name, c in total_time.most_common(top):
        print(pct(c, prof.busy), ' ', name[:150])


def children(prof, target, top):
    under = collections.Counter()
    inside = 0
    for nid, c in prof.counts.items():
        stack = list(reversed(prof.stack(nid)))
        if target not in stack:
            continue
        inside += c
        i = stack.index(target)
        under[stack[i + 1] if i + 1 < len(stack) else '(self)'] += c
    print(f'{target[:100]}: {pct(inside, prof.busy).strip()} % of busy')
    for name, c in under.most_common(top):
        print(pct(c, prof.busy), ' ', name[:150])


def callers(prof, prefix, top):
    by = collections.Counter()
    for nid, c in prof.counts.items():
        stack = prof.stack(nid)
        for i, name in enumerate(stack):
            if name.startswith(prefix):
                caller = next((n for n in stack[i + 1:] if '_m' in n and not n.startswith(prefix)), '(none)')
                by[caller] += c
                break
    for name, c in by.most_common(top):
        print(pct(c, prof.busy), ' ', name[:150])


def main():
    if len(sys.argv) < 3:
        sys.exit(__doc__)
    cmd = sys.argv[1]
    if cmd == 'record':
        top = int(sys.argv[4]) if len(sys.argv) > 4 else 60
        summary(Profile(asyncio.run(record(float(sys.argv[2]), sys.argv[3]))), top)
        return
    with open(sys.argv[2]) as f:
        prof = Profile(json.load(f))
    if cmd == 'summary':
        summary(prof, int(sys.argv[3]) if len(sys.argv) > 3 else 60)
    elif cmd == 'children':
        children(prof, sys.argv[3], int(sys.argv[4]) if len(sys.argv) > 4 else 30)
    elif cmd == 'callers':
        callers(prof, sys.argv[3], int(sys.argv[4]) if len(sys.argv) > 4 else 20)
    else:
        sys.exit(__doc__)


if __name__ == '__main__':
    main()
