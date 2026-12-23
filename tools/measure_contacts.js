// Measures each guitar/bass GLB in baku and prints the string plane plus the
// neck span. Feed the output into assets/instruments/contacts.json.
//   ba --session rig script --root . tools/measure_contacts.js
const tf = (m, c) => ({
  x: m[0][0] * c[0] + m[0][1] * c[1] + m[0][2] * c[2] + m[0][3],
  y: m[1][0] * c[0] + m[1][1] * c[1] + m[1][2] * c[2] + m[1][3],
  z: m[2][0] * c[0] + m[2][1] * c[1] + m[2][2] * c[2] + m[2][3],
});
const files = fs.list("assets/instruments").filter(f => f.endsWith(".glb"))
  .map(f => f.replace(/\.glb$/, "")).filter(f => !/Drum|Keyboard|Microphone|MicBoom/.test(f));
const out = {};
for (const n of files) {
  const before = new Set(D.objects.map(o => o.name));
  await ba.asset.import({ path: `assets/instruments/${n}.glb` });
  const added = D.objects.filter(o => !before.has(o.name) && o.type === "MESH");
  const ob = added.find(o => o.name === n) || added[0];
  const mats = ob.data.materials.map(m => m ? m.name : "");
  const ci = mats.findIndex(m => /chrome|steel|metal/i.test(m));
  const ri = mats.findIndex(m => /rosewood|fretboard/i.test(m));
  const mw = ob.matrix_world, vs = ob.data.vertices, polys = ob.data.polygons;
  let y0 = 1e9, y1 = -1e9;
  for (let pi = 0; pi < polys.length; pi++) {
    if (polys[pi].material_index !== ri) continue;
    for (const i of polys[pi].vertices) { const p = tf(mw, vs[i].co); if (p.y < y0) y0 = p.y; if (p.y > y1) y1 = p.y; }
  }
  const a = y0 + 0.03, b = y1 - 0.03, zs = [], xs = [];
  for (let pi = 0; pi < polys.length; pi++) {
    if (polys[pi].material_index !== ci) continue;
    for (const i of polys[pi].vertices) {
      const p = tf(mw, vs[i].co);
      if (p.y > a && p.y < b) { zs.push(p.z); xs.push(p.x); }
    }
  }
  zs.sort((p, q) => p - q); xs.sort((p, q) => p - q);
  const q = (arr, f) => arr.length ? arr[Math.min(arr.length - 1, Math.floor(f * (arr.length - 1)))] : null;
  out[n] = { plane: +(q(zs, 0.90) - 0.0005).toFixed(4), nut: +y0.toFixed(3), body: +y1.toFixed(3), span: +(q(xs, 0.98) || 0).toFixed(3), samples: zs.length };
  for (const o of D.objects.filter(o => !before.has(o.name))) D.objects.remove(o, { do_unlink: true });
}
return out;
