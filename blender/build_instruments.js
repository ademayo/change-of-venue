import bpy from 'bpy';
import { D, C, mat, planarUV, cylinder, torus, uvSphere, setActive, bevel } from './lib.js';
import {
    texMat, outlineBody, outlineLoop, flatShape, disc, boxAt, fretPositions, neckTaperW,
    taperedPlank, headstockSlab, cymbal, finishJoin, catmullLoop,
} from './instrument_lib.js';

const { which } = params;

function addOutlined(name, ctrl, thickness, zCenter, material, bevelDepth) {
    const ob = flatShape(name, ctrl, thickness, material, bevelDepth, 6);
    ob.location[2] = zCenter;
    setActive(ob);
    bpy.ops.object.transform_apply({ location: true, rotation: false, scale: false });
    planarUV(ob, -0.25, 0.25, -0.35, 0.25);
    return ob;
}


function knob(P, x, y, bodyMat, markMat) {
    P.push(disc('knob_skirt', x, y, 0.0325, 0.0135, 0.010, bodyMat, 22));
    P.push(disc('knob_body', x, y, 0.0395, 0.0102, 0.014, bodyMat, 22));
    P.push(disc('knob_top', x, y, 0.0465, 0.0088, 0.002, bodyMat, 22));
    P.push(boxAt('knob_mark', x, y + 0.0038, 0.0474, 0.0015, 0.0065, 0.0012, markMat, 0));
}

function toggle(P, x, y, tipMat, chrome) {
    P.push(disc('sw_plate', x, y, 0.0265, 0.012, 0.006, chrome, 16));
    P.push(cylinder('sw_shaft', [x, y, 0.028], [x, y, 0.046], 0.0038, chrome, 10));
    P.push(cylinder('sw_tip', [x, y, 0.046], [x + 0.006, y + 0.001, 0.058], 0.0048, tipMat, 10, true, 0.0032));
}

function humbucker(P, cx, cy, ringMat, coverMat, poleMat, opts = {}) {
    const w = opts.w || 0.072, d = opts.d || 0.022;
    if (opts.ring !== false) P.push(boxAt('hb_ring', cx, cy, 0.0286, w + 0.020, d + 0.014, 0.0040, ringMat, 0.0018));
    P.push(boxAt('hb_cover', cx, cy, 0.0340, w, d, 0.0110, coverMat, 0.0042));
    if (opts.poles !== false) {
        for (const ry of [-0.0054, 0.0054]) {
            for (let i = 0; i < 6; i++) {
                const lx = (i - 2.5) * (w * 0.74 / 5);
                P.push(disc('hb_pole', cx + lx, cy + ry, 0.0398, 0.0021, 0.0008, poleMat, 8));
            }
        }
    }
}

function tuneomatic(P, bridgeY, chrome, n, span, stopOffset = 0.045) {
    const barHalf = span + 0.016;
    for (const sx of [-barHalf + 0.006, barHalf - 0.006]) {
        P.push(disc('to_post', sx, bridgeY, 0.031, 0.0075, 0.012, chrome, 12));
        P.push(disc('to_wheel', sx, bridgeY, 0.040, 0.0095, 0.007, chrome, 14));
    }
    P.push(boxAt('to_bridge', 0, bridgeY, 0.036, barHalf * 2, 0.013, 0.010, chrome, 0.0025));
    for (let i = 0; i < n; i++) {
        const x = -span + i * (2 * span / (n - 1));
        P.push(boxAt('to_saddle', x, bridgeY, 0.0420, n > 4 ? 0.0075 : 0.011, 0.017, 0.006, chrome, 0.0015));
    }
    const stopY = bridgeY - stopOffset;
    for (const sx of [-(barHalf - 0.002), barHalf - 0.002]) P.push(disc('to_stud', sx, stopY, 0.032, 0.008, 0.012, chrome, 12));
    P.push(cylinder('to_stopbar', [-(barHalf + 0.005), stopY, 0.039], [barHalf + 0.005, stopY, 0.039], 0.0065, chrome, 14));
}

// ---------------------------------------------------------------- electric guitar
function buildElectric() {
    const P = [];
    const topMat = texMat('EG_top', '#c87a2c', 0.0, 0.18, 'electric_guitar_top.png');
    const backMat = texMat('EG_back', '#2a150a', 0.0, 0.3, 'mahogany.png');
    const maple = texMat('EG_maple', '#e0b77c', 0.0, 0.36, 'maple_neck.png');
    const rose = texMat('EG_rosewood', '#3a2418', 0.0, 0.46, 'fretboard_rosewood.png');
    const chrome = mat('EG_chrome', [0.84, 0.86, 0.88], 1.0, 0.16);
    const bone = mat('EG_bone', [0.88, 0.84, 0.74], 0.0, 0.35);
    const dark = mat('EG_dark', [0.015, 0.012, 0.01], 0.0, 0.4);
    const guard = mat('EG_guard', [0.34, 0.50, 0.40], 0.0, 0.26);
    const cream = mat('EG_cream', [0.93, 0.90, 0.80], 0.0, 0.28);
    const black = mat('EG_black', [0.035, 0.032, 0.034], 0.0, 0.30);
    const binding = mat('EG_binding', [0.82, 0.76, 0.62], 0.0, 0.34);

    // Balanced double-cutaway: long bass-side horn (-X), shorter treble horn (+X), full lower bout.
    const body = [
        [0.000, -0.262], [0.058, -0.260], [0.112, -0.242], [0.152, -0.208], [0.174, -0.164], [0.176, -0.114],
        [0.164, -0.066], [0.148, -0.022], [0.134, 0.020], [0.128, 0.060], [0.130, 0.096], [0.140, 0.118],
        [0.144, 0.140], [0.134, 0.156], [0.116, 0.160], [0.100, 0.150], [0.086, 0.132], [0.070, 0.122],
        [0.046, 0.124], [0.028, 0.136], [-0.028, 0.136], [-0.044, 0.150], [-0.056, 0.178], [-0.070, 0.210],
        [-0.092, 0.238], [-0.116, 0.250], [-0.136, 0.246], [-0.146, 0.232], [-0.146, 0.212], [-0.140, 0.190],
        [-0.140, 0.165], [-0.148, 0.140], [-0.156, 0.108], [-0.154, 0.074], [-0.144, 0.036], [-0.132, 0.000],
        [-0.132, -0.040], [-0.146, -0.080], [-0.160, -0.120], [-0.164, -0.160], [-0.154, -0.198], [-0.130, -0.228],
        [-0.095, -0.248], [-0.052, -0.260], [-0.022, -0.263],
    ];
    const rim = body.map(([x, y]) => [x * 1.008, -0.015 + (y + 0.015) * 1.008]);
    P.push(outlineLoop('eg_binding', rim, 0.040, binding, binding, 0.008, 5));
    P.push(outlineLoop('eg_body', body, 0.045, backMat, topMat, 0.008, 6));

    // 25.5" scale neck and board.
    const yPocket = 0.12, yNut = 0.60, scale = 0.705, zS = 0.047;
    P.push(taperedPlank('eg_neck', yPocket, yNut, 0.056, 0.043, 0.006, 0.032, maple, 0.003));
    P.push(taperedPlank('eg_board', 0.150, yNut, 0.058, 0.043, 0.032, 0.038, rose, 0.0015));
    for (const { n, y } of fretPositions(yNut, scale, 22)) {
        if (y < 0.156) continue;
        const w = neckTaperW(y, 0.150, yNut, 0.058, 0.043);
        P.push(boxAt('eg_fret', 0, y, 0.0395, w - 0.002, 0.0026, 0.0032, chrome, 0.0006));
    }
    for (const n of [3, 5, 7, 9, 12, 15, 17, 19]) {
        const fr = fretPositions(yNut, scale, 22).find(f => f.n === n);
        if (!fr || fr.y < 0.176) continue;
        const xs = n === 12 ? [-0.011, 0.011] : [0];
        for (const x of xs) P.push(disc('eg_dot', x, fr.y - 0.016, 0.0385, 0.0042, 0.0008, bone, 12));
    }
    P.push(boxAt('eg_nut', 0, yNut, 0.040, 0.045, 0.005, 0.009, bone, 0.001));

    // Compact open-book 3+3 headstock in gloss black with cream tuners.
    const hs = [
        [-0.026, 0.602], [-0.030, 0.612], [-0.038, 0.624], [-0.045, 0.640], [-0.048, 0.664],
        [-0.047, 0.694], [-0.046, 0.724], [-0.046, 0.752], [-0.038, 0.772], [-0.022, 0.782],
        [0.000, 0.786], [0.022, 0.782], [0.038, 0.772], [0.046, 0.752], [0.046, 0.724],
        [0.047, 0.694], [0.048, 0.664], [0.045, 0.640], [0.038, 0.624], [0.030, 0.612], [0.026, 0.602],
    ];
    const hThick = 0.014, zPost = 0.032 + hThick / 2;
    P.push(headstockSlab('eg_head', hs, hThick, 0.032, black, 0.0028));
    addOutlined('eg_truss', [
        [-0.007, 0.610], [-0.010, 0.617], [-0.010, 0.627], [-0.007, 0.634], [0.000, 0.640],
        [0.007, 0.634], [0.010, 0.627], [0.010, 0.617], [0.007, 0.610],
    ], 0.0018, zPost + 0.0006, bone, 0.0006);
    P.push(disc('eg_truss_screw', 0, 0.616, zPost + 0.0022, 0.0017, 0.0008, chrome, 8));
    P.push(disc('eg_truss_screw', 0, 0.631, zPost + 0.0022, 0.0017, 0.0008, chrome, 8));
    const posts = [];
    const zBtn = zPost - 0.0055;
    for (let side = -1; side <= 1; side += 2) {
        for (let i = 0; i < 3; i++) {
            const y = 0.640 + i * 0.041;
            const x = side * (0.022 + i * 0.002);
            const bx = side * (0.050 + i * 0.002);
            posts.push({ side, idx: i, x, y });
            P.push(disc('eg_post', x, y, zPost + 0.0015, 0.0046, 0.012, chrome, 14));
            P.push(disc('eg_bush', x, y, zPost + 0.0004, 0.0074, 0.0022, chrome, 14));
            P.push(boxAt('eg_gear', x + side * 0.014, y, zBtn, 0.012, 0.014, 0.008, chrome, 0.0022));
            P.push(cylinder('eg_stem', [x + side * 0.004, y, zPost - 0.001], [bx - side * 0.005, y, zBtn], 0.0026, chrome, 8));
            P.push(boxAt('eg_btn', bx, y, zBtn, 0.015, 0.021, 0.012, cream, 0.0042));
        }
    }

    // Mint pickguard tucked beside the pickups, with a clean 5-screw layout.
    const pg = [
        [0.030, 0.112], [0.060, 0.112], [0.090, 0.096], [0.112, 0.068], [0.122, 0.038],
        [0.112, 0.012], [0.092, 0.000], [0.068, -0.004], [0.050, 0.014], [0.040, 0.046], [0.032, 0.080],
    ];
    P.push(addOutlined('eg_pickguard', pg, 0.004, 0.0255, guard, 0.0014));
    for (const [x, y] of [[0.104, 0.076], [0.106, 0.034], [0.084, 0.006], [0.050, 0.036], [0.046, 0.086]]) {
        P.push(disc('eg_pgscrew', x, y, 0.0280, 0.0021, 0.0012, chrome, 10));
    }

    // Two chrome humbuckers, tune-o-matic + stopbar, four cream knobs.
    tuneomatic(P, -0.104, chrome, 6, 0.0275, 0.045);
    humbucker(P, 0, 0.070, cream, chrome, dark, { w: 0.073, d: 0.024 });
    humbucker(P, 0, -0.054, cream, chrome, dark, { w: 0.073, d: 0.024 });
    toggle(P, -0.112, 0.166, cream, chrome);
    for (const [x, y] of [[0.106, -0.054], [0.134, -0.086], [0.100, -0.104], [0.070, -0.138]]) {
        P.push(disc('eg_knobskirt', x, y, 0.0325, 0.0135, 0.010, cream, 22));
        P.push(disc('eg_knobbody', x, y, 0.0395, 0.0102, 0.014, cream, 22));
        P.push(disc('eg_knobtop', x, y, 0.0465, 0.0088, 0.002, cream, 22));
        P.push(boxAt('eg_knobmark', x, y + 0.0038, 0.0474, 0.0015, 0.0065, 0.0012, dark, 0));
    }
    P.push(disc('eg_jack', 0.164, -0.180, 0.020, 0.012, 0.016, chrome, 14));

    // Strap buttons at the bass horn tip and tail.
    P.push(disc('eg_strap1', -0.124, 0.236, 0.012, 0.007, 0.012, chrome, 10));
    P.push(disc('eg_strap2', 0.0, -0.258, 0.012, 0.007, 0.012, chrome, 10));

    // Strings: bridge -> nut, then to the 3+3 posts.
    for (let i = 0; i < 6; i++) {
        const xb = -0.0275 + i * 0.011, xn = -0.018 + i * 0.0072;
        const r = 0.0017 - i * 0.00018;
        P.push(cylinder('eg_string', [xb, -0.104, zS], [xn, yNut, zS], r, chrome, 8));
        const side = i < 3 ? -1 : 1;
        const idx3 = i < 3 ? i : 5 - i;
        const post = posts.find(p => p.side === side && p.idx === idx3);
        P.push(cylinder('eg_strhead', [xn, yNut, zS], [post.x, post.y, zPost + 0.0055], r * 0.95, chrome, 8));
        P.push(disc('eg_wrap', post.x, post.y, zPost + 0.0048, r * 2.1, 0.0032, chrome, 8));
    }
    return finishJoin(P, 'ElectricGuitar');
}

function buildAcoustic() {
    const P = [];
    const topMat = texMat('AG_top', '#d8b278', 0.0, 0.42, 'acoustic_top.png');
    const mahog = texMat('AG_mahogany', '#5a2a14', 0.0, 0.35, 'mahogany.png');
    const rose = texMat('AG_rosewood', '#3a2418', 0.0, 0.48, 'fretboard_rosewood.png');
    const maple = texMat('AG_maple', '#d9ad6d', 0.0, 0.4, 'maple_neck.png');
    const chrome = mat('AG_chrome', [0.82, 0.84, 0.86], 1.0, 0.18);
    const bone = mat('AG_bone', [0.92, 0.88, 0.77], 0.0, 0.4);
    const dark = mat('AG_dark', [0.012, 0.009, 0.007], 0.0, 0.7);
    const tort = mat('AG_tortoise', [0.10, 0.045, 0.02], 0.0, 0.3);

    // body
    const half = [
        [0.0, -0.300], [0.148, -0.295], [0.200, -0.238], [0.207, -0.130],
        [0.176, -0.040], [0.150, 0.025], [0.152, 0.095], [0.168, 0.158],
        [0.140, 0.228], [0.072, 0.270], [0.0, 0.276],
    ];
    P.push(outlineBody('ag_body', half, 0.112, mahog, topMat, 0.007));

    // soundhole + rosette
    const zTop = 0.056;
    P.push(disc('ag_soundhole', 0, 0.075, zTop + 0.0006, 0.049, 0.0012, dark, 32));
    for (const [r, m] of [[0.054, bone], [0.060, mahog], [0.065, bone], [0.070, tort]]) {
        P.push(torus('ag_rosette', 0, 0.075, zTop + 0.001, r, 0.0016, m, 48, 6, 'Z'));
    }

    // neck & fretboard
    const yPocket = 0.20, yNut = 0.585, scale = 0.645;
    P.push(taperedPlank('ag_neck', yPocket, yNut, 0.058, 0.044, 0.020, 0.060, mahog, 0.004));
    P.push(taperedPlank('ag_board', 0.040, yNut, 0.060, 0.044, 0.060, 0.067, rose, 0.0015));
    for (const { n, y } of fretPositions(yNut, scale, 20)) {
        if (y < 0.045) continue;
        const w = neckTaperW(y, 0.040, yNut, 0.060, 0.044);
        P.push(boxAt('ag_fret', 0, y, 0.0685, w - 0.002, 0.0028, 0.0032, chrome, 0.0006));
    }
    for (const n of [3, 5, 7, 9, 12, 15, 17]) {
        const fr = fretPositions(yNut, scale, 20).find(f => f.n === n);
        if (!fr) continue;
        const xs = n === 12 ? [-0.011, 0.011] : [0];
        for (const x of xs) P.push(disc('ag_dot', x, fr.y - 0.017, 0.0675, 0.004, 0.0008, bone, 12));
    }
    P.push(boxAt('ag_nut', 0, yNut, 0.071, 0.046, 0.006, 0.010, bone, 0.001));

    // compact open-book 3+3 headstock, face flush with the fretboard
    const hTopZ = 0.061, hThickA = 0.013, zPostA = hTopZ + hThickA / 2;
    const hs = [
        [-0.026, 0.588], [-0.030, 0.598], [-0.038, 0.610], [-0.045, 0.626], [-0.048, 0.650],
        [-0.047, 0.680], [-0.046, 0.710], [-0.046, 0.736], [-0.038, 0.756], [-0.022, 0.766],
        [0.000, 0.772], [0.022, 0.766], [0.038, 0.756], [0.046, 0.736], [0.046, 0.710],
        [0.047, 0.680], [0.048, 0.650], [0.045, 0.626], [0.038, 0.610], [0.030, 0.598], [0.026, 0.588],
    ];
    P.push(headstockSlab('ag_head', hs, hThickA, hTopZ, mahog, 0.0028));
    const agFace = hs.map(([x, y]) => [x * 0.84, 0.66 + (y - 0.66) * 0.90]);
    P.push(addOutlined('ag_headface', agFace, 0.0014, zPostA + 0.0005, rose, 0.0004));
    P.push(addOutlined('ag_truss', [
        [-0.006, 0.596], [-0.008, 0.604], [-0.006, 0.614], [0.000, 0.622],
        [0.006, 0.614], [0.008, 0.604], [0.006, 0.596],
    ], 0.0016, zPostA + 0.0018, bone, 0.0005));
    const agPosts = [];
    const agZBtn = zPostA - 0.0055;
    for (let side = -1; side <= 1; side += 2) {
        for (let i = 0; i < 3; i++) {
            const y = 0.624 + i * 0.041;
            const x = side * (0.022 + i * 0.002);
            const bx = side * (0.050 + i * 0.002);
            agPosts.push({ side, idx: i, x, y });
            P.push(disc('ag_post', x, y, zPostA + 0.0015, 0.0046, 0.012, chrome, 14));
            P.push(disc('ag_bush', x, y, zPostA + 0.0004, 0.0074, 0.0022, chrome, 14));
            P.push(boxAt('ag_gear', x + side * 0.014, y, agZBtn, 0.012, 0.014, 0.008, chrome, 0.0022));
            P.push(cylinder('ag_stem', [x + side * 0.004, y, zPostA - 0.001], [bx - side * 0.005, y, agZBtn], 0.0026, chrome, 8));
            P.push(boxAt('ag_btn', bx, y, agZBtn, 0.015, 0.021, 0.012, bone, 0.0042));
        }
    }

    // bridge, saddle, pins
    P.push(boxAt('ag_bridge', 0, -0.125, zTop + 0.005, 0.175, 0.034, 0.011, rose, 0.004, 0));
    P.push(boxAt('ag_saddle', 0, -0.112, zTop + 0.011, 0.088, 0.004, 0.005, bone, 0.001));
    for (let i = 0; i < 6; i++) {
        const x = -0.032 + i * 0.0128;
        P.push(disc('ag_pin', x, -0.139, zTop + 0.009, 0.0048, 0.010, bone, 10));
        P.push(disc('ag_pindot', x, -0.139, zTop + 0.0145, 0.002, 0.001, dark, 8));
    }
    // tortoise pickguard teardrop
    P.push(addOutlined('ag_pickguard', [
        [0.020, 0.020], [0.085, 0.010], [0.118, -0.040], [0.108, -0.100],
        [0.045, -0.115], [0.030, -0.050], [0.012, -0.005],
    ], 0.003, zTop + 0.002, tort, 0.001));
    // strap button
    P.push(disc('ag_strap', 0, -0.303, 0.025, 0.007, 0.012, chrome, 10));
    P.push(disc('ag_strap_front', -0.112, 0.212, 0.060, 0.007, 0.012, chrome, 10));

    // strings
    const zS = 0.084, bridgeY = -0.118;
    for (let i = 0; i < 6; i++) {
        const xb = -0.030 + i * 0.012, xn = -0.0175 + i * 0.007;
        const r = 0.0018 - i * 0.00018;
        P.push(cylinder('ag_string', [xb, bridgeY, zS], [xn, yNut, zS], r, chrome, 6));
        const side = i < 3 ? -1 : 1;
        const idx3a = i < 3 ? i : 5 - i;
        const post = agPosts.find(p => p.side === side && p.idx === idx3a);
        P.push(cylinder('ag_strpost', [xn, yNut, zS], [post.x, post.y, zPostA + 0.0055], r * 0.9, chrome, 6));
        P.push(disc('ag_wrap', post.x, post.y, zPostA + 0.0048, r * 2.0, 0.0030, chrome, 8));
    }
    return finishJoin(P, 'AcousticGuitar');
}

// ---------------------------------------------------------------- electric bass
function buildBass() {
    const P = [];
    const bodyMat = texMat('BG_body', '#8a4218', 0.0, 0.16, 'bass_sunburst.png');
    const backMat = texMat('BG_back', '#1a0906', 0.0, 0.28, 'mahogany.png');
    const maple = texMat('BG_maple', '#e0b77c', 0.0, 0.36, 'maple_neck.png');
    const rose = texMat('BG_rosewood', '#3a2418', 0.0, 0.46, 'fretboard_rosewood.png');
    const chrome = mat('BG_chrome', [0.84, 0.86, 0.88], 1.0, 0.16);
    const bone = mat('BG_bone', [0.90, 0.86, 0.76], 0.0, 0.35);
    const black = mat('BG_black', [0.022, 0.022, 0.026], 0.0, 0.30);
    const tort = texMat('BG_tort', '#5a2410', 0.0, 0.22, 'tortoise.png');

    // Precision Bass offset body: long bass horn (-X), deeper treble cutaway.
    const body =
    [
        [0.0, -0.252], [0.045, -0.252], [0.090, -0.245], [0.130, -0.224], [0.158, -0.196],
        [0.170, -0.158], [0.170, -0.122], [0.160, -0.088], [0.144, -0.056], [0.130, -0.024],
        [0.127, 0.008], [0.130, 0.040], [0.128, 0.070], [0.121, 0.098], [0.111, 0.122],
        [0.100, 0.138], [0.084, 0.145], [0.068, 0.137], [0.054, 0.125], [0.042, 0.120],
        [0.028, 0.124], [0.0, 0.128], [-0.030, 0.122], [-0.046, 0.130], [-0.058, 0.148],
        [-0.070, 0.176], [-0.084, 0.208], [-0.100, 0.238], [-0.118, 0.258], [-0.134, 0.256],
        [-0.143, 0.242], [-0.143, 0.222], [-0.142, 0.202], [-0.146, 0.178], [-0.154, 0.150],
        [-0.159, 0.118], [-0.158, 0.086], [-0.149, 0.056], [-0.136, 0.026], [-0.128, -0.004],
        [-0.130, -0.036], [-0.144, -0.070], [-0.160, -0.104], [-0.170, -0.138], [-0.169, -0.170],
        [-0.158, -0.200], [-0.134, -0.228], [-0.098, -0.246], [-0.050, -0.252],
    ];
    P.push(outlineLoop('bg_body', body, 0.045, backMat, bodyMat, 0.008, 6));

    // 34" scale maple neck with rosewood board, 20 frets (nut 0.70, saddles -0.164).
    const yPocket = 0.09, yNut = 0.70, scale = 0.864;
    P.push(taperedPlank('bg_neck', yPocket, yNut, 0.062, 0.043, 0.012, 0.036, maple, 0.003));
    P.push(taperedPlank('bg_board', 0.13, yNut, 0.064, 0.043, 0.036, 0.042, rose, 0.0015));
    for (const { n, y } of fretPositions(yNut, scale, 20)) {
        if (y < 0.14) continue;
        const w = neckTaperW(y, 0.13, yNut, 0.064, 0.043);
        P.push(boxAt('bg_fret', 0, y, 0.0435, w - 0.002, 0.0030, 0.0034, chrome, 0.0006));
    }
    for (const n of [3, 5, 7, 9, 12, 15, 17]) {
        const fr = fretPositions(yNut, scale, 20).find(f => f.n === n);
        if (!fr) continue;
        const xs = n === 12 ? [-0.010, 0.010] : [0];
        for (const x of xs) P.push(disc('bg_dot', x, fr.y - 0.019, 0.0425, 0.0042, 0.0008, bone, 12));
    }
    P.push(boxAt('bg_nut', 0, yNut, 0.044, 0.045, 0.006, 0.010, bone, 0.001));

    // Precision-style 4-in-line headstock with rounded tip and short straight tuner edge.
    const bgPosts = [];
    const hThickB = 0.016, zPostB = 0.035 + hThickB / 2, zBtnB = zPostB - 0.0065;
    const hs = [
        [-0.026, 0.702], [-0.036, 0.712], [-0.050, 0.726], [-0.062, 0.746], [-0.068, 0.772],
        [-0.070, 0.802], [-0.070, 0.834], [-0.066, 0.864], [-0.056, 0.890], [-0.040, 0.910],
        [-0.018, 0.922], [0.004, 0.924], [0.026, 0.916], [0.042, 0.900], [0.050, 0.878],
        [0.050, 0.854], [0.044, 0.832], [0.036, 0.812], [0.034, 0.790], [0.038, 0.768],
        [0.042, 0.748], [0.040, 0.728], [0.032, 0.714], [0.026, 0.702],
    ];
    P.push(headstockSlab('bg_head', hs, hThickB, 0.035, maple, 0.0028));
    P.push(disc('bg_plug', 0, 0.720, zPostB + 0.0003, 0.0062, 0.0012, rose, 14));
    P.push(disc('bg_plug2', 0, 0.730, zPostB + 0.0003, 0.0040, 0.0012, rose, 14));
    for (let i = 0; i < 4; i++) {
        const y = 0.734 + i * 0.050;
        const x = -0.018 - i * 0.0045;
        const bx = x - 0.032;
        bgPosts.push({ x, y });
        P.push(disc('bg_post', x, y, zPostB + 0.0015, 0.0054, 0.012, chrome, 14));
        P.push(disc('bg_bush', x, y, zPostB + 0.0004, 0.0086, 0.0022, chrome, 14));
        P.push(boxAt('bg_gear', x - 0.014, y, zBtnB, 0.012, 0.017, 0.009, chrome, 0.0022));
        P.push(cylinder('bg_stem', [x - 0.004, y, zPostB - 0.001], [bx + 0.006, y, zBtnB], 0.0030, chrome, 8));
        P.push(boxAt('bg_btn', bx, y, zBtnB, 0.018, 0.026, 0.014, chrome, 0.0042));
    }
    for (const [tx, ty] of [[0.010, 0.742], [0.012, 0.790]]) {
        P.push(disc('bg_tree', tx, ty, zPostB + 0.0022, 0.0044, 0.0040, chrome, 12));
        P.push(cylinder('bg_treebar', [tx - 0.010, ty, zPostB + 0.0040], [tx + 0.010, ty, zPostB + 0.0040], 0.0018, chrome, 8));
    }

    // Tortoiseshell pickguard wrapping the bass horn and the split pickup.
    const pg = [
        [0.010, 0.120], [0.040, 0.130], [0.070, 0.120], [0.090, 0.100], [0.098, 0.072],
        [0.092, 0.040], [0.084, 0.008], [0.086, -0.024], [0.100, -0.052], [0.112, -0.084],
        [0.104, -0.112], [0.082, -0.126], [0.054, -0.120], [0.034, -0.102], [0.026, -0.074],
        [0.030, -0.044], [0.042, -0.016], [0.048, 0.016], [0.046, 0.050], [0.034, 0.084], [0.018, 0.106],
    ];
    P.push(addOutlined('bg_pickguard', pg, 0.004, 0.0255, tort, 0.0014));
    for (const [x, y] of [[0.074, 0.106], [0.084, 0.052], [0.078, -0.010], [0.092, -0.080], [0.052, -0.104], [0.036, 0.080]]) {
        P.push(disc('bg_pgscrew', x, y, 0.0280, 0.0022, 0.0012, chrome, 10));
    }

    // Split-coil pickup: bass side nearer the neck, treble side nearer the bridge.
    const halves = [[-0.030, -0.020], [0.030, -0.040]];
    for (const [cx, cy] of halves) {
        P.push(boxAt('bg_pick', cx, cy, 0.0325, 0.058, 0.020, 0.010, black, 0.0045));
        for (let i = 0; i < 4; i++) {
            P.push(disc('bg_pole', cx - 0.018 + i * 0.012, cy, 0.0376, 0.0031, 0.0012, chrome, 10));
        }
    }
    // Chrome control plate with two knurled knobs on the lower treble bout.
    const plate = [
        [0.088, -0.120], [0.110, -0.124], [0.130, -0.138], [0.136, -0.162], [0.126, -0.186],
        [0.102, -0.194], [0.084, -0.180], [0.080, -0.154], [0.082, -0.132],
    ];
    P.push(addOutlined('bg_plate', plate, 0.0035, 0.0250, chrome, 0.0012, 6, true));
    for (const [x, y] of [[0.100, -0.142], [0.112, -0.172]]) {
        P.push(disc('bg_knobbase', x, y, 0.0335, 0.0135, 0.010, chrome, 22));
        P.push(disc('bg_knobbody', x, y, 0.0405, 0.0112, 0.014, chrome, 22));
        P.push(disc('bg_knobtop', x, y, 0.0480, 0.0094, 0.003, chrome, 22));
        P.push(boxAt('bg_knobmark', x, y + 0.0040, 0.0496, 0.0016, 0.0070, 0.0012, black, 0));
    }

    // Vintage bridge: base plate, side lips, four threaded saddles and intonation screws.
    P.push(boxAt('bg_bridge', 0.0, -0.172, 0.0280, 0.092, 0.050, 0.006, chrome, 0.0022));
    for (const sx of [-0.047, 0.047]) {
        P.push(boxAt('bg_bridgelip', sx, -0.172, 0.0310, 0.005, 0.050, 0.008, chrome, 0.0018));
    }
    for (let i = 0; i < 4; i++) {
        const x = -0.030 + i * 0.020;
        P.push(boxAt('bg_saddle', x, -0.164, 0.0365, 0.011, 0.025, 0.010, chrome, 0.0022));
        P.push(cylinder('bg_intscrew', [x, -0.182, 0.0310], [x, -0.194, 0.0310], 0.0020, chrome, 8));
    }
    // angled side output jack
    P.push(cylinder('bg_jack', [0.150, -0.152, 0.0], [0.178, -0.162, 0.0], 0.009, chrome, 14));
    P.push(cylinder('bg_jacktip', [0.150, -0.152, 0.0], [0.166, -0.157, 0.0], 0.011, chrome, 14));
    // strap buttons: bass horn tip and tail
    P.push(disc('bg_strap1', -0.124, 0.254, 0.012, 0.007, 0.012, chrome, 10));
    P.push(disc('bg_strap2', 0.0, -0.250, 0.012, 0.007, 0.012, chrome, 10));

    // Strings: bridge to nut, then to the four bass tuner posts.
    const bridgeY = -0.164, zS = 0.052;
    for (let i = 0; i < 4; i++) {
        const xb = -0.030 + i * 0.020, xn = -0.015 + i * 0.010;
        const r = 0.0026 - i * 0.00028;
        P.push(cylinder('bg_string', [xb, bridgeY, zS], [xn, yNut, zS], r, chrome, 8));
        const post = bgPosts[3 - i];
        P.push(cylinder('bg_strhead', [xn, yNut, zS], [post.x, post.y, zPostB + 0.0055], r * 0.95, chrome, 8));
        P.push(disc('bg_wrap', post.x, post.y, zPostB + 0.0048, r * 2.1, 0.0032, chrome, 8));
    }
    return finishJoin(P, 'ElectricBass');
}

function buildDrums() {
    const P = [];
    const wrap = texMat('DR_wrap', '#0c3a40', 0.0, 0.18, 'drum_teal_sparkle.png');
    const head = texMat('DR_head', '#e2ded2', 0.0, 0.55, 'drum_head.png');
    const chrome = mat('DR_chrome', [0.82, 0.84, 0.86], 1.0, 0.16);
    const brass = mat('DR_brass', [0.72, 0.54, 0.22], 1.0, 0.26);
    const black = mat('DR_black', [0.03, 0.03, 0.035], 0.0, 0.5);
    const vinyl = mat('DR_vinyl', [0.045, 0.045, 0.05], 0.0, 0.42);
    const white = mat('DR_logo', [0.88, 0.86, 0.80], 0.0, 0.45);

    function drum(prefix, cx, cy, cz, radius, depth, axis, wrapMat, shellMat = null, opts = {}) {
        const parts = [];
        const shellMatUse = shellMat || wrapMat;
        // shell: cylinder along Z then rotate
        bpy.ops.mesh.primitive_cylinder_add({ vertices: 40, radius: radius, depth: depth, location: [0, 0, 0] });
        const shell = C.active_object;
        shell.name = prefix + '_shell';
        // cylindrical UVs for wrap
        const me = shell.data;
        let uv = me.uv_layers.get('UVMap') || me.uv_layers.new({ name: 'UVMap' });
        for (const poly of me.polygons) {
            for (let i = 0; i < poly.loop_total; i++) {
                const li = poly.loop_start + i;
                const co = me.vertices[me.loops[li].vertex_index].co;
                const ang = Math.atan2(co.y, co.x) / (Math.PI * 2) + 0.5;
                uv.data[li].uv = [ang * 2.0, co.z / depth * 1.0 + 0.5];
            }
        }
        shell.data.materials.clear();
        shell.data.materials.append(shellMatUse);
        for (const p of shell.data.polygons) p.use_smooth = true;
        if (axis === 'Y') shell.rotation_euler = [Math.PI / 2, 0, 0];
        else if (axis === 'X') shell.rotation_euler = [0, Math.PI / 2, 0];
        shell.location = [cx, cy, cz];
        bpy.ops.object.transform_apply({ location: true, rotation: true, scale: false });
        parts.push(shell);

        // heads at both ends along axis
        for (const s of [-1, 1]) {
            if (opts.singleHead && s === -1) continue;
            let pos, rot;
            if (axis === 'Z') { pos = [cx, cy, cz + s * (depth / 2 - 0.002)]; rot = [0, 0, 0]; }
            else if (axis === 'Y') { pos = [cx, cy + s * (depth / 2 - 0.002), cz]; rot = [Math.PI / 2, 0, 0]; }
            else { pos = [cx + s * (depth / 2 - 0.002), cy, cz]; rot = [0, Math.PI / 2, 0]; }
            bpy.ops.mesh.primitive_cylinder_add({ vertices: 40, radius: radius - 0.012, depth: 0.006, location: pos, rotation: rot });
            const hd = C.active_object;
            hd.name = prefix + '_head';
            hd.data.materials.clear(); hd.data.materials.append(head);
            planarUV(hd, -radius, radius, -radius, radius);
            for (const p of hd.data.polygons) p.use_smooth = true;
            parts.push(hd);

            // hoop (torus)
            const hr = radius + 0.006;
            let tor;
            if (axis === 'Z') tor = torus(prefix + '_hoop', cx, cy, cz + s * (depth / 2 - 0.008), hr, 0.0075, chrome, 40, 8, 'Z');
            else if (axis === 'Y') tor = torus(prefix + '_hoop', cx, cy + s * (depth / 2 - 0.008), cz, hr, 0.0075, chrome, 40, 8, 'Y');
            else tor = torus(prefix + '_hoop', cx + s * (depth / 2 - 0.008), cy, cz, hr, 0.0075, chrome, 40, 8, 'X');
            parts.push(tor);

            // lugs around circumference (8)
            const nLug = 8;
            for (let i = 0; i < nLug; i++) {
                const a = (i + 0.5) / nLug * Math.PI * 2;
                const off = s * (depth / 2 - 0.05);
                if (axis === 'Z') {
                    const lx = cx + (radius + 0.007) * Math.cos(a), ly = cy + (radius + 0.007) * Math.sin(a);
                    // small block aligned tangent
                    bpy.ops.mesh.primitive_cube_add({ size: 1, location: [lx, ly, cz + off] });
                    const lug = C.active_object; lug.name = prefix + '_lug';
                    lug.scale = [0.010, 0.024, 0.040]; lug.rotation_euler = [0, 0, a];
                    bpy.ops.object.transform_apply({ location: false, rotation: false, scale: true });
                    lug.data.materials.clear(); lug.data.materials.append(chrome);
                    parts.push(lug);
                } else if (axis === 'Y') {
                    const lx = cx + (radius + 0.007) * Math.cos(a), lz = cz + (radius + 0.007) * Math.sin(a);
                    bpy.ops.mesh.primitive_cube_add({ size: 1, location: [lx, cy + off, lz] });
                    const lug = C.active_object; lug.name = prefix + '_lug';
                    lug.scale = [0.024, 0.040, 0.010]; lug.rotation_euler = [0, -a, 0];
                    bpy.ops.object.transform_apply({ location: false, rotation: false, scale: true });
                    lug.data.materials.clear(); lug.data.materials.append(chrome);
                    parts.push(lug);
                }
            }
        }
        return parts;
    }

    // --- kick drum (axis Y: front head toward -Y audience, batter head +Y toward drummer)
    const kickC = [0, -0.62, 0.295];
    P.push(...drum('kick', kickC[0], kickC[1], kickC[2], 0.275, 0.42, 'Y', wrap));
    // kick front head ring (port ring / logo)
    P.push(torus('kick_ring', 0, -0.837, 0.295, 0.115, 0.006, chrome, 32, 8, 'Y'));
    P.push(cylinder('kick_ring2', [0, -0.833, 0.295], [0, -0.838, 0.295], 0.10, wrap, 32));
    // need disc along Y: replace via cylinder
    // kick spurs
    for (const sx of [-1, 1]) {
        P.push(cylinder('kick_spur', [sx * 0.25, -0.56, 0.28], [sx * 0.36, -0.52, 0.0], 0.008, chrome, 10));
        P.push(disc('kick_spurfoot', sx * 0.36, -0.52, 0.012, 0.018, 0.02, black, 10));
    }
    // kick pedal is exported as separate nodes so Godot can animate it:
    // KickPedal (footboard) and KickBeater (shaft, felt head, axle)
    const Pped = [], Pbt = [];
    Pped.push(boxAt('kick_pedal_board', -0.10, -0.22, 0.035, 0.095, 0.30, 0.025, black, 0.006));
    Pped.push(cylinder('kick_pedal_hinge', [-0.145, -0.075, 0.030], [-0.055, -0.075, 0.030], 0.009, chrome, 12));
    Pbt.push(cylinder('kick_beater', [-0.10, -0.36, 0.045], [-0.10, -0.349, 0.250], 0.007, chrome, 10));
    Pbt.push(cylinder('kick_beaterhead', [-0.10, -0.363, 0.255], [-0.10, -0.335, 0.255], 0.032, black, 20));
    Pbt.push(cylinder('kick_axle', [-0.16, -0.36, 0.07], [-0.04, -0.36, 0.07], 0.008, chrome, 10));

    // --- snare (drummer left +X, just left of centre; raised to clear the kick shell)
    const sx = 0.10, sy = -0.38, scz = 0.65;
    P.push(...drum('snare', sx, sy, scz, 0.178, 0.14, 'Z', wrap, chrome));
    P.push(cylinder('snare_post', [sx, sy, scz - 0.07], [sx, sy, 0.16], 0.010, chrome, 12));
    for (let i = 0; i < 3; i++) {
        const a = i / 3 * Math.PI * 2 + 0.4;
        P.push(cylinder('snare_leg', [sx, sy, 0.18], [sx + 0.17 * Math.cos(a), sy + 0.17 * Math.sin(a), 0.01], 0.008, chrome, 10));
    }
    P.push(disc('snare_basket', sx, sy, scz - 0.075, 0.09, 0.02, chrome, 20));

    // --- rack tom mounted over kick
    P.push(...drum('tom1', 0.04, -0.60, 0.84, 0.152, 0.21, 'Z', wrap));
    P.push(cylinder('tom_arm', [0.04, -0.57, 0.72], [0.02, -0.64, 0.57], 0.010, chrome, 10));
    P.push(cylinder('tom_post', [0.04, -0.57, 0.68], [0.04, -0.57, 0.75], 0.012, chrome, 10));

    // --- floor tom (drummer right -X, beside hip)
    const fx = -0.60, fy = -0.02;
    P.push(...drum('tom2', fx, fy, 0.41, 0.203, 0.38, 'Z', wrap));
    for (let i = 0; i < 3; i++) {
        const a = i / 3 * Math.PI * 2 + 0.9;
        P.push(cylinder('ft_leg', [fx + 0.215 * Math.cos(a), fy + 0.215 * Math.sin(a), 0.50],
            [fx + 0.225 * Math.cos(a), fy + 0.225 * Math.sin(a), 0.0], 0.008, chrome, 10));
        P.push(disc('ft_foot', fx + 0.225 * Math.cos(a), fy + 0.225 * Math.sin(a), 0.012, 0.014, 0.02, black, 10));
    }
    for (let i = 0; i < 3; i++) {
        const a = i / 3 * Math.PI * 2 + 0.9;
        P.push(boxAt('ft_bracket', fx + 0.21 * Math.cos(a), fy + 0.21 * Math.sin(a), 0.50, 0.03, 0.03, 0.05, chrome, 0.004));
    }

    // --- hi-hat stand (drummer left +X), outboard of the snare for a crossed right hand
    const hh = [0.38, -0.50, 0.0];
    P.push(cylinder('hh_post', [hh[0], hh[1], 0.03], [hh[0], hh[1], 0.84], 0.012, chrome, 12));
    P.push(cylinder('hh_rod', [hh[0], hh[1], 0.84], [hh[0], hh[1], 0.92], 0.005, chrome, 8));
    for (let i = 0; i < 3; i++) {
        const a = i / 3 * Math.PI * 2 + 0.2;
        P.push(cylinder('hh_leg', [hh[0], hh[1], 0.22], [hh[0] + 0.20 * Math.cos(a), hh[1] + 0.20 * Math.sin(a), 0.01], 0.009, chrome, 10));
    }
    P.push(boxAt('hh_pedal', hh[0], hh[1] + 0.19, 0.035, 0.09, 0.28, 0.022, black, 0.006));
    P.push(boxAt('hh_pedalplate', hh[0], hh[1] + 0.06, 0.07, 0.05, 0.16, 0.12, black, 0.006));
    P.push(cymbal('hh_bottom', hh[0], hh[1], 0.842, 0.178, brass, 0.018));
    P.push(cymbal('hh_top', hh[0], hh[1], 0.864, 0.178, brass, 0.018));
    P.push(cylinder('hh_clutch', [hh[0], hh[1], 0.866], [hh[0], hh[1], 0.925], 0.007, chrome, 10));

    // --- crash cymbal (front-left +X, high), outboard of the hi-hat stand
    const cr = [0.62, -0.70, 1.26];
    P.push(cylTiltedCymbal('crash', cr[0], cr[1], cr[2], 0.205, brass, 16));
    P.push(cylinder('crash_post', [cr[0], cr[1], 0.03], [cr[0], cr[1], cr[2] + 0.02], 0.011, chrome, 12));
    P.push(cylinder('crash_tilt', [cr[0], cr[1], cr[2] - 0.01], [cr[0], cr[1], cr[2] + 0.04], 0.006, chrome, 8));
    for (let i = 0; i < 3; i++) {
        const a = i / 3 * Math.PI * 2 + 1.1;
        P.push(cylinder('crash_leg', [cr[0], cr[1], 0.24], [cr[0] + 0.20 * Math.cos(a), cr[1] + 0.20 * Math.sin(a), 0.01], 0.008, chrome, 10));
    }

    // --- ride cymbal (right-front -X, above floor tom)
    const rd = [-0.68, -0.22, 1.05];
    P.push(cylTiltedCymbal('ride', rd[0], rd[1], rd[2], 0.254, brass, -12));
    P.push(cylinder('ride_post', [rd[0], rd[1], 0.03], [rd[0], rd[1], rd[2] + 0.02], 0.011, chrome, 12));
    P.push(cylinder('ride_tilt', [rd[0], rd[1], rd[2] - 0.01], [rd[0], rd[1], rd[2] + 0.04], 0.006, chrome, 8));
    for (let i = 0; i < 3; i++) {
        const a = i / 3 * Math.PI * 2 + 1.7;
        P.push(cylinder('ride_leg', [rd[0], rd[1], 0.24], [rd[0] + 0.20 * Math.cos(a), rd[1] + 0.20 * Math.sin(a), 0.01], 0.008, chrome, 10));
    }

    // --- throne (drummer seat at origin-ish)
    const tx = 0.0, ty = 0.08, seatY = 0.48;
    P.push(disc('throne_seat', tx, ty, seatY - 0.035, 0.19, 0.07, vinyl, 32));
    P.push(disc('throne_seat_top', tx, ty, seatY + 0.002, 0.185, 0.012, vinyl, 32));
    P.push(cylinder('throne_post', [tx, ty, seatY - 0.07], [tx, ty, 0.10], 0.018, chrome, 14));
    P.push(cylinder('throne_post2', [tx, ty, 0.10], [tx, ty, 0.22], 0.026, chrome, 14));
    for (let i = 0; i < 3; i++) {
        const a = i / 3 * Math.PI * 2 + 0.5;
        P.push(cylinder('throne_leg', [tx, ty, 0.16], [tx + 0.19 * Math.cos(a), ty + 0.19 * Math.sin(a), 0.01], 0.010, chrome, 10));
        P.push(disc('throne_foot', tx + 0.19 * Math.cos(a), ty + 0.19 * Math.sin(a), 0.012, 0.016, 0.02, black, 10));
    }

    return {
        kit: finishJoin(P, 'DrumSet'),
        pedal: finishJoin(Pped, 'KickPedal'),
        beater: finishJoin(Pbt, 'KickBeater'),
    };
}

function cylTiltedCymbal(name, x, y, z, radius, material, tiltXDeg) {
    const ob = cymbal(name, 0, 0, 0, radius, material, 0.024);
    ob.rotation_euler = [tiltXDeg * Math.PI / 180, 0, 0];
    ob.location = [x, y, z];
    setActive(ob);
    bpy.ops.object.transform_apply({ location: true, rotation: true, scale: false });
    return ob;
}

if (which === 'drums') {
    C.scene.frame_set(1);
    const parts = buildDrums();
    const out = await ba.export.glb({ path: 'assets/instruments/DrumSet.glb', objects: [parts.kit.name, parts.pedal.name, parts.beater.name] });
    return {
        name: 'DrumSet',
        polys: parts.kit.data.polygons.length + parts.pedal.data.polygons.length + parts.beater.data.polygons.length,
        verts: parts.kit.data.vertices.length + parts.pedal.data.vertices.length + parts.beater.data.vertices.length,
        mats: parts.kit.data.materials.length,
        out,
    };
}
let fn;
if (which === 'electric') fn = buildElectric;
else if (which === 'acoustic') fn = buildAcoustic;
else if (which === 'bass') fn = buildBass;
else throw new Error('unknown instrument ' + which);

const ob = fn();
const b = ob.bound_box ? null : null;
C.scene.frame_set(1);
const out = await ba.export.glb({ path: `assets/instruments/${ob.name}.glb`, objects: [ob.name] });
return { name: ob.name, polys: ob.data.polygons.length, verts: ob.data.vertices.length, mats: ob.data.materials.length, out };
