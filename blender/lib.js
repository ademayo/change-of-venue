import bpy from 'bpy';
import { Vector, Matrix, Euler } from 'mathutils';

export const D = bpy.data;
export const C = bpy.context;

export const TEX = '/home/gus/Projects/Code/change-of-venue/assets/instruments/textures/';

export function mat(name, color, metallic = 0, roughness = 0.5, texFile = null, colorMul = [1, 1, 1]) {
    const m = D.materials.get(name) || D.materials.new(name);
    m.use_nodes = true;
    const nt = m.node_tree;
    for (const n of Array.from(nt.nodes)) if (!['ShaderNodeOutputMaterial', 'ShaderNodeBsdfPrincipled'].includes(n.bl_idname)) nt.nodes.remove(n);
    const bsdf = nt.nodes.find(n => n.bl_idname === 'ShaderNodeBsdfPrincipled');
    bsdf.inputs.get('Base Color').default_value = [color[0], color[1], color[2], 1];
    bsdf.inputs.get('Metallic').default_value = metallic;
    bsdf.inputs.get('Roughness').default_value = roughness;
    if (texFile) {
        const img = D.images.get(texFile) || D.images.load(TEX + texFile);
        const tex = nt.nodes.new('ShaderNodeTexImage');
        tex.image = img;
        tex.interpolation = 'Linear';
        tex.extension = 'REPEAT';
        nt.links.new(tex.outputs.get('Color'), bsdf.inputs.get('Base Color'));
    }
    return m;
}

export function setActive(ob) {
    for (const o of Array.from(C.selected_objects)) o.select_set(false);
    ob.select_set(true);
    C.view_layer.objects.active = ob;
}

export function applyMods(ob) {
    setActive(ob);
    for (const md of Array.from(ob.modifiers)) {
        try { bpy.ops.object.modifier_apply({ modifier: md.name }); } catch (e) {}
    }
}

export function shadeSmooth(ob) {
    for (const p of ob.data.polygons) p.use_smooth = true;
}

export function bevel(ob, width, segments = 3) {
    const md = ob.modifiers.new('Bevel', 'BEVEL');
    md.width = width;
    md.segments = segments;
    md.limit_method = 'ANGLE';
    md.angle_limit = 0.5;
    ob.modifiers.new('WN', 'WEIGHTED_NORMAL');
    applyMods(ob);
    return ob;
}

export function assignMat(ob, material) {
    ob.data.materials.clear();
    ob.data.materials.append(material);
}

export function box(name, x, y, z, sx, sy, sz, material, bevelW = 0, segs = 2, smooth = false) {
    const mesh = D.meshes.new(name);
    const hx = sx / 2, hy = sy / 2, hz = sz / 2;
    const v = [
        [-hx, -hy, -hz], [hx, -hy, -hz], [hx, hy, -hz], [-hx, hy, -hz],
        [-hx, -hy, hz], [hx, -hy, hz], [hx, hy, hz], [-hx, hy, hz],
    ];
    const f = [
        [0, 3, 2, 1], [4, 5, 6, 7], [0, 1, 5, 4],
        [1, 2, 6, 5], [2, 3, 7, 6], [3, 0, 4, 7],
    ];
    mesh.from_pydata(v, [], f);
    mesh.update();
    const ob = D.objects.new(name, mesh);
    C.scene.collection.objects.link(ob);
    ob.location = [x, y, z];
    assignMat(ob, material);
    if (bevelW > 0) bevel(ob, bevelW, segs);
    if (smooth) shadeSmooth(ob);
    return ob;
}

// Box in local canonical coordinates then transformed by matrix M (4x4) if given.
export function addMesh(name, verts, faces, material, smooth = false) {
    const mesh = D.meshes.new(name);
    mesh.from_pydata(verts, [], faces);
    mesh.update();
    const ob = D.objects.new(name, mesh);
    C.scene.collection.objects.link(ob);
    if (material) assignMat(ob, material);
    if (smooth) shadeSmooth(ob);
    return ob;
}

export function planarUV(ob, x0, x1, y0, y1, swap = false) {
    const mesh = ob.data;
    let uv = mesh.uv_layers.get('UVMap') || mesh.uv_layers.new({ name: 'UVMap' });
    for (const poly of mesh.polygons) {
        for (let i = 0; i < poly.loop_total; i++) {
            const li = poly.loop_start + i;
            const vi = mesh.loops[li].vertex_index;
            const co = mesh.vertices[vi].co;
            let u = (co.x - x0) / (x1 - x0);
            let v = (co.y - y0) / (y1 - y0);
            if (swap) [u, v] = [v, u];
            uv.data[li].uv = [u, v];
        }
    }
    return ob;
}

export function uvSphere(name, x, y, z, rx, ry, rz, material, segs = 20, rings = 12) {
    bpy.ops.mesh.primitive_uv_sphere_add({ segments: segs, ring_count: rings, radius: 1.0, location: [x, y, z] });
    const ob = C.active_object;
    ob.name = name;
    ob.scale = [rx, ry, rz];
    bpy.ops.object.transform_apply({ location: false, rotation: false, scale: true });
    assignMat(ob, material);
    shadeSmooth(ob);
    return ob;
}

export function cylinder(name, p1, p2, r, material, vertices = 16, smooth = true, r2 = null) {
    const a = new Vector(p1), b = new Vector(p2);
    const d = b.sub(a);
    const len = d.length;
    if (len < 1e-9) return null;
    if (r2 === null || Math.abs(r2 - r) < 1e-9) {
        bpy.ops.mesh.primitive_cylinder_add({ vertices, radius: r, depth: len, location: [0, 0, 0] });
    } else {
        bpy.ops.mesh.primitive_cone_add({ vertices, radius1: r, radius2: r2, depth: len, location: [0, 0, 0] });
    }
    const ob = C.active_object;
    ob.name = name;
    const mid = a.add(b).mul(0.5);
    ob.location = mid;
    ob.rotation_euler = d.to_track_quat('Z', 'Y').to_euler();
    bpy.ops.object.transform_apply({ location: false, rotation: false, scale: true });
    assignMat(ob, material);
    if (smooth) shadeSmooth(ob);
    else for (const p of ob.data.polygons) p.use_smooth = false;
    return ob;
}

export function torus(name, x, y, z, radius, tube, material, majorSegs = 32, minorSegs = 10, axis = 'Z') {
    // Build torus directly in XY plane then transform.
    const verts = [], faces = [];
    for (let i = 0; i < majorSegs; i++) {
        const a = i / majorSegs * Math.PI * 2;
        const ca = Math.cos(a), sa = Math.sin(a);
        for (let j = 0; j < minorSegs; j++) {
            const b = j / minorSegs * Math.PI * 2;
            const rr = radius + tube * Math.cos(b);
            verts.push([rr * ca, rr * sa, tube * Math.sin(b)]);
        }
    }
    for (let i = 0; i < majorSegs; i++) {
        for (let j = 0; j < minorSegs; j++) {
            const i2 = (i + 1) % majorSegs, j2 = (j + 1) % minorSegs;
            faces.push([i * minorSegs + j, i2 * minorSegs + j, i2 * minorSegs + j2, i * minorSegs + j2]);
        }
    }
    const ob = addMesh(name, verts, faces, material, true);
    if (axis === 'X') ob.rotation_euler = [0, Math.PI / 2, 0];
    else if (axis === 'Y') ob.rotation_euler = [Math.PI / 2, 0, 0];
    ob.location = [x, y, z];
    setActive(ob);
    bpy.ops.object.transform_apply({ location: false, rotation: false, scale: true });
    return ob;
}

// Extruded 2D outline in XY plane, centered on z, with bevel depth.
export function extrudeShape(name, pts, thickness, material, bevelDepth = 0.0, resU = 4, bevelRes = 2) {
    const cu = D.curves.new(name, 'CURVE');
    cu.dimensions = '2D';
    cu.fill_mode = 'BOTH';
    cu.extrude = Math.max(0, thickness / 2 - bevelDepth);
    cu.bevel_depth = bevelDepth;
    cu.bevel_resolution = bevelRes;
    cu.resolution_u = resU;
    const sp = cu.splines.new('POLY');
    sp.points.add(pts.length - 1);
    for (let i = 0; i < pts.length; i++) sp.points[i].co = [pts[i][0], pts[i][1], 0, 1];
    sp.use_cyclic_u = true;
    const ob = D.objects.new(name, cu);
    C.scene.collection.objects.link(ob);
    setActive(ob);
    bpy.ops.object.convert({ target: 'MESH' });
    const mob = C.active_object;
    mob.name = name;
    assignMat(mob, material);
    return mob;
}

export function catmullClosed(ctrl, steps = 8) {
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

export function mirrorOutline(half) {
    // half is ordered from bottom center up the +x side to top center. Mirror gives closed loop.
    const out = half.slice();
    for (let i = half.length - 2; i >= 1; i--) out.push([-half[i][0], half[i][1]]);
    return out;
}

export function transformObject(ob, M) {
    ob.matrix_world = M.matmul(ob.matrix_world);
    setActive(ob);
    bpy.ops.object.transform_apply({ location: false, rotation: false, scale: true });
    return ob;
}

export function joinObjects(objs, name) {
    const filtered = objs.filter(o => o != null);
    setActive(filtered[0]);
    for (const o of filtered) o.select_set(true);
    C.view_layer.objects.active = filtered[0];
    if (filtered.length > 1) bpy.ops.object.join();
    const ob = C.active_object;
    ob.name = name;
    return ob;
}

export function finalize(ob, M) {
    if (M) {
        ob.matrix_world = M.matmul(ob.matrix_world);
    }
    setActive(ob);
    bpy.ops.object.transform_apply({ location: true, rotation: true, scale: true });
    ob.location = [0, 0, 0];
    ob.rotation_euler = [0, 0, 0];
    ob.scale = [1, 1, 1];
    return ob;
}

export function placement(angleDeg, P, tiltDeg = 0) {
    // Canonical Y -> neck direction in character space (left +X, up +Z)
    // Canonical Z -> top normal (forward -Y, tilted up by tiltDeg)
    const a = angleDeg * Math.PI / 180, t = tiltDeg * Math.PI / 180;
    const u = new Vector([Math.cos(a), 0, Math.sin(a)]);
    const n = new Vector([0, -Math.cos(t), Math.sin(t)]);
    const v = u.cross(n);
    const M = Matrix.Identity(4);
    M[0][0] = v.x; M[1][0] = v.y; M[2][0] = v.z;
    M[0][1] = u.x; M[1][1] = u.y; M[2][1] = u.z;
    M[0][2] = n.x; M[1][2] = n.y; M[2][2] = n.z;
    M[0][3] = P[0]; M[1][3] = P[1]; M[2][3] = P[2];
    return M;
}
