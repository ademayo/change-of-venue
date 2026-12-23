import bpy from 'bpy';
import { D, C, mat, addMesh, cylinder, box, torus, joinObjects, setActive } from './lib.js';
import { finishJoin } from './instrument_lib.js';

const { which } = params;

// Accessory geometry is authored around the eye midpoint in Godot local axes:
// +X across the face, +Y up, +Z toward the front (viewer).
const G = (x, y, z) => [x, -z, y];

function meshG(name, verts, faces, material, smooth = false) {
    return addMesh(name, verts.map(v => G(v[0], v[1], v[2])), faces, material, smooth);
}
function cylG(name, p1, p2, r, material, vertices = 12, r2 = null) {
    return cylinder(name, G(p1[0], p1[1], p1[2]), G(p2[0], p2[1], p2[2]), r, material, vertices, true, r2);
}
function torusG(name, cx, cy, cz, radius, tube, material, major = 32, minor = 8, axis = 'Z') {
    const p = G(cx, cy, cz);
    return torus(name, p[0], p[1], p[2], radius, tube, material, major, minor, axis);
}

function ellipseLoop(cx, cy, rx, ry, z, n = 36) {
    const out = [];
    for (let i = 0; i < n; i++) {
        const a = (i / n) * Math.PI * 2;
        out.push([cx + rx * Math.cos(a), cy + ry * Math.sin(a), z]);
    }
    return out;
}
function roundedRectLoop(cx, cy, w, h, r, z, seg = 5) {
    const out = [];
    const hw = w / 2 - r, hh = h / 2 - r;
    const corners = [[hw, -hh, -Math.PI / 2], [hw, hh, 0], [-hw, hh, Math.PI / 2], [-hw, -hh, Math.PI]];
    for (const [ox, oy, a0] of corners) {
        for (let i = 0; i <= seg; i++) {
            const a = a0 + (i / seg) * (Math.PI / 2);
            out.push([cx + ox + r * Math.cos(a), cy + oy + r * Math.sin(a), z]);
        }
    }
    return out;
}
function catmull3(p0, p1, p2, p3, t) {
    const t2 = t * t, t3 = t2 * t;
    const out = [];
    for (let k = 0; k < 3; k++) {
        out.push(0.5 * ((2 * p1[k]) + (-p0[k] + p2[k]) * t + (2 * p0[k] - 5 * p1[k] + 4 * p2[k] - p3[k]) * t2 + (-p0[k] + 3 * p1[k] - 3 * p2[k] + p3[k]) * t3));
    }
    return out;
}
function smoothPath(pts, steps = 6, closed = false) {
    const n = pts.length, out = [];
    if (closed) {
        for (let i = 0; i < n; i++) {
            const p0 = pts[(i - 1 + n) % n], p1 = pts[i], p2 = pts[(i + 1) % n], p3 = pts[(i + 2) % n];
            for (let s = 0; s < steps; s++) out.push(catmull3(p0, p1, p2, p3, s / steps));
        }
    } else {
        for (let i = 0; i < n - 1; i++) {
            const p0 = pts[Math.max(i - 1, 0)], p1 = pts[i], p2 = pts[i + 1], p3 = pts[Math.min(i + 2, n - 1)];
            for (let s = 0; s < steps; s++) out.push(catmull3(p0, p1, p2, p3, s / steps));
        }
        out.push(pts[n - 1].slice());
    }
    return out;
}
const cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
const norm = a => { const l = Math.hypot(a[0], a[1], a[2]) || 1; return [a[0] / l, a[1] / l, a[2] / l]; };
const sub = (a, b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];

function tubeG(name, path, radius, material, opts = {}) {
    const closed = opts.closed ?? false;
    const sides = opts.sides ?? 8;
    const ref = opts.ref ?? [0, 0, 1];
    const pts = opts.smooth === false ? path : smoothPath(path, opts.steps ?? 5, closed);
    const n = pts.length;
    const verts = [], faces = [];
    for (let i = 0; i < n; i++) {
        const prev = pts[closed ? (i - 1 + n) % n : Math.max(i - 1, 0)];
        const next = pts[closed ? (i + 1) % n : Math.min(i + 1, n - 1)];
        const t = norm(sub(next, prev));
        let n1 = cross(t, ref);
        if (Math.hypot(n1[0], n1[1], n1[2]) < 1e-5) n1 = cross(t, [1, 0, 0]);
        n1 = norm(n1);
        const n2 = norm(cross(t, n1));
        for (let s = 0; s < sides; s++) {
            const a = (s / sides) * Math.PI * 2;
            const c = Math.cos(a) * radius, sn = Math.sin(a) * radius;
            verts.push([pts[i][0] + n1[0] * c + n2[0] * sn, pts[i][1] + n1[1] * c + n2[1] * sn, pts[i][2] + n1[2] * c + n2[2] * sn]);
        }
    }
    const segs = closed ? n : n - 1;
    for (let i = 0; i < segs; i++) {
        const j = (i + 1) % n;
        for (let s = 0; s < sides; s++) {
            const s2 = (s + 1) % sides;
            faces.push([i * sides + s, i * sides + s2, j * sides + s2, j * sides + s]);
        }
    }
    if (!closed) {
        const c0 = verts.length; verts.push(pts[0]);
        for (let s = 0; s < sides; s++) faces.push([c0, (s + 1) % sides, s]);
        const c1 = verts.length; verts.push(pts[n - 1]);
        const base = (n - 1) * sides;
        for (let s = 0; s < sides; s++) faces.push([c1, base + s, base + (s + 1) % sides]);
    }
    return meshG(name, verts, faces, material, true);
}
function lensG(name, loop, material, zCenter) {
    const verts = [[loop[0][0] * 0 + (Math.min(...loop.map(p => p[0])) + Math.max(...loop.map(p => p[0]))) / 2, (Math.min(...loop.map(p => p[1])) + Math.max(...loop.map(p => p[1]))) / 2, zCenter]];
    const n = loop.length;
    const faces = [];
    for (let i = 0; i < n; i++) {
        const p = loop[i];
        verts.push([p[0], p[1], zCenter]);
        faces.push([0, 1 + i, 1 + ((i + 1) % n)]);
    }
    return meshG(name, verts, faces, material, false);
}
function frameLoop(name, loop, radius, material, z = null) {
    return tubeG(name, loop, radius, material, { closed: true, sides: 8, ref: [0, 0, 1], smooth: false });
}

function addTemple(P, side, radius, material, yShift = 0, zFront = 0.030) {
    const s = side;
    const path = [
        [s * 0.057, 0.008 + yShift, zFront],
        [s * 0.072, 0.008 + yShift, 0.006],
        [s * 0.081, 0.006 + yShift, -0.040],
        [s * 0.082, 0.004 + yShift, -0.066],
        [s * 0.080, -0.004 + yShift, -0.086],
        [s * 0.075, -0.014 + yShift, -0.094],
    ];
    P.push(tubeG('acc_temple', path, radius, material, { ref: [0, 1, 0], steps: 6, sides: 8 }));
}

// ------------------------------------------------------------------ glasses
function buildGlasses() {
    const P = [];
    const gold = mat('ACC_gold', [0.80, 0.64, 0.30], 1.0, 0.22);
    const glass = mat('ACC_lens_clear', [0.78, 0.90, 0.96], 0.05, 0.04);
    const z = 0.031;
    for (const s of [-1, 1]) {
        const cx = s * 0.0315;
        const loop = ellipseLoop(cx, 0.0, 0.0245, 0.0205, z, 36);
        P.push(frameLoop('acc_rim', loop, 0.0019, gold, z));
        P.push(lensG('acc_lens', loop, glass, z));
        // tiny nose pad arms
        P.push(cylG('acc_pad', [s * 0.008, -0.002, z + 0.002], [s * 0.006, -0.008, z - 0.001], 0.0016, gold, 8));
        P.push(cylG('acc_padend', [s * 0.006, -0.008, z - 0.001], [s * 0.007, -0.011, z - 0.002], 0.0032, glass, 10));
        addTemple(P, s, 0.0018, gold, 0.0, z);
        // hinge rivet on the rim outer corner
        P.push(cylG('acc_rivet', [s * 0.055, 0.008, z + 0.004], [s * 0.055, 0.008, z + 0.001], 0.0022, gold, 10));
    }
    // keyhole bridge arch over the nose
    P.push(tubeG('acc_bridge', [[-0.0075, 0.009, z], [-0.0035, 0.013, z + 0.001], [0.0, 0.0145, z + 0.001], [0.0035, 0.013, z + 0.001], [0.0075, 0.009, z]], 0.0019, gold, { ref: [0, 0, 1], steps: 5, sides: 8 }));
    return finishJoin(P, 'Glasses');
}

// --------------------------------------------------------------- sunglasses
function buildSunglasses() {
    const P = [];
    const black = mat('ACC_black', [0.020, 0.021, 0.025], 0.05, 0.22);
    const metal = mat('ACC_silver', [0.80, 0.82, 0.85], 1.0, 0.20);
    const dark = mat('ACC_lens_dark', [0.030, 0.045, 0.060], 0.10, 0.05);
    const z = 0.032;
    for (const s of [-1, 1]) {
        const cx = s * 0.0315;
        const loop = roundedRectLoop(cx, 0.0, 0.052, 0.0365, 0.0085, z, 6);
        P.push(frameLoop('acc_rim', loop, 0.0031, black, z));
        P.push(lensG('acc_lens', loop, dark, z));
        // brow bar accent
        P.push(tubeG('acc_brow', [[s * 0.008, 0.0165, z + 0.001], [s * 0.030, 0.0185, z + 0.002], [s * 0.055, 0.0160, z + 0.001], [s * 0.060, 0.010, z + 0.001]], 0.0022, black, { ref: [0, 0, 1], steps: 4, sides: 8 }));
        // metal hinge + rivets
        P.push(cylG('acc_hinge', [s * 0.059, 0.008, z + 0.002], [s * 0.064, 0.008, z - 0.006], 0.0035, metal, 10));
        P.push(cylG('acc_rivet', [s * 0.057, 0.011, z + 0.006], [s * 0.057, 0.011, z + 0.003], 0.0021, metal, 10));
        P.push(cylG('acc_rivet', [s * 0.057, 0.004, z + 0.006], [s * 0.057, 0.004, z + 0.003], 0.0021, metal, 10));
        addTemple(P, s, 0.0029, black, 0.0, z);
    }
    // keyhole bridge: two short struts meeting in an arch
    P.push(tubeG('acc_bridge', [[-0.0075, 0.011, z + 0.001], [-0.004, 0.0145, z + 0.002], [0.0, 0.0155, z + 0.002], [0.004, 0.0145, z + 0.002], [0.0075, 0.011, z + 0.001]], 0.0030, black, { ref: [0, 0, 1], steps: 5, sides: 8 }));
    return finishJoin(P, 'Sunglasses');
}

// ---------------------------------------------------------------- headphones
function buildHeadphones() {
    const P = [];
    const black = mat('ACC_hp_black', [0.024, 0.025, 0.030], 0.10, 0.34);
    const pad = mat('ACC_hp_pad', [0.055, 0.055, 0.062], 0.0, 0.75);
    const metal = mat('ACC_hp_metal', [0.74, 0.76, 0.80], 1.0, 0.26);
    const brass = mat('ACC_hp_brass', [0.78, 0.57, 0.24], 1.0, 0.24);

    for (const s of [-1, 1]) {
        const cy = -0.028, cz = -0.070;
        // ear cushion: soft fat ring against the head
        P.push(torusG('acc_cushion', s * 0.097, cy, cz, 0.032, 0.011, pad, 32, 10, 'X'));
        // cup shell
        P.push(cylG('acc_cup', [s * 0.100, cy, cz], [s * 0.115, cy, cz], 0.038, black, 28));
        // outer cap + brass accent ring
        P.push(cylG('acc_cap', [s * 0.115, cy, cz], [s * 0.121, cy, cz], 0.026, black, 24));
        P.push(torusG('acc_ring', s * 0.118, cy, cz, 0.0255, 0.0028, brass, 28, 8, 'X'));
        P.push(cylG('acc_badge', [s * 0.121, cy, cz], [s * 0.124, cy, cz], 0.009, brass, 16));
        // yoke posts up to the headband
        P.push(cylG('acc_yoke1', [s * 0.101, cy + 0.032, cz + 0.002], [s * 0.101, cy + 0.054, cz + 0.006], 0.0050, metal, 12));
        P.push(cylG('acc_yoke2', [s * 0.101, cy + 0.054, cz + 0.006], [s * 0.102, cy + 0.072, cz + 0.010], 0.0042, metal, 12));
    }
    // padded headband arc (clear of the hair crown)
    const path = [
        [-0.102, 0.044, -0.056],
        [-0.090, 0.088, -0.048],
        [-0.060, 0.123, -0.042],
        [-0.020, 0.138, -0.040],
        [0.020, 0.138, -0.040],
        [0.060, 0.123, -0.042],
        [0.090, 0.088, -0.048],
        [0.102, 0.044, -0.056],
    ];
    P.push(tubeG('acc_band', path, 0.0105, black, { ref: [0, 0, 1], steps: 8, sides: 10 }));
    // inner pad strip slightly lower and narrower
    const padPath = path.map(p => [p[0] * 0.96, p[1] - 0.010, p[2]]);
    P.push(tubeG('acc_bandpad', padPath, 0.0075, pad, { ref: [0, 0, 1], steps: 8, sides: 8 }));
    // slider blocks where the band meets the yokes
    for (const s of [-1, 1]) {
        P.push(cylG('acc_slider', [s * 0.099, 0.050, -0.052], [s * 0.102, 0.078, -0.051], 0.0080, metal, 14));
    }
    return finishJoin(P, 'Headphones');
}

await ba.session.reset({});
let fn;
if (which === 'glasses') fn = buildGlasses;
else if (which === 'sunglasses') fn = buildSunglasses;
else if (which === 'headphones') fn = buildHeadphones;
else throw new Error('unknown accessory ' + which);

const ob = fn();
const out = await ba.export.glb({ path: `assets/accessories/${ob.name}.glb`, objects: [ob.name] });
return { name: ob.name, polys: ob.data.polygons.length, verts: ob.data.vertices.length, mats: ob.data.materials.length, out };
