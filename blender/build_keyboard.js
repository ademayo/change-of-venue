import bpy from 'bpy';
import { D, C, mat, assignMat, cylinder, box, setActive, joinObjects, bevel, shadeSmooth } from './lib.js';

const chrome = mat('KB_chrome', [0.82, 0.84, 0.86], 1.0, 0.2);
const rubber = mat('KB_rubber', [0.02, 0.02, 0.025], 0.0, 0.7);
const shell = mat('KB_shell', [0.055, 0.058, 0.065], 0.35, 0.32);
const panel = mat('KB_panel', [0.035, 0.037, 0.043], 0.25, 0.45);
const teal = mat('KB_teal', [0.045, 0.28, 0.27], 0.25, 0.28);
const tealGlow = mat('KB_display', [0.10, 0.55, 0.52], 0.1, 0.2);
const amber = mat('KB_amber', [0.85, 0.52, 0.14], 0.15, 0.32);
const ivory = mat('KB_ivory', [0.90, 0.87, 0.80], 0.0, 0.26);
const ebony = mat('KB_ebony', [0.018, 0.019, 0.024], 0.05, 0.2);

const P = [];
// ---- X-brace stand (Blender: Z up, X across, +Y player side; Godot z = -Y) ----
for (const sx of [-1, 1]) {
    const x = sx * 0.35;
    P.push(cylinder('stand_a', [x, 0.21, 0.014], [x, -0.15, 0.888], 0.014, chrome, 14));
    P.push(cylinder('stand_b', [x, -0.21, 0.014], [x, 0.15, 0.888], 0.014, chrome, 14));
    for (const sy of [-1, 1]) {
        P.push(cylinder('foot', [x, sy * 0.21, 0.004], [x, sy * 0.21, 0.036], 0.023, rubber, 14));
    }
    P.push(cylinder('bolt', [x - 0.018, 0.02, 0.455], [x + 0.018, 0.02, 0.455], 0.010, rubber, 12));
}
for (const sy of [-1, 1]) {
    P.push(cylinder('rail', [-0.42, sy * 0.15, 0.892], [0.42, sy * 0.15, 0.892], 0.016, rubber, 14));
    for (const sx of [-1, 1]) {
        P.push(box('pads', sx * 0.35, sy * 0.15, 0.905, 0.07, 0.035, 0.014, rubber, 0));
    }
}
// ---- keyboard chassis ----
P.push(box('body', 0, 0, 0.945, 0.98, 0.36, 0.09, shell, 0.007, 3));
// lower front lip and rear edge trim
P.push(box('lip', 0, 0.181, 0.922, 0.95, 0.012, 0.034, rubber, 0.002, 2));
// ---- keys (61 keys, C2-C7: 36 white, 25 black) ----
const kw = 0.90 / 36;
const x0 = -0.45;
for (let i = 0; i < 36; i++) {
    const cx = x0 + (i + 0.5) * kw;
    P.push(box('white', cx, 0.098, 1.001, kw - 0.0012, 0.150, 0.022, ivory, 0.0012, 2));
}
for (let i = 0; i < 35; i++) {
    if (![0, 1, 3, 4, 5].includes(i % 7)) continue;
    const bx = x0 + (i + 1) * kw;
    P.push(box('black', bx, 0.128, 1.021, 0.0142, 0.094, 0.020, ebony, 0.0014, 2));
}
// ---- control panel ----
P.push(box('panel', 0, -0.088, 0.992, 0.945, 0.155, 0.012, panel, 0.003, 2));
P.push(box('trim', 0, -0.170, 0.994, 0.965, 0.016, 0.014, teal, 0.002, 2));
P.push(box('trim2', 0, 0.000, 0.994, 0.965, 0.012, 0.012, teal, 0.002, 2));
// display
P.push(box('screen', 0.10, -0.088, 1.000, 0.12, 0.05, 0.004, tealGlow, 0.001, 2));
P.push(box('screen2', 0.145, -0.088, 1.0025, 0.02, 0.03, 0.001, panel, 0));
// knobs cluster
const knobMats = [rubber, rubber, amber, rubber, rubber, amber, rubber];
for (let i = 0; i < 7; i++) {
    const kx = -0.40 + i * 0.052;
    P.push(cylinder('knob', [kx, -0.100, 0.997], [kx, -0.100, 1.014], 0.012, knobMats[i], 12, true));
    P.push(box('kdot', kx, -0.100, 1.0155, 0.003, 0.014, 0.002, ivory, 0));
}
// small amber indicator leds
for (let i = 0; i < 3; i++) {
    P.push(cylinder('led', [0.30 + i * 0.035, -0.135, 0.996], [0.30 + i * 0.035, -0.135, 1.003], 0.004, amber, 10, true));
}
// pitch / mod wheels at right
for (const wx of [0.405, 0.445]) {
    P.push(cylinder('wheel', [wx - 0.007, -0.115, 1.003], [wx + 0.007, -0.115, 1.003], 0.022, rubber, 18, true));
}
// small feet under body corners
for (const sx of [-1, 1]) for (const sy of [-1, 1]) {
    P.push(cylinder('footbody', [sx * 0.40, sy * 0.13, 0.896], [sx * 0.40, sy * 0.13, 0.905], 0.016, rubber, 12));
}
const kb = joinObjects(P, 'Keyboard');
kb.scale = [1, 1, 0.90];
setActive(kb);
bpy.ops.object.transform_apply({ location: true, rotation: true, scale: true });
await ba.export.glb({ path: 'assets/instruments/Keyboard.glb', objects: [kb.name] });
return { polys: kb.data.polygons.length, verts: kb.data.vertices.length };
