"""Measure what each part of the picture costs on a phone or tablet: a DEV Web build exposes
window.projectBProbe("command") (DebugCheatMenu.Probe.cs); this script stages a scene through it, freezes it, and
measures Unity frames with every graphics part switched off in turn.

Setup as for phone_cdp.py (adb forward / reverse, serve_br.py with a Development build, PHONE_CDP_PORT); open the
build with phone_cdp.py load first, so the frame hooks are installed and the run has started.

Usage:
    python tools/webcheck/phone_probe.py cmd "<probe command>"      one command, prints the reply ("help" lists them)
    python tools/webcheck/phone_probe.py stage <out dir> [minute] [enemies] [level]
                                                                     god mode, auto-pick, a reaction build, the run minute,
                                                                     a ring of enemies kept topped up; screenshot
    python tools/webcheck/phone_probe.py parts <out dir> [seconds] [parts|floor|tier|post|plan.json]
                                                                     freeze the scene, then base / part off / base...
                                                                     (each step is compared with the mean of the two
                                                                     baselines around it, so slow thermal drift cancels
                                                                     out); results.json + a screenshot per step
    python tools/webcheck/phone_probe.py live <out dir> [seconds]   unfrozen dense scene, current settings

A plan is a list of {"name", "set": [commands], "undo": [commands]} steps; without one the built-in list of parts is
measured. Frames come from the hooks phone_cdp.py installs: fps = frames / seconds and the interval percentiles
(a GPU-bound frame shows up in the interval, not in main_thread_ms).
"""
import asyncio
import base64
import json
import os
import sys
import time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from cdp_raw import BuildTab  # noqa: E402
from phone_cdp import FRAMES_JS, VISIBLE_CANVAS_JS  # noqa: E402

# The reaction build the Visual Benchmark uses: puddles, clouds, chains and statuses on screen at once.
STAGE_ABILITIES = 'RainCloud,ChainLightning,Fireball,PoisonAlchemist,TarFlask,GlacialShatter,AreaTome'

# Each part off on its own (undo puts it back). Names are what the report shows.
DEFAULT_PARTS = [
    {'name': 'post off', 'set': ['post 0'], 'undo': ['post 1']},
    {'name': 'bloom off', 'set': ['bloom 0'], 'undo': ['bloom 1']},
    {'name': 'bloom quarter', 'set': ['bloomquarter 1'], 'undo': ['bloomquarter 0']},
    {'name': 'bloom 3 iterations', 'set': ['bloomiter 3'], 'undo': ['restore-bloom']},
    {'name': 'bloom HQ off', 'set': ['bloomhq 0'], 'undo': ['restore-bloom']},
    {'name': 'HDR off', 'set': ['hdr 0'], 'undo': ['hdr 1']},
    {'name': 'shadows off', 'set': ['shadows 0'], 'undo': ['shadows 1']},
    {'name': 'shadow map 512', 'set': ['shadowres 512'], 'undo': ['restore-shadowres']},
    {'name': 'shadow distance 30 m', 'set': ['shadowdist 30'], 'undo': ['restore-shadowdist']},
    {'name': 'floor no relief', 'set': ['floor norelief'], 'undo': ['restore-floor']},
    {'name': 'floor flat', 'set': ['floor flat'], 'undo': ['restore-floor']},
    {'name': 'floor drawn last', 'set': ['floorlast 1'], 'undo': ['floorlast 0']},
    {'name': 'decor off', 'set': ['decor 0'], 'undo': ['decor 1']},
    {'name': 'outline off', 'set': ['outline 0'], 'undo': ['outline 1']},
    {'name': 'silhouette off', 'set': ['silhouette 0'], 'undo': ['silhouette 1']},
    {'name': 'lights 4', 'set': ['lights 4'], 'undo': ['lights 8']},
    {'name': 'lights 0', 'set': ['lights 0'], 'undo': ['lights 8']},
    # 'hud 0' alone keeps the root canvas with the DEV button, which is the HUD itself: 'all' hides the HUD too.
    {'name': 'HUD off', 'set': ['hud 0 all'], 'undo': ['hud 1']},
    {'name': 'world text off', 'set': ['popups 0'], 'undo': ['popups 1']},
    {'name': 'enemies not drawn', 'set': ['enemies 0'], 'undo': ['enemies 1']},
    {'name': 'render scale 0.75', 'set': ['scale 0.75'], 'undo': ['scale 1']},
]

# Everything drawn with one shader hidden: what that kind of object costs in this scene.
HIDE_SHADERS = [
    ('puddles and clouds', 'ProjectB/ElementSurface'),
    ('ground effects', 'ProjectB/GroundFX'),
    ('ground marks', 'ProjectB/GroundMark'),
    ('element glow particles', 'ProjectB/ElementGlowParticle'),
    ('URP particles', 'Universal Render Pipeline/Particles/Unlit'),
    ('URP Lit objects', 'Universal Render Pipeline/Lit'),
    ('depth prepass objects', 'ProjectB/DepthPrepass'),
    ('voxel models', 'ProjectB/VoxelLit'),
    ('floor', 'ProjectB/ArenaGround'),
]
DEFAULT_PARTS += [{'name': name + ' hidden', 'set': ['hide 1 ' + shader], 'undo': ['hide 0 ' + shader]}
                  for name, shader in HIDE_SHADERS]

# Floor relief variants against the full trace.
FLOOR_PLAN = [{'name': 'floor ' + mode, 'set': ['floor ' + mode], 'undo': ['restore-floor']}
              for mode in ('grooves', 'norelief', 'flat')]

# Light-tier candidates: several switches at once.
TIER_PLAN = [
    {'name': 'grooves floor', 'set': ['floor grooves'], 'undo': ['floor full']},
    {'name': 'grooves + scale 0.85', 'set': ['floor grooves', 'scale 0.85'], 'undo': ['floor full', 'scale 1']},
    {'name': 'grooves + scale 0.75', 'set': ['floor grooves', 'scale 0.75'], 'undo': ['floor full', 'scale 1']},
    {'name': 'grooves + scale 0.75 + lights 4 + bloom quarter',
     'set': ['floor grooves', 'scale 0.75', 'lights 4', 'bloomquarter 1'],
     'undo': ['floor full', 'scale 1', 'lights 8', 'bloomquarter 0']},
]
# What post-processing costs and of what (task 49): the passes it adds, the intermediate's depth format, bloom and
# the uber pass's per-pixel work. 'bloom 0' and 'volfx' reach every volume, the lighting preset's grading one too.
POST_PLAN = [
    {'name': 'post off + HDR off', 'set': ['post 0', 'hdr 0'], 'undo': ['post 1', 'hdr 1']},
    {'name': 'post off', 'set': ['post 0'], 'undo': ['post 1']},
    {'name': 'HDR off', 'set': ['hdr 0'], 'undo': ['hdr 1']},
    {'name': 'depth D24S8', 'set': ['depthfmt d24s8'], 'undo': ['depthfmt default']},
    {'name': 'bloom off', 'set': ['bloom 0'], 'undo': ['bloom 1']},
    {'name': 'bloom quarter', 'set': ['bloomquarter 1'], 'undo': ['restore-bloom']},
    {'name': 'bloom 4 iterations', 'set': ['bloomiter 4'], 'undo': ['restore-bloom']},
    {'name': 'vignette off', 'set': ['volfx Vignette 0'], 'undo': ['volfx Vignette 1']},
    {'name': 'tonemapping off', 'set': ['volfx Tonemapping 0'], 'undo': ['volfx Tonemapping 1']},
    {'name': 'LUT 16', 'set': ['lutsize 16'], 'undo': ['lutsize 32']},
]
PLANS = {'parts': DEFAULT_PARTS, 'floor': FLOOR_PLAN, 'tier': TIER_PLAN, 'post': POST_PLAN}


async def probe(tab, command):
    reply = await tab.evaluate('(c) => window.projectBProbe ? window.projectBProbe(c) : null', command)
    if reply is None:
        sys.exit('window.projectBProbe is missing: open a Development build and wait for the run to start')
    return reply


async def screenshot(tab, path):
    r = await tab.evaluate(VISIBLE_CANVAS_JS)
    shot = await tab.send('Page.captureScreenshot', {
        'format': 'jpeg', 'quality': 88,
        'clip': {'x': r['x'], 'y': r['y'], 'width': r['w'], 'height': r['h'], 'scale': 1}})
    with open(path, 'wb') as f:
        f.write(base64.b64decode(shot['data']))


async def frames(tab, seconds):
    return await tab.evaluate(FRAMES_JS, float(seconds))


def slug(name):
    return ''.join(c if c.isalnum() else '_' for c in name).strip('_').lower()


class Restorer:
    """Remembers the starting values the 'restore-*' undo commands put back."""

    def __init__(self, status, gfx=''):
        graphics = status.get('graphics', '')
        # The ladder level the scene started at ("level 6/8 (Baked, ..."): 'restore-floor' applies it again, since
        # 'floor full' would put the per-pixel relief on a level that bakes the floor.
        words = gfx.split()
        self.level = words[1].split('/')[0] if len(words) > 1 and words[0] == 'level' else None
        self.status = status
        self.graphics = graphics
        # The bloom the scene started with, from status "on Half it6 hq0 thr1.1".
        self.bloom = ['bloomiter 6', 'bloomhq 0', 'bloomquarter 0', 'bloom 1']
        words = status.get('bloom', '').split()
        if len(words) >= 4 and words[2].startswith('it') and words[3].startswith('hq'):
            self.bloom = [f'bloomiter {words[2][2:]}', f'bloomhq {words[3][2:]}',
                          f'bloomquarter {1 if words[1] == "Quarter" else 0}', f'bloom {1 if words[0] == "on" else 0}']

    async def run(self, tab, command):
        if command == 'restore-bloom':
            # bloomiter / bloomhq change the volume's runtime copy; put back everything bloom-related at once.
            for c in self.bloom:
                await probe(tab, c)
            return
        if command == 'restore-floor':
            await probe(tab, f'gfx level {self.level}' if self.level is not None else 'floor full')
            return
        if command == 'restore-shadowres':
            await probe(tab, 'shadowres 1024')
            return
        if command == 'restore-shadowdist':
            await probe(tab, 'shadowdist 56')
            return
        await probe(tab, command)


async def measure_parts(tab, out, seconds, plan):
    os.makedirs(out, exist_ok=True)
    await probe(tab, 'freeze 1')
    await probe(tab, 'topup 0')  # a top-up mid-measurement would change the scene
    await asyncio.sleep(2)
    status = json.loads(await probe(tab, 'status'))
    restorer = Restorer(status, await probe(tab, 'gfx'))
    print('status:', json.dumps(status, ensure_ascii=False))
    results = {'status': status, 'seconds': seconds, 'steps': []}
    await screenshot(tab, os.path.join(out, '00_baseline.jpg'))
    # base, part off, base, next part off, base...: each part is compared with the mean of the baselines measured
    # right before and right after it, so slow drift (heat, a scene still settling) cancels out.
    base_before = await frames(tab, seconds)
    for i, step in enumerate(plan, 1):
        for c in step['set']:
            await restorer.run(tab, c)
        await asyncio.sleep(1.5)
        off = await frames(tab, seconds)
        await screenshot(tab, os.path.join(out, f'{i:02d}_{slug(step["name"])}.jpg'))
        for c in step.get('undo', []):
            await restorer.run(tab, c)
        await asyncio.sleep(1.5)
        base_after = await frames(tab, seconds)
        fps = [base_before['fps'], base_after['fps']]
        b_ms = sum(1000.0 / v for v in fps) / 2 if all(fps) else None
        o_ms = 1000.0 / off['fps'] if off['fps'] else None
        delta = round(b_ms - o_ms, 2) if b_ms and o_ms else None
        row = {'name': step['name'], 'base_before': base_before, 'off': off, 'base_after': base_after,
               'base_ms': round(b_ms, 2) if b_ms else None, 'off_ms': round(o_ms, 2) if o_ms else None,
               'saves_ms': delta, 'saves_pct': round(100 * delta / b_ms, 1) if delta is not None else None}
        results['steps'].append(row)
        print(f'{step["name"]:<34} base {fps[0]:>5}/{fps[1]:<5} fps ({row["base_ms"]} ms)  '
              f'off {off["fps"]:>5} fps ({row["off_ms"]} ms)  saves {delta} ms ({row["saves_pct"]}%)', flush=True)
        with open(os.path.join(out, 'results.json'), 'w', encoding='utf-8') as f:
            json.dump(results, f, ensure_ascii=False, indent=1)
        base_before = base_after
    # The scene stays frozen for follow-up measurements: "cmd freeze 0" lets it run again.
    return results


async def main():
    if len(sys.argv) < 3:
        sys.exit(__doc__)
    cmd, args = sys.argv[1], sys.argv[2:]
    async with BuildTab.open() as tab:

        if cmd == 'cmd':
            print(await probe(tab, ' '.join(args)))

        elif cmd == 'stage':
            out = args[0]
            # Run minute of the staged scene (9:00 was wave 30 before the run lost its waves, 22.1h).
            minute = float(args[1]) if len(args) > 1 else 9
            enemies = int(args[2]) if len(args) > 2 else 180
            level = int(args[3]) if len(args) > 3 else 10
            os.makedirs(out, exist_ok=True)
            print(await probe(tab, f'stage {minute:g} {STAGE_ABILITIES} {level}'))
            await probe(tab, 'spawns frozen')
            await probe(tab, f'ring {enemies} 7 15')
            await probe(tab, f'topup {enemies} 8 16')
            # Let the build fire for a while so puddles, clouds and statuses fill the screen.
            await asyncio.sleep(12)
            print(await probe(tab, 'status'))
            await screenshot(tab, os.path.join(out, 'staged.jpg'))

        elif cmd == 'parts':
            out = args[0]
            seconds = float(args[1]) if len(args) > 1 else 6.0
            plan = DEFAULT_PARTS
            if len(args) > 2 and args[2] in PLANS:
                plan = PLANS[args[2]]
            elif len(args) > 2:
                with open(args[2], encoding='utf-8') as f:
                    plan = json.load(f)
            await measure_parts(tab, out, seconds, plan)

        elif cmd == 'live':
            out = args[0]
            seconds = float(args[1]) if len(args) > 1 else 10.0
            os.makedirs(out, exist_ok=True)
            result = await frames(tab, seconds)
            status = await probe(tab, 'status')
            await screenshot(tab, os.path.join(out, f'live_{int(time.time())}.jpg'))
            print(json.dumps({'frames': result, 'status': json.loads(status)}, ensure_ascii=False))

        else:
            sys.exit(__doc__)


if __name__ == '__main__':
    asyncio.run(main())
