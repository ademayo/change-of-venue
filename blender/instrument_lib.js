import bpy from 'bpy';
import { D, C, mat, assignMat, planarUV, cylinder, extrudeShape, mirrorOutline, joinObjects, bevel, setActive } from './lib.js';

export function texMat(name, colorHex, metallic, roughness, texFile = null) {
    const c = hexRgb(colorHex);
    return mat(name, c, metallic, roughness, texFile);
}

export function hexRgb(hex) {
    const s = hex.replace('#', '');
    return [parseInt(s.slice(0, 2), 16) / 255, parseInt(s.slice(2, 4), 16) / 255, parseInt(s.slice(4, 6), 16) / 255];
}

export function outlineBody(name, halfCtrl, thickness, matEdge, matTop, bevelDepth = 0.006, steps = 6) {
    const open = catmullOpen(halfCtrl, steps);
    const loop = mirrorOutline(open);
    const ob = extrudeShape(name, loop, thickness, matTop, bevelDepth, 4);
    const mesh = ob.data;
    mesh.materials.clear();
    mesh.materials.append(matEdge);
    mesh.materials.append(matTop);
    for (const p of mesh.polygons) p.material_index = p.normal.z > 0.35 ? 1 : 0;
    // UVs over outline bounds
    let x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
    for (const p of loop) { x0 = Math.min(x0, p[0]); x1 = Math.max(x1, p[0]); y0 = Math.min(y0, p[1]); y1 = Math.max(y1, p[1]); }
    planarUV(ob, x0, x1, y0, y1);
    ob['uvBounds'] = [x0, x1, y0, y1];
    return ob;
}

export function catmullOpen(ctrl, steps = 6) {
    const n = ctrl.length, out = [];
    const P = i => ctrl[Math.max(0, Math.min(n - 1, i))];
    for (let i = 0; i < n - 1; i++) {
        const p0 = P(i - 1), p1 = P(i), p2 = P(i + 1), p3 = P(i + 2);
        for (let s = 0; s < steps; s++) {
            const t = s / steps, t2 = t * t, t3 = t2 * t;
            const x = 0.5 * ((2 * p1[0]) + (-p0[0] + p2[0]) * t + (2 * p0[0] - 5 * p1[0] + 4 * p2[0] - p3[0]) * t2 + (-p0[0] + 3 * p1[0] - 3 * p2[0] + p3[0]) * t3);
            const y = 0.5 * ((2 * p1[1]) + (-p0[1] + p2[1]) * t + (2 * p0[1] - 5 * p1[1] + 4 * p2[1] - p3[1]) * t2 + (-p0[1] + 3 * p1[1] - 3 * p2[1] + p3[1]) * t3);
            out.push([x, y]);
        }
    }
    out.push(ctrl[n - 1].slice());
    return out;
}

export function catmullLoop(ctrl, steps = 6) {
    const n = ctrl.length, out = [];
    for (let i = 0; i < n; i++) {
        const p0 = ctrl[(i - 1 + n) % n], p1 = ctrl[i], p2 = ctrl[(i + 1) % n], p3 = ctrl[(i + 2) % n];
        for (let s = 0; s < steps; s++) {
            const t = s / steps, t2 = t * t, t3 = t2 * t;
            const x = 0.5 * ((2 * p1[0]) + (-p0[0] + p2[0]) * t + (2 * p0[0] - 5 * p1[0] + 4 * p2[0] - p3[0]) * t2 + (-p0[0] + 3 * p1[0] - 3 * p2[0] + p3[0]) * t3);
            const y = 0.5 * ((2 * p1[1]) + (-p0[1] + p2[1]) * t + (2 * p0[1] - 5 * p1[1] + 4 * p2[1] - p3[1]) * t2 + (-p0[1] + 3 * p1[1] - 3 * p2[1] + p3[1]) * t3);
            out.push([x, y]);
        }
    }
    return out;
}

export function flatShape(name, ctrl, thickness, material, bevelDepth = 0.002, steps = 6) {
    const loop = catmullLoop(ctrl, steps);
    return extrudeShape(name, loop, thickness, material, bevelDepth, 4);
}

export function disc(name, x, y, z, r, h, material, vertices = 20) {
    return cylinder(name, [x, y, z - h / 2], [x, y, z + h / 2], r, material, vertices, true);
}

export function boxAt(name, cx, cy, cz, sx, sy, sz, material, bevelW = 0.002, ry = 0) {
    // use primitive cube so rotation and bevel behave
    bpy.ops.mesh.primitive_cube_add({ size: 1, location: [cx, cy, cz] });
    const ob = C.active_object;
    ob.name = name;
    ob.scale = [sx, sy, sz];
    if (ry) ob.rotation_euler = [0, 0, ry];
    bpy.ops.object.transform_apply({ location: false, rotation: false, scale: true });
    assignMat(ob, material);
    if (bevelW > 0) bevel(ob, bevelW, 2);
    return ob;
}

export function fretPositions(nutY, scaleLen, count) {
    const out = [];
    for (let n = 1; n <= count; n++) out.push({ n, y: nutY - scaleLen * (1 - Math.pow(2, -n / 12)) });
    return out;
}

export function neckTaperW(y, yBody, yNut, wBody, wNut) {
    const t = Math.max(0, Math.min(1, (y - yBody) / (yNut - yBody)));
    return wBody + (wNut - wBody) * t;
}

// Tapered neck plank / fretboard from yA (body side) to yB (nut side), centered x=0.
export function taperedPlank(name, yA, yB, wA, wB, zBottom, zTop, material, bevelW = 0.002) {
    const hz = (zTop - zBottom) / 2, cz = (zTop + zBottom) / 2;
    const hwA = wA / 2, hwB = wB / 2;
    const v = [
        [-hwA, yA, zBottom], [hwA, yA, zBottom], [hwB, yB, zBottom], [-hwB, yB, zBottom],
        [-hwA, yA, zTop], [hwA, yA, zTop], [hwB, yB, zTop], [-hwB, yB, zTop],
    ];
    const f = [[0, 3, 2, 1], [4, 5, 6, 7], [0, 1, 5, 4], [1, 2, 6, 5], [2, 3, 7, 6], [3, 0, 4, 7]];
    const mesh = D.meshes.new(name);
    mesh.from_pydata(v, [], f);
    mesh.update();
    const ob = D.objects.new(name, mesh);
    C.scene.collection.objects.link(ob);
    assignMat(ob, material);
    planarUV(ob, -Math.max(hwA, hwB), Math.max(hwA, hwB), yA, yB);
    if (bevelW > 0) bevel(ob, bevelW, 2);
    return ob;
}

export function headstockSlab(name, pts, thickness, zCenter, material, bevelDepth = 0.003, sharp = false) {
    const loop = sharp ? pts : catmullLoop(pts, 5);
    const ob = extrudeShape(name, loop, thickness, material, bevelDepth, 4);
    ob.location[2] = zCenter;
    setActive(ob);
    bpy.ops.object.transform_apply({ location: true, rotation: false, scale: false });
    planarUV(ob, -0.15, 0.15, 0.45, 1.0);
    return ob;
}

// Revolved cymbal with thickness: profile list of [radius, zTop] from center to rim.
export function cymbal(name, cx, cy, cz, radius, material, bell = 0.022) {
    const prof = [
        [0.0, bell], [0.022, bell], [0.034, bell * 0.85], [0.052, 0.006], [radius * 0.55, 0.0], [radius * 0.9, -0.004], [radius, -0.012],
    ];
    const thick = 0.0035;
    const segs = 40;
    const verts = [], faces = [];
    const rings = prof.length;
    // top surface
    for (let i = 0; i < rings; i++) {
        const [r, z] = prof[i];
        for (let s = 0; s < segs; s++) {
            const a = s / segs * Math.PI * 2;
            verts.push([r * Math.cos(a), r * Math.sin(a), z]);
        }
    }
    // bottom surface
    for (let i = 0; i < rings; i++) {
        const [r, z] = prof[i];
        for (let s = 0; s < segs; s++) {
            const a = s / segs * Math.PI * 2;
            verts.push([r * Math.cos(a), r * Math.sin(a), z - thick]);
        }
    }
    const idx = (surf, i, s) => surf * rings * segs + i * segs + (s % segs);
    for (let i = 0; i < rings - 1; i++) {
        for (let s = 0; s < segs; s++) {
            faces.push([idx(0, i, s), idx(0, i, s + 1), idx(0, i + 1, s + 1), idx(0, i + 1, s)]);
            faces.push([idx(1, i, s), idx(1, i + 1, s), idx(1, i + 1, s + 1), idx(1, i, s + 1)]);
        }
    }
    // rim
    for (let s = 0; s < segs; s++) {
        faces.push([idx(0, rings - 1, s), idx(1, rings - 1, s), idx(1, rings - 1, s + 1), idx(0, rings - 1, s + 1)]);
    }
    const mesh = D.meshes.new(name);
    mesh.from_pydata(verts, [], faces);
    mesh.update();
    const ob = D.objects.new(name, mesh);
    C.scene.collection.objects.link(ob);
    assignMat(ob, material);
    for (const p of ob.data.polygons) p.use_smooth = true;
    ob.location = [cx, cy, cz];
    return ob;
}

export function finishJoin(objs, name) {
    const ob = joinObjects(objs, name);
    setActive(ob);
    bpy.ops.object.transform_apply({ location: true, rotation: true, scale: true });
    ob.location = [0, 0, 0];
    ob.rotation_euler = [0, 0, 0];
    ob.scale = [1, 1, 1];
    return ob;
}

// Full asymmetric body outline (closed control loop, Catmull-smoothed).
export function outlineLoop(name, ctrl, thickness, matEdge, matTop, bevelDepth = 0.007, steps = 5, sharp = false) {
    const loop = sharp ? ctrl.map(p => p.slice()) : catmullLoop(ctrl, steps);
    const ob = extrudeShape(name, loop, thickness, matTop, bevelDepth, 4);
    const mesh = ob.data;
    mesh.materials.clear();
    mesh.materials.append(matEdge);
    mesh.materials.append(matTop);
    for (const p of mesh.polygons) p.material_index = p.normal.z > 0.35 ? 1 : 0;
    let x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
    for (const p of loop) { x0 = Math.min(x0, p[0]); x1 = Math.max(x1, p[0]); y0 = Math.min(y0, p[1]); y1 = Math.max(y1, p[1]); }
    planarUV(ob, x0, x1, y0, y1);
    return ob;
}
