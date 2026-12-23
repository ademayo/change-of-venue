import bpy from 'bpy';
import { D, C, mat, box, cylinder, torus, uvSphere, addMesh, assignMat, setActive, joinObjects } from './lib.js';

const REF = 2.5;
const WALL_Y = 1.85;
const TEXDIR = '/home/gus/Projects/Code/change-of-venue/assets/venues/textures/';

function glow(name, color, strength = 2.0, metallic = 0.0, roughness = 0.4) {
    const m = mat(name, color, metallic, roughness);
    const bsdf = m.node_tree.nodes.find(n => n.bl_idname === 'ShaderNodeBsdfPrincipled');
    const ec = bsdf.inputs.get('Emission Color') || bsdf.inputs.get('Emission');
    if (ec) ec.default_value = [color[0], color[1], color[2], 1];
    const es = bsdf.inputs.get('Emission Strength');
    if (es) es.default_value = strength;
    return m;
}

function texMat(name, file, rough = 0.8, metal = 0.0) {
    const m = mat(name, [0.5, 0.5, 0.5], metal, rough);
    const nt = m.node_tree;
    const bsdf = nt.nodes.find(n => n.bl_idname === 'ShaderNodeBsdfPrincipled');
    const img = D.images.get(file) || D.images.load(TEXDIR + file);
    const tex = nt.nodes.new('ShaderNodeTexImage');
    tex.image = img;
    tex.interpolation = 'Linear';
    tex.extension = 'REPEAT';
    nt.links.new(tex.outputs.get('Color'), bsdf.inputs.get('Base Color'));
    return m;
}

function ledMat(name, strength = 2.2, file = 'vb_led_content.png') {
    const m = mat(name, [0.5, 0.5, 0.5], 0, 0.3);
    const nt = m.node_tree;
    const bsdf = nt.nodes.find(n => n.bl_idname === 'ShaderNodeBsdfPrincipled');
    const img = D.images.get(file) || D.images.load(TEXDIR + file);
    const tex = nt.nodes.new('ShaderNodeTexImage');
    tex.image = img;
    tex.interpolation = 'Linear';
    tex.extension = 'EXTEND';
    nt.links.new(tex.outputs.get('Color'), bsdf.inputs.get('Base Color'));
    const ec = bsdf.inputs.get('Emission Color') || bsdf.inputs.get('Emission');
    if (ec) nt.links.new(tex.outputs.get('Color'), ec);
    const es = bsdf.inputs.get('Emission Strength');
    if (es) es.default_value = strength;
    return m;
}

function doubleSided(m) {
    try { m.use_backface_culling = false; } catch (e) {}
    return m;
}

function assignUV(ob, uvs) {
    const me = ob.data;
    const uv = me.uv_layers.get('UVMap') || me.uv_layers.new({ name: 'UVMap' });
    for (const poly of me.polygons) {
        for (let li = poly.loop_start; li < poly.loop_start + poly.loop_total; li++) {
            const p = uvs[me.loops[li].vertex_index];
            uv.data[li].uv = [p[0], p[1]];
        }
    }
}

function boxUV(ob, scale = 1.0) {
    const me = ob.data;
    const uv = me.uv_layers.get('UVMap') || me.uv_layers.new({ name: 'UVMap' });
    for (const poly of me.polygons) {
        const n = poly.normal;
        const ax = Math.abs(n.x), ay = Math.abs(n.y), az = Math.abs(n.z);
        for (let li = poly.loop_start; li < poly.loop_start + poly.loop_total; li++) {
            const co = me.vertices[me.loops[li].vertex_index].co;
            let u, v;
            if (az >= ax && az >= ay) { u = co.x; v = co.y; }
            else if (ax >= ay) { u = co.y; v = co.z; }
            else { u = co.x; v = co.z; }
            uv.data[li].uv = [u * scale, v * scale];
        }
    }
    return ob;
}

function screenUV(ob, w, h) {
    const me = ob.data;
    const uv = me.uv_layers.get('UVMap') || me.uv_layers.new({ name: 'UVMap' });
    for (const poly of me.polygons) {
        const n = poly.normal;
        for (let li = poly.loop_start; li < poly.loop_start + poly.loop_total; li++) {
            const co = me.vertices[me.loops[li].vertex_index].co;
            const u = (n.y < 0 ? co.x : -co.x) / w + 0.5;
            const v = co.z / h + 0.5;
            uv.data[li].uv = [u, v];
        }
    }
    return ob;
}

function tbox(name, x, y, z, sx, sy, sz, material, bevelW = 0.0, uvScale = 1.0, segs = 2) {
    const ob = box(name, x, y, z, sx, sy, sz, material, bevelW, segs);
    boxUV(ob, uvScale);
    return ob;
}

function tube(name, a, b, r, material, verts = 6) {
    return cylinder(name, a, b, r, material, verts, true);
}

function coneFront(p, name, x, y, z, r, depth, material, ringMat, ringR) {
    p.push(cylinder(name, [x, y, z], [x, y - depth, z], r, material, 20, true));
    if (ringMat) p.push(torus(name + '_ring', x, y - depth - 0.004, z, ringR, 0.016, ringMat, 24, 6, 'Y'));
    p.push(uvSphere(name + '_cap', x, y - depth - 0.004, z, r * 0.32, 0.02, r * 0.32, ringMat || material, 12, 6));
}

function gridMesh(name, nx, nz, fn, material, uvFn = null, bothSides = false) {
    const verts = [], faces = [], uvs = [];
    for (let iz = 0; iz <= nz; iz++) {
        for (let ix = 0; ix <= nx; ix++) {
            const u = ix / nx, v = iz / nz;
            verts.push(fn(u, v));
            uvs.push(uvFn ? uvFn(u, v) : [u, v]);
        }
    }
    for (let iz = 0; iz < nz; iz++) {
        for (let ix = 0; ix < nx; ix++) {
            const a = iz * (nx + 1) + ix, b = a + 1, c = a + nx + 1, d = c + 1;
            faces.push([a, b, d, c]);
            if (bothSides) faces.push([c, d, b, a]);
        }
    }
    const ob = addMesh(name, verts, faces, material, true);
    assignUV(ob, uvs);
    return ob;
}

function boxTruss(p, prefix, x1, x2, y, z, halfY = 0.11, halfZ = 0.11, bay = 0.32, r = 0.02) {
    // four chords along X with zig-zag lacing on front/back and top/bottom faces
    const corners = [[-halfY, -halfZ], [halfY, -halfZ], [halfY, halfZ], [-halfY, halfZ]];
    for (const [dy, dz] of corners) p.push(tube(`${prefix}_chord`, [x1, y + dy, z + dz], [x2, y + dy, z + dz], r, p.trussMat, 8));
    const bays = Math.max(1, Math.round((x2 - x1) / bay));
    for (let i = 0; i <= bays; i++) {
        const xa = x1 + (x2 - x1) * i / bays;
        const xb = i < bays ? x1 + (x2 - x1) * (i + 1) / bays : xa;
        // end frames
        p.push(tube(`${prefix}_frame`, [xa, y - halfY, z - halfZ], [xa, y - halfY, z + halfZ], r * 0.8, p.trussMat, 6));
        p.push(tube(`${prefix}_frame`, [xa, y + halfY, z - halfZ], [xa, y + halfY, z + halfZ], r * 0.8, p.trussMat, 6));
        if (i === bays) break;
        const s = i % 2 === 0 ? 1 : -1;
        p.push(tube(`${prefix}_laceF`, [xa, y - halfY, z + s * halfZ], [xb, y - halfY, z - s * halfZ], r * 0.55, p.trussMat, 6));
        p.push(tube(`${prefix}_laceB`, [xa, y + halfY, z + s * halfZ], [xb, y + halfY, z - s * halfZ], r * 0.55, p.trussMat, 6));
        p.push(tube(`${prefix}_laceT`, [xa, y - s * halfY, z + halfZ], [xb, y + s * halfY, z + halfZ], r * 0.55, p.trussMat, 6));
        p.push(tube(`${prefix}_laceD`, [xa, y - halfY, z - halfZ], [xb, y + halfY, z - halfZ], r * 0.55, p.trussMat, 6));
    }
}

function verticalTruss(p, prefix, x, y, z0, z1, half = 0.09, bay = 0.3, r = 0.018) {
    const corners = [[-half, -half], [half, -half], [half, half], [-half, half]];
    for (const [dx, dy] of corners) p.push(tube(`${prefix}_chord`, [x + dx, y + dy, z0], [x + dx, y + dy, z1], r, p.trussMat, 8));
    const bays = Math.max(1, Math.round((z1 - z0) / bay));
    for (let i = 0; i <= bays; i++) {
        const za = z0 + (z1 - z0) * i / bays;
        const zb = i < bays ? z0 + (z1 - z0) * (i + 1) / bays : za;
        p.push(tube(`${prefix}_frame`, [x - half, y - half, za], [x + half, y - half, za], r * 0.75, p.trussMat, 6));
        if (i === bays) break;
        const s = i % 2 === 0 ? 1 : -1;
        p.push(tube(`${prefix}_laceF`, [x - s * half, y - half, za], [x + s * half, y - half, zb], r * 0.55, p.trussMat, 6));
        p.push(tube(`${prefix}_laceS`, [x + half, y - s * half, za], [x + half, y + s * half, zb], r * 0.55, p.trussMat, 6));
    }
    p.push(tbox(`${prefix}_base`, x, y, z0 + 0.02, half * 4.2, half * 4.2, 0.05, p.trussMat, 0.01));
}

function neonText(name, text, x, y, z, size, material, extrude = 0.012) {
    const cu = D.curves.new(name, 'FONT');
    cu.body = text;
    cu.size = size;
    cu.extrude = extrude;
    cu.align_x = 'CENTER';
    cu.align_y = 'CENTER';
    const ob = D.objects.new(name, cu);
    C.scene.collection.objects.link(ob);
    ob.location = [x, y, z];
    ob.rotation_euler = [Math.PI / 2, 0, 0];
    setActive(ob);
    bpy.ops.object.convert({ target: 'MESH' });
    const mob = C.active_object;
    mob.name = name;
    assignMat(mob, material);
    return mob;
}

// ---- 0 dive bar ------------------------------------------------------------

function buildDiveBar() {
    const wood = texMat('VB_wood_planks', 'vb_wood_planks.png', 0.78, 0.0);
    const woodDark = mat('VB_wood_dark', [0.075, 0.045, 0.026], 0, 0.86);
    const woodTop = texMat('VB_wood_top', 'vb_wood_planks.png', 0.55, 0.0);
    const brass = mat('VB_brass', [0.62, 0.47, 0.2], 0.88, 0.36);
    const stool = mat('VB_stool', [0.3, 0.07, 0.07], 0, 0.75);
    const dark = mat('VB_dark', [0.05, 0.048, 0.045], 0.1, 0.7);
    const glassMats = [
        mat('VB_glass_green', [0.045, 0.15, 0.065], 0.05, 0.1),
        mat('VB_glass_amber', [0.32, 0.15, 0.045], 0.05, 0.1),
        mat('VB_glass_brown', [0.11, 0.052, 0.028], 0.05, 0.1),
        mat('VB_glass_clear', [0.32, 0.38, 0.35], 0.05, 0.08),
        mat('VB_glass_red', [0.2, 0.04, 0.045], 0.05, 0.1),
    ];
    const labelMats = [
        mat('VB_label_cream', [0.62, 0.55, 0.4], 0, 0.8),
        mat('VB_label_red', [0.48, 0.12, 0.1], 0, 0.8),
        mat('VB_label_dark', [0.14, 0.11, 0.08], 0, 0.8),
    ];
    const warmBulb = glow('VB_bulb', [1.0, 0.72, 0.38], 2.4);
    const neonRed = glow('VB_neon', [1.0, 0.24, 0.16], 4.0);
    const warmGlow = glow('VB_juke_glow', [1.0, 0.55, 0.2], 1.1);
    const chrome = mat('VB_chrome', [0.55, 0.56, 0.58], 0.9, 0.28);

    const core = [];
    const left = [];
    const right = [];
    const top = [];

    // Back bar: full-height shelf unit (top ~2.42 m), real-scale counter at 1.07 m
    const bx = -1.72;
    const by = 1.42;
    left.push(tbox('vb_counter', bx, by, 0.52, 1.9, 0.44, 1.04, wood, 0.02, 1.4));
    left.push(tbox('vb_counter_top', bx, by - 0.02, 1.075, 2.02, 0.56, 0.07, woodTop, 0.015, 1.1));
    left.push(tbox('vb_counter_nose', bx, by - 0.305, 1.02, 1.9, 0.05, 0.07, woodDark, 0.01, 1.0));
    left.push(tube('vb_foot_rail', [bx - 1.0, by - 0.38, 0.24], [bx + 1.0, by - 0.38, 0.24], 0.024, brass, 10));
    for (const sx of [-0.98, -0.33, 0.33, 0.98]) left.push(tube('vb_foot_post', [bx + sx, by - 0.24, 0.24], [bx + sx, by - 0.24, 0.42], 0.014, brass, 8));
    // vertical plank trim strips on the counter front
    for (let i = 0; i < 6; i++) {
        const x = bx - 0.85 + i * 0.34;
        left.push(tbox(`vb_counter_stile_${i}`, x, by - 0.235, 0.52, 0.055, 0.03, 0.92, woodDark, 0.008, 1.0));
    }
    // back bar unit 2.45 m tall
    left.push(tbox('vb_back', bx, WALL_Y - 0.15, 1.83, 1.96, 0.24, 1.26, woodDark, 0.02, 1.2));
    left.push(tbox('vb_back_crown', bx, WALL_Y - 0.2, 2.48, 2.06, 0.34, 0.09, woodTop, 0.02, 1.2));
    left.push(tbox('vb_shelf_lo', bx, WALL_Y - 0.33, 1.47, 1.88, 0.34, 0.045, woodTop, 0.006, 1.2));
    left.push(tbox('vb_shelf_mid', bx, WALL_Y - 0.33, 1.9, 1.88, 0.34, 0.045, woodTop, 0.006, 1.2));
    left.push(tbox('vb_shelf_hi', bx, WALL_Y - 0.33, 2.26, 1.88, 0.34, 0.04, woodTop, 0.006, 1.2));
    left.push(tbox('vb_mirror', bx, WALL_Y - 0.085, 1.85, 1.76, 0.02, 1.05, mat('VB_mirror', [0.16, 0.2, 0.21], 0.95, 0.12), 0.0, 1.0));
    // side pilasters on back bar
    for (const sx of [-1.0, 1.0]) left.push(tbox('vb_back_side', bx + sx, WALL_Y - 0.26, 1.83, 0.1, 0.16, 1.26, woodTop, 0.012, 1.3));

    // proper bottles: body, shoulder, neck, cap, label band, varied heights/colours
    const putBottle = (name, x, zShelf, idx, hMul) => {
        const gm = glassMats[idx % glassMats.length];
        const lm = labelMats[idx % labelMats.length];
        const bodyH = 0.17 * hMul;
        left.push(cylinder(`${name}_body`, [x, WALL_Y - 0.34, zShelf], [x, WALL_Y - 0.34, zShelf + bodyH], 0.04, gm, 12, true));
        left.push(cylinder(`${name}_sh`, [x, WALL_Y - 0.34, zShelf + bodyH], [x, WALL_Y - 0.34, zShelf + bodyH + 0.055], 0.04, gm, 12, true, 0.015));
        left.push(cylinder(`${name}_neck`, [x, WALL_Y - 0.34, zShelf + bodyH + 0.055], [x, WALL_Y - 0.34, zShelf + bodyH + 0.125], 0.015, gm, 10, true));
        left.push(cylinder(`${name}_cap`, [x, WALL_Y - 0.34, zShelf + bodyH + 0.125], [x, WALL_Y - 0.34, zShelf + bodyH + 0.148], 0.018, brass, 10, true));
        left.push(cylinder(`${name}_label`, [x, WALL_Y - 0.34, zShelf + bodyH * 0.3], [x, WALL_Y - 0.34, zShelf + bodyH * 0.72], 0.0415, lm, 12, true));
    };
    const shelfZ = [1.495, 1.925, 2.283];
    const counts = [6, 5, 4];
    for (let s = 0; s < 3; s++) {
        const count = counts[s];
        for (let i = 0; i < count; i++) {
            const x = bx - 0.72 + (i + 0.5) * (1.44 / count) + ((i * 37) % 5 - 2) * 0.01;
            putBottle(`vb_bottle_${s}_${i}`, x, shelfZ[s], s * 3 + i, 0.9 + ((i * 7 + s * 3) % 5) * 0.045);
        }
    }

    // tap tower + counter clutter
    left.push(cylinder('vb_tap_base', [bx + 0.5, by - 0.1, 1.11], [bx + 0.5, by - 0.1, 1.24], 0.032, brass, 12, true));
    left.push(tube('vb_tap1', [bx + 0.5, by - 0.1, 1.24], [bx + 0.5, by - 0.18, 1.42], 0.02, brass, 10));
    left.push(tbox('vb_tap_handle', bx + 0.5, by - 0.2, 1.52, 0.04, 0.045, 0.16, woodDark, 0.01));
    left.push(tube('vb_tap2', [bx + 0.63, by - 0.1, 1.24], [bx + 0.63, by - 0.17, 1.4], 0.018, brass, 10));
    left.push(tbox('vb_tap_handle2', bx + 0.63, by - 0.19, 1.49, 0.036, 0.04, 0.14, woodDark, 0.01));
    const glassy = mat('VB_glass_ware', [0.5, 0.58, 0.56], 0.05, 0.06);
    for (const [gx, gz] of [[-0.65, 1.11], [-0.52, 1.11], [0.12, 1.11]]) {
        left.push(cylinder('vb_glass', [bx + gx, by - 0.12, gz], [bx + gx, by - 0.12, gz + 0.14], 0.04, glassy, 12, true));
    }
    left.push(cylinder('vb_tipjar', [bx + 0.82, by - 0.13, 1.11], [bx + 0.82, by - 0.13, 1.27], 0.055, glassy, 12, true));
    left.push(cylinder('vb_tipjar_coins', [bx + 0.82, by - 0.13, 1.115], [bx + 0.82, by - 0.13, 1.17], 0.047, brass, 12, true));

    // bar stools: seats 0.79 m, floor contact, clearly in front of counter
    for (const sx of [-0.5, 0.5]) {
        const sxp = bx + sx;
        const sy = 0.86;
        left.push(cylinder('vb_stool_seat', [sxp, sy, 0.76], [sxp, sy, 0.84], 0.165, stool, 18, true));
        left.push(cylinder('vb_stool_post', [sxp, sy, 0.03], [sxp, sy, 0.76], 0.027, brass, 10, true));
        left.push(cylinder('vb_stool_base', [sxp, sy, 0.02], [sxp, sy, 0.05], 0.19, dark, 16, true));
        left.push(torus('vb_stool_ring', sxp, sy, 0.3, 0.135, 0.013, brass, 20, 6, 'Z'));
    }

    // Jukebox: 1.48 m tall, .74 wide, dark wood + chrome + warm glow
    const jx = 2.12;
    const jy = 1.28;
    right.push(tbox('vb_juke_body', jx, jy, 0.58, 0.74, 0.46, 1.02, woodDark, 0.05, 1.2));
    right.push(cylinder('vb_juke_arch', [jx, jy - 0.23, 1.09], [jx, jy + 0.23, 1.09], 0.37, woodDark, 24, true));
    right.push(tbox('vb_juke_face', jx, jy - 0.245, 0.74, 0.54, 0.03, 0.62, mat('VB_juke_dark', [0.06, 0.05, 0.055], 0.3, 0.45), 0.02));
    right.push(tbox('vb_juke_arch_glow', jx, jy - 0.25, 1.09, 0.44, 0.03, 0.1, warmGlow, 0.03));
    right.push(tbox('vb_juke_strip_l', jx - 0.25, jy - 0.265, 0.76, 0.025, 0.02, 0.52, warmGlow, 0.008));
    right.push(tbox('vb_juke_strip_r', jx + 0.25, jy - 0.265, 0.76, 0.025, 0.02, 0.52, warmGlow, 0.008));
    for (const sx of [-0.14, 0.14]) coneFront(right, 'vb_juke_spk', jx + sx, jy - 0.265, 0.48, 0.105, 0.02, dark, chrome, 0.108);
    right.push(tbox('vb_juke_title', jx, jy - 0.265, 1.02, 0.42, 0.02, 0.12, glow('VB_juke_title', [1.0, 0.78, 0.35], 1.6), 0.01));
    right.push(tbox('vb_juke_chrome_top', jx, jy - 0.26, 1.34, 0.5, 0.05, 0.04, chrome, 0.01));
    right.push(tbox('vb_juke_foot', jx, jy, 0.04, 0.66, 0.4, 0.08, dark, 0.02));

    // dartboard with radial wire spider on a wood surround
    const dx = 1.32;
    const dz = 1.72;
    right.push(tbox('vb_dart_surround', dx, WALL_Y - 0.11, dz, 0.64, 0.05, 0.64, woodDark, 0.015, 1.4));
    right.push(cylinder('vb_dart_board', [dx, WALL_Y - 0.14, dz], [dx, WALL_Y - 0.18, dz], 0.21, mat('VB_dart_dark', [0.06, 0.055, 0.05], 0, 0.85), 24, true));
    right.push(cylinder('vb_dart_red', [dx, WALL_Y - 0.18, dz], [dx, WALL_Y - 0.19, dz], 0.145, mat('VB_dart_red', [0.36, 0.07, 0.06], 0, 0.8), 24, true));
    right.push(cylinder('vb_dart_cream', [dx, WALL_Y - 0.19, dz], [dx, WALL_Y - 0.2, dz], 0.1, mat('VB_dart_cream', [0.58, 0.48, 0.3], 0, 0.8), 24, true));
    right.push(cylinder('vb_dart_green', [dx, WALL_Y - 0.2, dz], [dx, WALL_Y - 0.21, dz], 0.055, mat('VB_dart_green', [0.13, 0.3, 0.17], 0, 0.8), 20, true));
    right.push(cylinder('vb_dart_bull', [dx, WALL_Y - 0.21, dz], [dx, WALL_Y - 0.22, dz], 0.022, mat('VB_dart_bull', [0.35, 0.06, 0.06], 0, 0.8), 16, true));
    for (let k = 0; k < 10; k++) {
        const a = k * Math.PI / 5;
        right.push(tube('vb_dart_wire', [dx + Math.cos(a) * 0.025, WALL_Y - 0.225, dz + Math.sin(a) * 0.025], [dx + Math.cos(a) * 0.21, WALL_Y - 0.225, dz + Math.sin(a) * 0.21], 0.0025, chrome, 5));
    }

    // physical backing board + red neon BAR tube
    top.push(tbox('vb_bar_board', 2.12, WALL_Y - 0.07, 1.86, 0.82, 0.05, 0.34, dark, 0.012));
    top.push(neonText('vb_bar_text', 'BAR', 2.12, WALL_Y - 0.13, 1.86, 0.24, neonRed, 0.012));

    // sagging festoon bulb string across the stage
    const wire = mat('VB_wire', [0.035, 0.03, 0.025], 0, 0.9);
    const socket = mat('VB_socket', [0.05, 0.045, 0.04], 0.2, 0.6);
    const sagPts = [];
    for (let i = 0; i <= 24; i++) {
        const t = i / 24;
        sagPts.push([-2.55 + 5.1 * t, 0.95, 2.86 - 4 * t * (1 - t) * 0.24]);
    }
    for (let i = 0; i < sagPts.length - 1; i++) top.push(tube(`vb_wire_${i}`, sagPts[i], sagPts[i + 1], 0.005, wire, 5));
    for (let i = 0; i < 13; i++) {
        const pt = sagPts[Math.round(i * 2)];
        top.push(uvSphere(`vb_bulb_${i}`, pt[0], pt[1], pt[2] - 0.07, 0.043, 0.043, 0.052, warmBulb, 12, 8));
        top.push(cylinder(`vb_socket_${i}`, [pt[0], pt[1], pt[2] - 0.012], [pt[0], pt[1], pt[2] - 0.04], 0.018, socket, 8, true));
    }

    return { core, left, right, top };
}

// ---- 1 club ----------------------------------------------------------------

function buildClub() {
    const speaker = texMat('VB_spk_black', 'vb_metal.png', 0.62, 0.18);
    const grille = texMat('VB_spk_grille', 'vb_grille.png', 0.72, 0.0);
    const cone = mat('VB_cone', [0.045, 0.048, 0.055], 0.15, 0.5);
    const chrome = texMat('VB_chrome', 'vb_metal.png', 0.3, 0.85);
    const dark = mat('VB_club_dark', [0.045, 0.047, 0.055], 0.15, 0.55);
    const lensA = glow('VB_club_lens_teal', [0.05, 0.72, 0.68], 2.8, 0, 0.3);
    const lensB = glow('VB_club_lens_amber', [1.0, 0.55, 0.14], 2.8, 0, 0.3);
    const ballMat = mat('VB_disco_ball', [0.78, 0.8, 0.86], 1.0, 0.1);
    const cableMat = mat('VB_cable', [0.025, 0.026, 0.03], 0, 0.85);

    const core = [];
    const left = [];
    const right = [];
    const top = [];
    const trussHost = { trussMat: chrome };
    core.trussMat = left.trussMat = right.trussMat = top.trussMat = chrome;

    const buildStack = (p, sx, tall) => {
        const x = sx * (REF - 0.2);
        const y = 1.2;
        const count = tall ? 3 : 2;
        for (let k = 0; k < count; k++) {
            const w = k === 0 ? 0.64 : 0.58 - k * 0.03;
            const d = 0.54;
            const h = k === 0 ? 0.78 : 0.56;
            const z = k === 0 ? 0.42 : k === 1 ? 1.12 : 1.48;
            p.push(tbox(`vb_cab_${k}`, x, y, z, w, d, h, speaker, 0.035, 1.2));
            // inset grille front
            p.push(screenUV(tbox(`vb_cab_grille_${k}`, x, y - d / 2 - 0.012, z, w - 0.09, 0.025, h - 0.09, grille, 0.015), w, h));
            // speaker cones with grille mesh overlay
            if (k < 2) {
                coneFront(p, `vb_spk_cone_lo_${k}`, x, y - d / 2 - 0.012, z - 0.02, k === 0 ? 0.19 : 0.14, 0.01, cone, chrome, k === 0 ? 0.17 : 0.125);
                if (k === 0) coneFront(p, `vb_spk_cone_hi_${k}`, x, y - d / 2 - 0.012, z + 0.22, 0.1, 0.008, cone, chrome, 0.09);
            }
            // side handles + corner feet
            for (const hs of [-1, 1]) p.push(tbox(`vb_handle_${k}_${hs}`, x + hs * (w / 2 + 0.006), y, z, 0.02, 0.18, 0.09, dark, 0.006));
        }
        if (!tall) {
            // amp head on the left stack
            p.push(tbox('vb_amp_head', x, y, 1.5, 0.58, 0.38, 0.22, dark, 0.025));
            p.push(tbox('vb_amp_face', x, y - 0.2, 1.5, 0.5, 0.02, 0.14, mat('VB_amp_face', [0.09, 0.085, 0.075], 0.4, 0.25), 0.01));
            for (let kn = 0; kn < 5; kn++) p.push(cylinder('vb_knob', [x - 0.17 + kn * 0.075, y - 0.215, 1.5], [x - 0.17 + kn * 0.075, y - 0.235, 1.5], 0.018, chrome, 10, true));
            p.push(uvSphere('vb_amp_led', x + 0.2, y - 0.22, 1.53, 0.012, 0.012, 0.012, lensB, 8, 6));
        }
        p.push(tbox('vb_spk_feet', x, y, 0.025, 0.56, 0.46, 0.05, dark, 0.015));
    };
    buildStack(left, -1, false);
    buildStack(right, 1, true);

    // stage monitors + cable coils on the deck
    for (const sx of [-1, 1]) {
        const p = sx < 0 ? left : right;
        const wx = sx * (REF - 0.62);
        const wedge = tbox('vb_monitor', wx, 0.45, 0.14, 0.5, 0.34, 0.28, dark, 0.03);
        wedge.rotation_euler = [0.32, 0, sx * -0.25];
        p.push(wedge);
        const mg = screenUV(tbox('vb_monitor_grille', wx, 0.285, 0.15, 0.4, 0.03, 0.2, grille, 0.01), 0.5, 0.3);
        mg.rotation_euler = [0.32, 0, sx * -0.25];
        p.push(mg);
        p.push(torus('vb_coil', sx * (REF - 0.35), 0.7, 0.02, 0.2, 0.014, cableMat, 24, 6, 'Z'));
        p.push(tube('vb_cable_run', [sx * (REF - 0.25), 1.0, 0.018], [wx, 0.25, 0.022], 0.011, cableMat, 5));
    }

    // guitar amp + cabinet behind center for mid-ground depth
    core.push(tbox('vb_backline_cab', 0.45, 1.52, 0.48, 0.72, 0.42, 0.92, speaker, 0.035, 1.2));
    core.push(screenUV(tbox('vb_backline_grille', 0.45, 1.3, 0.48, 0.6, 0.02, 0.72, grille, 0.012), 0.72, 0.92));
    core.push(tbox('vb_backline_head', 0.45, 1.52, 1.06, 0.66, 0.36, 0.22, dark, 0.025));
    core.push(tbox('vb_backline_panel', 0.45, 1.325, 1.06, 0.56, 0.02, 0.13, mat('VB_amp_face2', [0.08, 0.075, 0.065], 0.4, 0.25), 0.008));

    // box truss + moving heads + PAR cans
    const ty = 1.05, tz = 2.86;
    boxTruss(top, 'vb_truss', -2.65, 2.65, ty, tz, 0.11, 0.11, 0.3, 0.02);
    for (let i = 0; i < 3; i++) {
        const x = -1.55 + i * 1.55;
        // clamp + yoke
        top.push(tube('vb_clamp', [x, ty, tz - 0.11], [x, ty, tz - 0.18], 0.022, chrome, 8));
        top.push(tbox('vb_yoke_cross', x, ty, tz - 0.2, 0.26, 0.05, 0.03, dark, 0.01));
        for (const sx of [-1, 1]) top.push(tbox('vb_yoke_arm', x + sx * 0.115, ty, tz - 0.29, 0.03, 0.045, 0.2, dark, 0.008));
        top.push(cylinder('vb_head', [x, ty + 0.04, tz - 0.34], [x, ty - 0.08, tz - 0.37], 0.105, dark, 16, true));
        top.push(cylinder('vb_head_lens', [x, ty - 0.08, tz - 0.37], [x, ty - 0.105, tz - 0.378], 0.085, i % 2 === 0 ? lensA : lensB, 16, true));
        top.push(torus('vb_head_ring', x, ty - 0.104, tz - 0.378, 0.09, 0.012, chrome, 18, 6, 'Y'));
    }
    for (const x of [-0.78, 0.78]) {
        top.push(tube('vb_par_clamp', [x, ty, tz - 0.11], [x, ty, tz - 0.18], 0.018, chrome, 8));
        top.push(cylinder('vb_par_can', [x, ty, tz - 0.2], [x, ty - 0.12, tz - 0.36], 0.085, dark, 14, true));
        top.push(cylinder('vb_par_lens', [x, ty - 0.12, tz - 0.36], [x, ty - 0.132, tz - 0.366], 0.068, lensB, 14, true));
    }
    // faceted disco ball without equator ring
    const bx = 1.95;
    const ball = uvSphere('vb_disco', bx, 0.5, 2.44, 0.18, 0.18, 0.18, ballMat, 22, 14);
    for (const poly of ball.data.polygons) poly.use_smooth = false;
    top.push(ball);
    top.push(cylinder('vb_disco_string', [bx, 0.5, 2.62], [bx, 0.5, 3.4], 0.006, chrome, 8, true));
    top.push(torus('vb_disco_mirror_band', bx, 0.5, 2.44, 0.182, 0.012, chrome, 28, 6, 'Z'));

    return { core, left, right, top };
}

// ---- 2 theater -------------------------------------------------------------

function buildTheater() {
    const velvet = doubleSided(texMat('VB_theater_velvet', 'vb_velvet.png', 0.82, 0.0));
    const velvetDark = mat('VB_theater_velvet_dark', [0.12, 0.018, 0.03], 0, 0.88);
    const gold = mat('VB_theater_gold', [0.74, 0.54, 0.22], 0.92, 0.3);
    const woodTex = texMat('VB_theater_wood', 'vb_wood_planks.png', 0.62, 0.0);
    const marble = mat('VB_theater_marble', [0.09, 0.055, 0.06], 0.15, 0.3);
    const warm = glow('VB_theater_lamp', [1.0, 0.55, 0.22], 2.0, 0, 0.3);
    const warmShade = glow('VB_theater_shade', [1.0, 0.58, 0.24], 1.5, 0, 0.4);
    const dark = mat('VB_theater_dark', [0.04, 0.022, 0.025], 0, 0.85);

    const core = [];
    const left = [];
    const right = [];
    const top = [];

    // continuous valance with varied scalloped swags, billow, rope hem + cornice
    const vTop = 3.3, vHeight = 0.5, swags = 5, drop = 0.22, vY = WALL_Y - 0.23;
    top.push(tbox('vb_pelmet', 0, WALL_Y - 0.1, vTop - vHeight * 0.55, REF * 2 + 0.6, 0.12, vHeight * 0.95, velvetDark, 0.02));
    const swagDrop = (u) => {
        const sw = u * swags;
        const idx = Math.min(swags - 1, Math.floor(sw));
        const local = sw - idx;
        const amp = drop * (0.82 + 0.36 * ((idx * 7) % 3) / 2);
        const shape = Math.pow(Math.sin(local * Math.PI), 1.2);
        return { drop: amp * shape, local, idx, shape };
    };
    const hemPoint = (u) => {
        const sd = swagDrop(u);
        const x = -REF - 0.2 + (REF * 2 + 0.4) * u;
        return [x, vY - 0.07 * sd.shape, vTop - vHeight - sd.drop];
    };
    top.push(gridMesh('vb_valance', 150, 10, (u, v) => {
        const sd = swagDrop(u);
        const x = -REF - 0.2 + (REF * 2 + 0.4) * u;
        const bottomZ = vTop - vHeight - sd.drop;
        const z = vTop + (bottomZ - vTop) * v;
        const billow = 0.075 * Math.sin(v * Math.PI) * sd.shape;
        const ripple = 0.014 * Math.sin(u * swags * 14 * Math.PI + v * 3) * v;
        return [x, vY - billow + ripple, z];
    }, velvet, (u, v) => [u * 4.2, v * 0.9]));
    // continuous gold rope trim following the scalloped hem
    let prevHem = hemPoint(0);
    for (let i = 1; i <= 90; i++) {
        const hp = hemPoint(i / 90);
        top.push(tube(`vb_hem_rope_${i}`, prevHem, hp, 0.014, gold, 6));
        prevHem = hp;
    }
    for (let sIdx = 0; sIdx < swags; sIdx++) {
        const x = -REF - 0.2 + (REF * 2 + 0.4) * ((sIdx + 0.5) / swags);
        const bottom = vTop - vHeight - drop * (0.82 + 0.36 * ((sIdx * 7) % 3) / 2);
        top.push(uvSphere('vb_tassel_knot', x, vY - 0.09, bottom - 0.01, 0.03, 0.03, 0.03, gold, 10, 6));
        top.push(cylinder('vb_tassel', [x, vY - 0.09, bottom - 0.03], [x, vY - 0.09, bottom - 0.15], 0.035, gold, 10, true, 0.055));
    }
    top.push(tube('vb_valance_rod', [-REF - 0.25, vY + 0.02, vTop + 0.02], [REF + 0.25, vY + 0.02, vTop + 0.02], 0.03, gold, 10));
    top.push(tbox('vb_cornice', 0, WALL_Y - 0.24, 3.36, REF * 2 + 0.65, 0.36, 0.24, velvetDark, 0.03));
    top.push(tbox('vb_cornice_trim', 0, WALL_Y - 0.42, 3.27, REF * 2 + 0.5, 0.05, 0.06, gold, 0.015));

    for (const sx of [-1, 1]) {
        const p = sx < 0 ? left : right;
        // one continuous shaped cloth leg with sine folds, gathered at tie height
        const outer = sx * (REF + 0.44);
        const inner = sx * (REF - 0.58);
        p.push(gridMesh(`vb_curtain_${sx < 0 ? 'L' : 'R'}`, 64, 26, (u, v) => {
            const zBase = 0.025 + v * 3.27;
            const waist = Math.exp(-Math.pow((zBase - 1.12) / 0.34, 2));
            const g = 1 - 0.34 * waist;
            const x = outer + (inner - outer) * u * g;
            const envelope = 0.72 + 0.28 * Math.sin(v * 3.4 + 0.5);
            const phase = u * 3.8 * Math.PI * 2 + 0.3 * Math.sin(v * 2.6) + 1.25 * waist;
            const depth = (0.04 + 0.08 * (0.4 + 0.6 * g)) * (1 - 0.35 * waist) * envelope;
            const crease = 0.018 * waist * Math.sin(u * 22 * Math.PI + v * 4);
            const curl = u < 0.08 ? (0.08 - u) * 1.6 : 0;
            const y = WALL_Y - 0.2 + Math.sin(phase) * depth + crease + 0.014 * Math.sin(v * 12 + u * 5) + curl;
            const z = zBase + 0.02 * Math.sin(phase * 1.4 + v * 5) * (1 - 0.5 * waist);
            return [x, y, z];
        }, velvet, (u, v) => [u * 0.9, v * 2.6], false));
        // tie-back cord + tassel at gather height
        const tieX = outer + (inner - outer) * 0.5 * 0.67;
        p.push(torus('vb_tieback', tieX, WALL_Y - 0.18, 1.12, 0.35, 0.03, gold, 28, 8, 'Z'));
        p.push(cylinder('vb_tie_tassel', [tieX, WALL_Y - 0.5, 1.08], [tieX, WALL_Y - 0.5, 0.92], 0.028, gold, 8, true, 0.05));
        // back drape layer behind (darker, fuller)
        p.push(tbox('vb_leg_back', sx * (REF + 0.1), WALL_Y - 0.07, 1.55, 0.9, 0.05, 3.02, velvetDark, 0.01));

        // fluted proscenium column
        const cx = sx * (REF - 0.46);
        const cy = WALL_Y - 0.26;
        p.push(tbox('vb_column_plinth', cx, cy, 0.14, 0.4, 0.4, 0.28, marble, 0.02));
        // single fluted shaft mesh (48-gon alternating ridge/flute radius, slight taper)
        {
            const segs = 48, z0 = 0.42, z1 = 2.9, verts = [], faces = [], uvs = [];
            for (let iz = 0; iz < 2; iz++) {
                const z = iz === 0 ? z0 : z1;
                const taper = iz === 0 ? 1.0 : 0.93;
                for (let i = 0; i < segs; i++) {
                    const a = i / segs * Math.PI * 2;
                    const r = (i % 2 === 0 ? 0.102 : 0.088) * taper;
                    verts.push([cx + Math.cos(a) * r, cy + Math.sin(a) * r, z]);
                    uvs.push([i / segs * 2, iz]);
                }
            }
            for (let i = 0; i < segs; i++) {
                const i2 = (i + 1) % segs;
                faces.push([i, i2, segs + i2, segs + i]);
            }
            const shaft = addMesh('vb_column_shaft', verts, faces, gold, true);
            assignUV(shaft, uvs);
            p.push(shaft);
        }
        p.push(cylinder('vb_column_base1', [cx, cy, 0.28], [cx, cy, 0.4], 0.14, gold, 24, true));
        p.push(torus('vb_column_base_ring', cx, cy, 0.42, 0.125, 0.022, gold, 26, 8, 'Z'));
        p.push(torus('vb_column_astragal', cx, cy, 2.9, 0.115, 0.022, gold, 26, 8, 'Z'));
        p.push(cylinder('vb_column_bell', [cx, cy, 2.92], [cx, cy, 3.04], 0.1, gold, 28, true, 0.17));
        p.push(torus('vb_column_echinus', cx, cy, 3.05, 0.175, 0.024, gold, 28, 8, 'Z'));
        p.push(tbox('vb_column_abacus', cx, cy, 3.1, 0.36, 0.36, 0.075, gold, 0.018));
        for (const vx of [-0.15, 0.15]) for (const vy of [-0.15, 0.15]) p.push(uvSphere('vb_volute', cx + vx, cy + vy, 3.045, 0.04, 0.04, 0.04, gold, 12, 8));

        // wall sconce with shell shade
        const lx = sx * (REF * 0.62);
        p.push(tbox('vb_sconce_arm', lx, WALL_Y - 0.16, 2.05, 0.07, 0.22, 0.07, gold, 0.015));
        p.push(cylinder('vb_sconce_plate', [lx, WALL_Y - 0.08, 2.05], [lx, WALL_Y - 0.13, 2.05], 0.1, gold, 16, true));
        p.push(cylinder('vb_sconce_shade', [lx, WALL_Y - 0.2, 2.0], [lx, WALL_Y - 0.3, 2.14], 0.125, warmShade, 18, true, 0.05));
        p.push(torus('vb_sconce_rim', lx, WALL_Y - 0.3, 2.14, 0.055, 0.012, gold, 16, 6, 'Y'));
        p.push(uvSphere('vb_sconce_bulb', lx, WALL_Y - 0.25, 2.1, 0.05, 0.05, 0.065, warm, 12, 8));
    }

    // hooded amber footlights near the deck front
    for (let i = 0; i < 5; i++) {
        const x = -1.25 + i * 0.625;
        const y = -0.7;
        const hoodMat = mat('VB_foot_metal', [0.015, 0.015, 0.018], 0.6, 0.45);
        core.push(tbox(`vb_foot_hood_${i}`, x, y, 0.07, 0.26, 0.2, 0.1, hoodMat, 0.025));
        core.push(tbox(`vb_foot_visor_${i}`, x, y - 0.11, 0.125, 0.28, 0.055, 0.03, hoodMat, 0.01));
        core.push(uvSphere(`vb_foot_lamp_${i}`, x, y - 0.03, 0.125, 0.045, 0.045, 0.04, warm, 12, 8));
    }

    return { core, left, right, top };
}

// ---- 3 arena ---------------------------------------------------------------

function buildArena() {
    const dark = texMat('VB_arena_dark', 'vb_concrete.png', 0.58, 0.22);
    const cabinet = mat('VB_arena_cab', [0.05, 0.065, 0.085], 0.2, 0.55);
    const steel = texMat('VB_arena_steel', 'vb_metal.png', 0.34, 0.8);
    const led = ledMat('VB_arena_led', 1.8, 'vb_led_content.png');
    const ledB = ledMat('VB_arena_led_b', 1.8, 'vb_led_content_b.png');
    const ledDim = ledMat('VB_arena_led_dim', 1.3, 'vb_led_content_b.png');
    const lensA = glow('VB_arena_lens', [0.1, 0.38, 1.0], 2.4, 0, 0.3);
    const lensB = glow('VB_arena_amber', [1.0, 0.4, 0.08], 2.4, 0, 0.3);
    const cable = mat('VB_arena_cable', [0.02, 0.022, 0.028], 0, 0.85);
    const grille = texMat('VB_arena_grille', 'vb_grille.png', 0.7, 0.1);

    const core = [];
    const left = [];
    const right = [];
    const top = [];
    left.trussMat = right.trussMat = top.trussMat = core.trussMat = steel;

    for (const sx of [-1, 1]) {
        const p = sx < 0 ? left : right;
        // vertical ground-support box truss tower at the edge
        verticalTruss(p, 'vb_tower', sx * (REF + 0.56), 1.05, 0.04, 3.38, 0.085, 0.28, 0.018);
        // outboard J-curved line array, 8 elements
        const ax = sx * (REF + 0.14);
        const ay = 1.22;
        let az = 2.72;
        p.push(tbox('vb_array_bumper', ax, ay, 2.9, 0.76, 0.46, 0.09, mat('VB_arena_bumper', [0.55, 0.6, 0.66], 0.45, 0.65), 0.02));
        for (let k = 0; k < 8; k++) {
            const tilt = k * 0.036;
            const yk = ay - k * 0.045;
            const elem = tbox(`vb_array_${k}`, ax, yk, az, 0.68, 0.37, 0.23, cabinet, 0.025, 1.4);
            elem.rotation_euler = [-0.1 - tilt, 0, sx * 0.02];
            p.push(elem);
            p.push(screenUV(tbox(`vb_array_grille_${k}`, ax, yk - 0.19, az, 0.6, 0.018, 0.17, grille, 0.01), 0.68, 0.23));
            az -= 0.222;
        }
        p.push(tube('vb_array_cable1', [ax - 0.24, ay, 2.94], [ax - 0.24, 1.05, 2.86], 0.014, steel, 6));
        p.push(tube('vb_array_cable2', [ax + 0.24, ay, 2.94], [ax + 0.24, 1.05, 2.86], 0.014, steel, 6));

        // LED tower with bezel, textured screen, base outriggers
        const lx = sx * (REF - 0.55);
        p.push(tbox('vb_led_bezel', lx, WALL_Y - 0.14, 1.52, 0.96, 0.18, 2.34, dark, 0.03));
        p.push(screenUV(tbox('vb_led_screen', lx, WALL_Y - 0.245, 1.52, 0.84, 0.035, 2.2, sx < 0 ? led : ledB, 0.012), 0.84, 2.2));
        p.push(tbox('vb_led_cap', lx, WALL_Y - 0.14, 2.74, 0.98, 0.2, 0.06, steel, 0.012));
        p.push(tbox('vb_led_base', lx, WALL_Y - 0.18, 0.28, 1.0, 0.7, 0.14, dark, 0.02));
        for (const fx of [-0.36, 0.36]) p.push(tbox('vb_led_outrigger', lx + fx, WALL_Y - 0.5, 0.05, 0.16, 0.7, 0.08, steel, 0.01));
        p.push(tbox('vb_led_foot', lx, WALL_Y - 0.82, 0.05, 0.84, 0.16, 0.08, dark, 0.015));
    }

    // overhead box truss with moving heads
    const ty = 1.05, tz = 3.24;
    boxTruss(top, 'vb_arena_truss', -(REF + 0.56), REF + 0.56, ty, tz, 0.12, 0.12, 0.3, 0.022);
    for (let i = 0; i < 5; i++) {
        const x = -REF * 0.72 + i * (REF * 1.44 / 4);
        top.push(tube('vb_clamp', [x, ty, tz - 0.12], [x, ty, tz - 0.19], 0.022, steel, 8));
        top.push(tbox('vb_yoke_cross', x, ty, tz - 0.21, 0.28, 0.055, 0.035, dark, 0.01));
        for (const sx of [-1, 1]) top.push(tbox('vb_yoke_arm', x + sx * 0.125, ty, tz - 0.31, 0.032, 0.05, 0.22, dark, 0.008));
        top.push(cylinder('vb_head', [x, ty + 0.03, tz - 0.34], [x, ty - 0.17, tz - 0.47], 0.112, dark, 18, true));
        top.push(cylinder('vb_head_lens', [x, ty - 0.17, tz - 0.47], [x, ty - 0.195, tz - 0.486], 0.09, i % 2 === 0 ? lensA : lensB, 18, true));
        top.push(cylinder('vb_head_bezel', [x, ty - 0.16, tz - 0.463], [x, ty - 0.175, tz - 0.473], 0.103, steel, 18, true));
    }

    // LED header screen high on the back wall
    core.push(tbox('vb_arena_header_frame', 0, WALL_Y - 0.15, 3.56, 3.2, 0.16, 0.62, dark, 0.025));
    core.push(screenUV(tbox('vb_arena_header_led', 0, WALL_Y - 0.245, 3.56, 3.04, 0.03, 0.48, ledDim, 0.01), 3.04, 0.48));
    for (const bx of [-1.2, -0.4, 0.4, 1.2]) {
        core.push(tbox('vb_arena_header_bracket', bx, 1.35, 3.33, 0.07, 0.62, 0.2, steel, 0.012));
    }

    // cables dropping to deck + coils + road cases at edges
    for (const sx of [-1, 1]) {
        const p = sx < 0 ? left : right;
        p.push(tube('vb_cable_drop', [sx * (REF + 0.42), 1.15, 2.3], [sx * (REF + 0.2), 0.6, 0.03], 0.014, cable, 5));
        p.push(torus('vb_coil', sx * (REF - 0.45), 0.2, 0.025, 0.22, 0.015, cable, 24, 6, 'Z'));
        const caseMat = mat('VB_arena_case', [0.11, 0.13, 0.16], 0.2, 0.5);
        const cxCase = sx * (REF - 0.2);
        p.push(tbox('vb_roadcase', cxCase, 0.15, 0.26, 0.56, 0.46, 0.48, caseMat, 0.035));
        for (const cx of [-0.25, 0.25]) for (const cz of [0.06, 0.44]) p.push(tbox('vb_case_corner', cxCase + cx, -0.095, cz, 0.06, 0.03, 0.06, steel, 0.008));
    }
    // stage wedges in core (front center-left/right)
    for (const sx of [-1, 1]) {
        const wedge = tbox('vb_monitor', sx * 1.0, -0.5, 0.15, 0.5, 0.34, 0.3, dark, 0.03);
        wedge.rotation_euler = [0.3, 0, sx * -0.2];
        core.push(wedge);
        core.push(screenUV(tbox('vb_monitor_grille', sx * 1.0, -0.63, 0.19, 0.42, 0.03, 0.22, grille, 0.015), 0.5, 0.3));
    }

    return { core, left, right, top };
}

// ---- 4 festival ------------------------------------------------------------

function tentMesh(name, tx, ty, tw, topZ, matA, matB, sides = 10) {
    const verts = [[tx, ty, topZ]];
    for (let i = 0; i < sides; i++) {
        const a = i / sides * Math.PI * 2;
        verts.push([tx + Math.cos(a) * tw, ty + Math.sin(a) * tw, 0]);
    }
    const faces = [];
    for (let i = 0; i < sides; i++) {
        const j = (i + 1) % sides;
        faces.push([0, 1 + j, 1 + i]);
        faces.push([0, 1 + i, 1 + j]);
    }
    const ob = addMesh(name, verts, faces, matA, false);
    ob.data.materials.append(matB);
    for (let pi = 0; pi < ob.data.polygons.length; pi++) {
        ob.data.polygons[pi].material_index = (Math.floor(pi / 2) % 2);
    }
    return ob;
}


function buildFestival() {
    const wood = texMat('VB_fest_wood', 'vb_wood_planks.png', 0.82, 0.0);
    const woodDark = mat('VB_fest_wood_dark', [0.2, 0.145, 0.09], 0, 0.84);
    const wire = mat('VB_fest_wire', [0.045, 0.04, 0.035], 0, 0.9);
    const bulb = glow('VB_fest_bulb', [1.0, 0.62, 0.3], 2.3, 0, 0.4);
    const dark = mat('VB_fest_dark', [0.075, 0.085, 0.105], 0.2, 0.55);
    const grille = texMat('VB_fest_grille', 'vb_grille.png', 0.72, 0.0);
    const cone = mat('VB_fest_cone', [0.045, 0.048, 0.055], 0.2, 0.5);
    const cable = mat('VB_fest_cable', [0.025, 0.03, 0.04], 0, 0.85);
    const flagMats = [
        mat('VB_flag_purple', [0.34, 0.16, 0.52], 0, 0.9),
        mat('VB_flag_amber', [0.72, 0.43, 0.11], 0, 0.9),
        mat('VB_flag_teal', [0.08, 0.36, 0.34], 0, 0.9),
        mat('VB_flag_pink', [0.56, 0.16, 0.28], 0, 0.9),
    ];
    const bannerMats = [
        doubleSided(mat('VB_banner_purple', [0.42, 0.22, 0.58], 0, 0.92)),
        doubleSided(mat('VB_banner_amber', [0.78, 0.46, 0.14], 0, 0.92)),
    ];
    const bannerTrim = [
        mat('VB_banner_trim_p', [0.78, 0.62, 0.35], 0, 0.85),
        mat('VB_banner_trim_a', [0.18, 0.08, 0.14], 0, 0.85),
    ];

    const core = [];
    const left = [];
    const right = [];
    const top = [];

    // far silhouettes: hazy tree line and canvas tents (fixed depth, clear behind sign)
    const treeMat = mat('VB_tree', [0.028, 0.034, 0.052], 0, 0.95);
    const treeMat2 = mat('VB_tree_far', [0.11, 0.10, 0.17], 0, 0.95);
    const tentA = mat('VB_tent_a', [0.54, 0.42, 0.3], 0, 0.92);
    const tentB = mat('VB_tent_b', [0.48, 0.31, 0.27], 0, 0.92);
    const tentTrim = mat('VB_tent_trim', [0.32, 0.2, 0.14], 0, 0.9);
    const tentDoor = mat('VB_tent_door', [0.03, 0.025, 0.035], 0, 0.95);
    // helper: multi-tier asymmetric conifer silhouette
    const addTree = (x, depth, h, r, tm, name, seed) => {
        const tiers = 4;
        core.push(cylinder(`${name}_trunk`, [x, depth, 0.0], [x, depth, h * 0.24], r * 0.11, woodDark, 6, true));
        for (let t = 0; t < tiers; t++) {
            const f0 = 0.14 + t * (0.72 / tiers);
            const f1 = Math.min(1.18, f0 + 0.36 + ((seed + t * 3) % 5) * 0.022 + (t === tiers - 1 ? 0.16 : 0));
            const rr = r * (0.94 - t * 0.2) * (0.9 + ((seed + t * 5) % 4) * 0.06);
            const xo = (((seed * 7 + t * 11) % 7) - 3) * 0.09;
            core.push(cylinder(`${name}_t${t}`, [x + xo, depth + t * 0.04, h * f0], [x + xo, depth + t * 0.04, h * f1], rr, tm, 9, true, 0.02));
        }
    };
    for (let i = 0; i < 11; i++) {
        const x = -11.4 + i * 2.25 + ((i * 17) % 7 - 3) * 0.22;
        if (Math.abs(x) < 2.9) continue;
        addTree(x, 9.5 + (i % 3) * 0.8, 1.45 + ((i * 7) % 6) * 0.2, 0.74 + ((i * 3) % 5) * 0.1, treeMat, `vb_tree_${i}`, i + 1);
    }
    for (let i = 0; i < 14; i++) {
        const x = -13 + i * 1.95 + ((i * 11) % 5 - 2) * 0.28;
        if (Math.abs(x) < 3.1) continue;
        addTree(x, 15.2 + (i % 2) * 0.7, 1.85 + ((i * 5) % 5) * 0.17, 0.82 + ((i * 2) % 4) * 0.11, treeMat2, `vb_tree_far_${i}`, i + 31);
    }
    const tentDoorDark = mat('VB_tent_door_dark', [0.05, 0.035, 0.03], 0, 0.92);
    const tentDoorGlow = glow('VB_tent_door_glow', [1.0, 0.5, 0.2], 0.3, 0, 0.85);
    const tentCurtain = mat('VB_tent_curtain', [0.16, 0.1, 0.075], 0, 0.92);
    const tentSpecs = [
        { tx: -1.3, ty: 14.4, tw: 1.45, mats: [mat('VB_tent_a1', [0.44, 0.33, 0.23], 0, 0.9), mat('VB_tent_a2', [0.58, 0.43, 0.3], 0, 0.9)] },
        { tx: 1.4, ty: 13.6, tw: 1.65, mats: [mat('VB_tent_b1', [0.42, 0.26, 0.22], 0, 0.9), mat('VB_tent_b2', [0.55, 0.35, 0.28], 0, 0.9)] },
    ];
    for (const sp of tentSpecs) {
        const { tx, ty, tw, mats } = sp;
        const topZ = 1.5 + tw * 0.18;
        core.push(tentMesh('vb_tent', tx, ty, tw, topZ, mats[0], mats[1], 12));
        core.push(cylinder('vb_tent_valance', [tx, ty, topZ * 0.66], [tx, ty, topZ * 0.66 + 0.11], tw * 1.015, mat('VB_tent_trim2', [0.3, 0.19, 0.13], 0, 0.9), 12, false, tw * 1.015));
        const fy = ty - tw * 0.86;
        core.push(tbox('vb_tent_door_dark', tx, fy, 0.46, 0.63, 0.05, 0.86, tentDoorDark, 0.01));
        core.push(tbox('vb_tent_door_glow', tx, fy - 0.04, 0.46, 0.34, 0.03, 0.66, tentDoorGlow, 0.008));
        for (const sx of [-1, 1]) core.push(tbox('vb_tent_curtain', tx + sx * 0.35, fy - 0.03, 0.48, 0.09, 0.04, 0.9, tentCurtain, 0.008));
        core.push(cylinder('vb_tent_pole', [tx, ty, 0.0], [tx, ty, topZ + 0.12], 0.022, woodDark, 8, true));
        for (let g = 0; g < 4; g++) {
            const a = g / 4 * Math.PI * 2 + 0.6;
            core.push(tube('vb_guyline', [tx, ty, topZ * 0.88], [tx + Math.cos(a) * tw * 1.75, ty + Math.sin(a) * tw * 1.75, 0.02], 0.008, woodDark, 5));
        }
        core.push(tbox('vb_tent_pennant', tx, ty, topZ + 0.17, 0.14, 0.02, 0.06, flagMats[1], 0.004));
    }

    for (const sx of [-1, 1]) {
        const p = sx < 0 ? left : right;
        const px = sx * (REF - 0.14);
        const py = 1.0;
        p.push(cylinder('vb_fest_pole', [px, py, 0.02], [px, py, 3.15], 0.06, wood, 12, true));
        p.push(cylinder('vb_fest_pole_foot', [px, py, 0.02], [px, py, 0.16], 0.1, woodDark, 12, true));
        p.push(tube('vb_fest_brace', [px, py, 1.8], [px - sx * 0.8, py + 0.1, 0.04], 0.03, wood, 8));
        // wavy fabric pole banner with smooth folds + top/bottom hems + ropes
        const bx = px + sx * 0.04;
        const bmat = bannerMats[sx < 0 ? 1 : 0];
        const tmat = bannerTrim[sx < 0 ? 1 : 0];
        const bw = 0.34, topZ = 2.6, botZ = 1.58;
        const bannerY = (u, v) => py - 0.05 - 0.012 * Math.sin(u * 5 * Math.PI + v * 1.2) - 0.015 * v;
        p.push(gridMesh(`vb_banner_${sx}`, 24, 8, (u, v) => {
            const x = bx + (u - 0.5) * bw * (1 + 0.04 * Math.sin(v * 3));
            const z = topZ + (botZ - topZ) * v;
            return [x, bannerY(u, v), z];
        }, bmat, (u, v) => [u, v], true));
        for (const [h0, h1] of [[0.0, 0.06]]) {
            p.push(gridMesh(`vb_banner_hem_${sx}_${h0}`, 24, 1, (u, v) => {
                const vv = h0 + (h1 - h0) * v;
                const x = bx + (u - 0.5) * bw * (1 + 0.04 * Math.sin(vv * 3));
                const z = topZ + (botZ - topZ) * vv;
                return [x, bannerY(u, vv) - 0.008, z];
            }, tmat, (u, v) => [u, v], true));
        }
        p.push(tube('vb_fest_banner_rod_top', [px, py - 0.05, 2.63], [px + sx * 0.45, py - 0.05, 2.63], 0.018, woodDark, 8));
        p.push(tube('vb_fest_banner_rod_bot', [px, py - 0.05, 1.56], [px + sx * 0.45, py - 0.05, 1.56], 0.018, woodDark, 8));
        p.push(torus('vb_tie_top', px + sx * 0.12, py - 0.05, 2.75, 0.03, 0.008, tmat, 12, 5, 'Y'));

        // speaker stack: 3 beveled cabs with grille faces, cones + horn
        const sxr = sx * (REF - 0.52);
        for (let k = 0; k < 3; k++) {
            const z = 0.36 + k * 0.4;
            p.push(tbox(`vb_fest_spk_${k}`, sxr, 1.3, z, 0.6, 0.44, 0.36, dark, 0.03, 1.2));
            p.push(screenUV(tbox(`vb_fest_grille_${k}`, sxr, 1.07, z, 0.52, 0.022, 0.29, grille, 0.012), 0.6, 0.36));
            coneFront(p, `vb_fest_cone_lo_${k}`, sxr - 0.1, 1.06, z - 0.03, 0.1, 0.018, cone, null, 0);
            coneFront(p, `vb_fest_cone_hi_${k}`, sxr + 0.11, 1.06, z + 0.04, 0.065, 0.016, cone, null, 0);
            p.push(tbox(`vb_fest_horn_${k}`, sxr + 0.08, 1.055, z - 0.07, 0.13, 0.02, 0.06, dark, 0.006));
        }
        p.push(tbox('vb_fest_spk_base', sxr, 1.3, 0.08, 0.68, 0.5, 0.16, dark, 0.02));
    }

    // top beam connecting the poles + stage header frame for the venue sign
    top.push(tbox('vb_fest_crossbeam', 0, 1.0, 3.12, REF * 2 + 0.35, 0.1, 0.12, woodDark, 0.02));
    top.push(tbox('vb_fest_header_top', 0, WALL_Y - 0.08, 2.72, REF * 2 + 0.1, 0.1, 0.1, woodDark, 0.02));
    for (const sx of [-1, 1]) {
        top.push(tbox('vb_fest_header_post', sx * (REF - 0.05), WALL_Y - 0.08, 1.45, 0.1, 0.1, 2.6, woodDark, 0.015));
        top.push(tbox('vb_fest_header_hang', sx * (REF - 0.6), WALL_Y - 0.08, 2.66, 0.03, 0.03, 0.14, woodDark, 0.005));
    }

    // single festoon string with many small bulbs and true catenary + matte triangular pennants
    const stringY = 0.82;
    const n = 25;
    const pts = [];
    for (let i = 0; i <= n; i++) {
        const t = i / n;
        pts.push([-2.36 + 4.72 * t, stringY, 2.86 - 4 * t * (1 - t) * 0.3]);
    }
    for (let i = 0; i < pts.length - 1; i++) top.push(tube(`vb_fest_wire_${i}`, pts[i], pts[i + 1], 0.0055, wire, 5));
    for (let i = 0; i <= n; i++) {
        const pt = pts[i];
        if (i % 2 === 0) {
            top.push(uvSphere(`vb_bulb_${i}`, pt[0], pt[1], pt[2] - 0.055, 0.026, 0.026, 0.032, bulb, 10, 7));
            top.push(cylinder(`vb_socket_${i}`, [pt[0], pt[1], pt[2] - 0.012], [pt[0], pt[1], pt[2] - 0.036], 0.012, dark, 8, true));
        }
    }
    for (let i = 0; i < n; i++) {
        if (i % 2 === 0) continue;
        const a = pts[i], b = pts[i + 1];
        const mx = (a[0] + b[0]) / 2, mz = (a[2] + b[2]) / 2;
        const y = stringY;
        const v0 = [a[0] + 0.015, y, a[2] - 0.01];
        const v1 = [b[0] - 0.015, y, b[2] - 0.01];
        const v2 = [mx, y + 0.015, mz - 0.25];
        const matP = flagMats[i % flagMats.length];
        const pen = addMesh(`vb_pennant_${i}`, [v0, v1, v2, v0, v2, v1], [[0, 1, 2], [3, 4, 5]], matP, false);
        top.push(pen);
    }

    return { core, left, right, top };
}

// ---- export one venue ------------------------------------------------------

try { bpy.ops.object.select_all({ action: 'DESELECT' }); } catch (e) {}
for (const o of Array.from(D.objects)) if (o.type === 'MESH') D.objects.remove(o);
for (const m of Array.from(D.meshes)) if (m.users === 0) D.meshes.remove(m);
for (const m of Array.from(D.materials)) if (m.users === 0) D.materials.remove(m);

const venues = [
    { key: 'dive', name: 'DiveBar', fn: buildDiveBar },
    { key: 'club', name: 'Club', fn: buildClub },
    { key: 'theater', name: 'Theater', fn: buildTheater },
    { key: 'arena', name: 'Arena', fn: buildArena },
    { key: 'festival', name: 'Festival', fn: buildFestival },
];
const which = params.venue ?? 'dive';
const spec = venues.find(v => v.key === which);
if (!spec) throw new Error('unknown venue ' + which);

const groups = spec.fn();
const exportNames = [];
let totalPolys = 0;
let totalVerts = 0;
for (const [suffix, objs] of [['core', groups.core], ['left', groups.left], ['right', groups.right], ['top', groups.top]]) {
    if (!objs || objs.length === 0) continue;
    const ob = joinObjects(objs, `${spec.name}_${suffix}`);
    setActive(ob);
    bpy.ops.object.transform_apply({ location: true, rotation: true, scale: true });
    exportNames.push(ob.name);
    totalPolys += ob.data.polygons.length;
    totalVerts += ob.data.vertices.length;
}
C.scene.frame_set(1);
const out = await ba.export.glb({ path: `assets/venues/${spec.name}.glb`, objects: exportNames });
return { venue: spec.name, groups: exportNames, polys: totalPolys, verts: totalVerts, out };
