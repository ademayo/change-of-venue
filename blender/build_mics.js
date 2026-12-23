import bpy from 'bpy';
import { D, C, mat, assignMat, cylinder, torus, uvSphere, setActive, joinObjects } from './lib.js';

const chrome = mat('MIC_chrome', [0.82, 0.84, 0.86], 1.0, 0.16);
const dark = mat('MIC_dark', [0.035, 0.035, 0.04], 0.25, 0.55);
const black = mat('MIC_black', [0.018, 0.018, 0.02], 0.0, 0.6);
const body = mat('MIC_body', [0.055, 0.058, 0.065], 0.55, 0.32);
const grille = mat('MIC_grille', [0.42, 0.44, 0.47], 0.85, 0.32);

function baseAndPole(parts, topZ) {
    // weighted round base (Godot floor y=0)
    bpy.ops.mesh.primitive_cylinder_add({ vertices: 40, radius: 0.150, depth: 0.030, location: [0, 0, 0.015] });
    const base = C.active_object; base.name = 'mic_base'; assignMat(base, dark);
    parts.push(base);
    bpy.ops.mesh.primitive_cylinder_add({ vertices: 40, radius: 0.075, depth: 0.022, location: [0, 0, 0.038] });
    const hub = C.active_object; hub.name = 'mic_hub'; assignMat(hub, dark);
    parts.push(hub);
    parts.push(cylinder('mic_pole', [0, 0, 0.02], [0, 0, 0.95], 0.013, chrome, 16));
    parts.push(cylinder('mic_clutch', [0, 0, 0.93], [0, 0, 1.00], 0.019, black, 16));
    parts.push(cylinder('mic_pole2', [0, 0, 0.95], [0, 0, topZ], 0.009, chrome, 14));
    parts.push(cylinder('mic_cap', [0, 0, topZ - 0.01], [0, 0, topZ + 0.012], 0.013, black, 14));
}

function addMic(parts, cx, cy, cz, tailZ, frontZ) {
    // mic aligned along Blender Y (Godot -Z faces the singer), center line at (cx, cz)
    parts.push(cylinder('mic_handle', [cx, tailZ, cz], [cx, frontZ, cz], 0.024, body, 20));
    parts.push(cylinder('mic_taper', [cx, frontZ, cz], [cx, frontZ - 0.020, cz], 0.029, body, 20));
    const ball = uvSphere('mic_ball', cx, cy, cz, 0.032, 0.032, 0.032, grille, 20, 12);
    parts.push(ball);
    parts.push(torus('mic_ring', cx, cy, cz, 0.029, 0.0042, chrome, 28, 8, 'Y'));
    parts.push(cylinder('mic_cable', [cx, tailZ + 0.005, cz], [cx, tailZ + 0.035, cz - 0.08], 0.005, black, 10));
}

function buildStraight() {
    const P = [];
    baseAndPole(P, 1.39);
    // clip stem and clip ring
    P.push(cylinder('clip_stem', [0, -0.010, 1.385], [0, -0.010, 1.425], 0.010, black, 12));
    P.push(cylinder('clip_ring', [0, -0.012, 1.455], [0, 0.006, 1.455], 0.031, black, 20));
    // mic: Godot grille center z=-0.070 -> Blender y=+0.070
    addMic(P, 0, 0.070, 1.455, -0.075, 0.045);
    const ob = joinObjects(P, 'MicrophoneStand');
    setActive(ob);
    bpy.ops.object.transform_apply({ location: true, rotation: true, scale: true });
    return ob;
}

function buildBoom() {
    const P = [];
    baseAndPole(P, 1.30);
    // boom clamp at pole top
    P.push(cylinder('boom_clamp', [0, 0, 1.27], [0, 0, 1.35], 0.024, black, 16));
    // boom arm from pivot to end (Blender coords: Godot local (-0.47,1.19,0.57) -> Blender (-0.47,-0.57,1.19))
    const end = [-0.47, -0.57, 1.19];
    P.push(cylinder('boom_arm', [0, 0, 1.31], end, 0.010, chrome, 14));
    // counterweight opposite the boom
    P.push(cylinder('boom_weight', [0.02, 0.02, 1.325], [0.12, 0.12, 1.365], 0.022, black, 16));
    // mic clip and mic at boom end, pointing toward Godot -Z (Blender +Y)
    P.push(cylinder('boom_clip', [-0.47, -0.56, 1.19], [-0.47, -0.53, 1.19], 0.031, black, 16));
    // Godot local mic grille (-0.47, 1.19, 0.435) -> Blender (-0.47, -0.435, 1.19)
    addMic(P, -0.47, -0.435, 1.19, -0.60, -0.465);
    const ob = joinObjects(P, 'MicBoomStand');
    setActive(ob);
    bpy.ops.object.transform_apply({ location: true, rotation: true, scale: true });
    return ob;
}

// clear default scene objects
for (const [k, o] of D.objects.items()) { if (o.type === 'MESH') D.objects.remove(o); }
const a = buildStraight();
const b = buildBoom();
await ba.export.glb({ path: 'assets/instruments/MicrophoneStand.glb', objects: [a.name] });
await ba.export.glb({ path: 'assets/instruments/MicBoomStand.glb', objects: [b.name] });
return { straight: a.data.polygons.length, boom: b.data.polygons.length };
