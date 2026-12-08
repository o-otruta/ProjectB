// What a Unity WebGL .data.br is made of.
//
// Usage:
//   node tools/webcheck/build_size.js <path to *.data.br> [--packed <buildreport_packed.json>] [--folders] [--whole] [--out <json>]
//
// - Unpacks the UnityWebData container and the data.unity3d archive inside it (UnityFS with LZ4 / LZ4HC blocks).
// - --packed: per-asset estimate. The list comes from tools/webcheck/export_build_report.cs (BuildReport.packedAssets
//   with file offsets). Each asset is compressed with Brotli 9 on its own and without LZ4, so the numbers are for
//   ranking: their sum is lower than the real file, which has LZ4 inside and no cross-asset context.
// - --folders: the same estimate grouped by asset folder.
// - --whole: Brotli 11 over the whole container with LZ4 inside (as now) and without it. Slow: about 3 minutes.
// Node 18+ (built-in zlib Brotli), no packages.
'use strict';
const fs = require('fs');
const zlib = require('zlib');

const argv = process.argv.slice(2);
const opt = (name) => { const i = argv.indexOf(name); return i >= 0 ? argv[i + 1] : null; };
const flag = (name) => argv.includes(name);
const dataPath = argv[0];
if (!dataPath || dataPath.startsWith('--')) {
  console.error('usage: node build_size.js <*.data.br> [--packed <json>] [--folders] [--whole] [--out <json>]');
  process.exit(1);
}

const kb = (n) => (n / 1024).toFixed(0).padStart(7) + ' KiB';
const br = (buf, q) => zlib.brotliCompressSync(buf, {
  params: {
    [zlib.constants.BROTLI_PARAM_QUALITY]: q,
    [zlib.constants.BROTLI_PARAM_SIZE_HINT]: buf.length,
    [zlib.constants.BROTLI_PARAM_LGWIN]: 24,
  },
}).length;

// --- UnityWebData1.0: magic, u32 header size, entries (u32 offset, u32 size, u32 name length, name)
const raw = zlib.brotliDecompressSync(fs.readFileSync(dataPath));
if (raw.toString('ascii', 0, 15) !== 'UnityWebData1.0') throw new Error('not a UnityWebData container');
const headerSize = raw.readUInt32LE(16);
const files = {};
for (let pos = 20; pos < headerSize;) {
  const off = raw.readUInt32LE(pos), size = raw.readUInt32LE(pos + 4), nameLen = raw.readUInt32LE(pos + 8);
  files[raw.toString('utf8', pos + 12, pos + 12 + nameLen)] = raw.subarray(off, off + size);
  pos += 12 + nameLen;
}

// --- LZ4 block decoder
function lz4(src, dstSize) {
  const dst = Buffer.alloc(dstSize);
  let si = 0, di = 0;
  while (si < src.length) {
    const token = src[si++];
    let lit = token >> 4;
    if (lit === 15) { let b; do { b = src[si++]; lit += b; } while (b === 255); }
    src.copy(dst, di, si, si + lit); si += lit; di += lit;
    if (si >= src.length) break;
    const off = src[si] | (src[si + 1] << 8); si += 2;
    let ml = token & 15;
    if (ml === 15) { let b; do { b = src[si++]; ml += b; } while (b === 255); }
    ml += 4;
    let mp = di - off;
    for (let k = 0; k < ml; k++) dst[di++] = dst[mp++];
  }
  if (di !== dstSize) throw new Error(`lz4: got ${di} bytes, expected ${dstSize}`);
  return dst;
}

// --- UnityFS archive (data.unity3d)
function cstr(buf, p) { const e = buf.indexOf(0, p); return [buf.toString('utf8', p, e), e + 1]; }
function unpackUnityFS(buf) {
  let p = 0, sig, v1, v2;
  [sig, p] = cstr(buf, p);
  if (sig !== 'UnityFS') throw new Error('not UnityFS: ' + sig);
  const version = buf.readUInt32BE(p); p += 4;
  [v1, p] = cstr(buf, p); [v2, p] = cstr(buf, p);
  p += 8; // total size
  const cSize = buf.readUInt32BE(p), uSize = buf.readUInt32BE(p + 4), flags = buf.readUInt32BE(p + 8); p += 12;
  if (version >= 7) p = (p + 15) & ~15;
  const infoStart = (flags & 0x80) ? buf.length - cSize : p;
  const infoRaw = buf.subarray(infoStart, infoStart + cSize);
  const info = (flags & 0x3f) === 0 ? infoRaw : lz4(infoRaw, uSize);
  let q = 16; // hash
  const blockCount = info.readUInt32BE(q); q += 4;
  const blocks = [];
  for (let i = 0; i < blockCount; i++, q += 10) {
    blocks.push({ u: info.readUInt32BE(q), c: info.readUInt32BE(q + 4), f: info.readUInt16BE(q + 8) });
  }
  const nodes = [];
  const nodeCount = info.readUInt32BE(q); q += 4;
  for (let i = 0; i < nodeCount; i++) {
    const off = Number(info.readBigUInt64BE(q)), size = Number(info.readBigUInt64BE(q + 8)); q += 20;
    let name; [name, q] = cstr(info, q);
    nodes.push({ off, size, name });
  }
  let d = (flags & 0x80) ? p : infoStart + cSize;
  if (flags & 0x200) d = (d + 15) & ~15;
  const types = {};
  const parts = blocks.map((b) => {
    const chunk = buf.subarray(d, d + b.c); d += b.c;
    const t = b.f & 0x3f; types[t] = (types[t] || 0) + 1;
    return t === 0 ? chunk : lz4(chunk, b.u);
  });
  const data = Buffer.concat(parts);
  const out = {};
  for (const n of nodes) out[n.name] = data.subarray(n.off, n.off + n.size);
  return { unity: v2, blockTypes: types, nodes, files: out, rawSize: data.length };
}

const COMPRESSION = { 0: 'none', 1: 'LZMA', 2: 'LZ4', 3: 'LZ4HC' };
const archive = files['data.unity3d'] ? unpackUnityFS(files['data.unity3d']) : null;
const result = { dataBr: fs.statSync(dataPath).size, container: raw.length };

console.log(`data.br ${kb(result.dataBr)} | container ${kb(raw.length)}`);
for (const [name, buf] of Object.entries(files)) console.log(`  ${kb(buf.length)}  ${name}`);
if (archive) {
  const blocks = Object.entries(archive.blockTypes).map(([t, n]) => `${n} ${COMPRESSION[t] || t}`).join(', ');
  console.log(`data.unity3d (${archive.unity}): raw ${kb(archive.rawSize)}, blocks: ${blocks}`);
  for (const n of archive.nodes) console.log(`  ${kb(n.size)}  ${n.name}`);
  result.archive = { raw: archive.rawSize, blockTypes: archive.blockTypes, nodes: archive.nodes.map(({ name, size }) => ({ name, size })) };
}

const packedPath = opt('--packed');
if (packedPath) {
  const all = { ...files, ...(archive ? archive.files : {}) };
  const packed = JSON.parse(fs.readFileSync(packedPath, 'utf8'));
  const rows = new Map();
  let missing = 0;
  for (const a of packed) {
    const buf = all[a.f];
    if (!buf || a.o + a.s > buf.length) { missing++; continue; }
    const key = a.p + '|' + a.t;
    const row = rows.get(key) || { path: a.p, type: a.t, raw: 0, est: 0, n: 0 };
    row.raw += a.s; row.est += br(buf.subarray(a.o, a.o + a.s), 9); row.n++;
    rows.set(key, row);
  }
  const list = [...rows.values()].sort((x, y) => y.est - x.est);
  const group = (keyOf) => {
    const m = new Map();
    for (const r of list) {
      const k = keyOf(r);
      const g = m.get(k) || { key: k, raw: 0, est: 0, n: 0 };
      g.raw += r.raw; g.est += r.est; g.n += r.n; m.set(k, g);
    }
    return [...m.values()].sort((x, y) => y.est - x.est);
  };
  const category = (r) => {
    const p = r.path;
    if (/FilmGrain/.test(p)) return 'URP film grain textures';
    if (/BlueNoise/.test(p)) return 'URP blue noise textures';
    if (/SMAA/.test(p)) return 'URP SMAA textures';
    if (/ SDF\.asset$|\.ttf$|\.otf$/.test(p)) return 'TMP fonts / atlases';
    if (r.type === 'Mesh') return 'Meshes';
    if (r.type === 'Shader') return /render-pipelines/.test(p) ? 'Shaders (URP package)' : 'Shaders (project / other)';
    if (r.type === 'AudioClip') return 'Audio';
    if (r.type === 'Texture2D' || r.type === 'Sprite' || r.type === 'Cubemap') return /_UI\//.test(p) ? 'UI textures / sprites' : 'Other textures';
    if (/unity_builtin_extra|unity default resources/.test(p)) return 'Unity built-in';
    return 'Other: ' + r.type;
  };
  const folder = (r) => {
    const p = r.path.replace(/^Assets\//, '');
    const m = p.match(/^(_VoxelModels\/[^/]+|_Audio\/[^/]+|_UI\/[^/]+|_Shaders\/[^/]+|Packages\/[^/]+\/[^/]+|[^/]+)/);
    return (m ? m[1] : p) + (r.type === 'Shader' ? ' [shader]' : '');
  };
  const sum = list.reduce((s, r) => s + r.est, 0);
  console.log(`--- per-asset estimate (Brotli 9 each, no LZ4): ${kb(sum)}, assets not found: ${missing}`);
  console.log('  raw / estimate / count');
  const categories = group(category);
  for (const g of categories) console.log(`${kb(g.raw)} ${kb(g.est)} ${String(g.n).padStart(5)}  ${g.key}`);
  if (flag('--folders')) {
    console.log('--- by folder');
    for (const g of group(folder).slice(0, 40)) console.log(`${kb(g.raw)} ${kb(g.est)} ${String(g.n).padStart(5)}  ${g.key}`);
  }
  console.log('--- top assets');
  for (const r of list.slice(0, 40)) console.log(`${kb(r.raw)} ${kb(r.est)}  ${r.type.padEnd(12)} ${r.path}`);
  Object.assign(result, { perAssetEstimate: sum, missing, categories, top: list.slice(0, 150) });
}

if (flag('--whole')) {
  if (!archive) throw new Error('--whole needs data.unity3d in the container');
  const others = Object.entries(files).filter(([k]) => k !== 'data.unity3d').map(([, b]) => b);
  const t0 = Date.now();
  const withLz4 = br(raw, 11);
  const withoutLz4 = br(Buffer.concat([...Object.values(archive.files), ...others]), 11);
  console.log(`--- Brotli 11, whole container: with LZ4 inside ${kb(withLz4)}, without LZ4 ${kb(withoutLz4)} (${((Date.now() - t0) / 1000).toFixed(0)} s)`);
  result.whole = { withLz4, withoutLz4 };
}

const outPath = opt('--out');
if (outPath) fs.writeFileSync(outPath, JSON.stringify(result, null, 1));
