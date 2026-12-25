import bpy from 'bpy';
import { D, C, mat, planarUV, cylinder, setActive, extrudeShape } from './lib.js';
import {
    texMat, outlineLoop, flatShape, disc, boxAt, fretPositions, neckTaperW,
    taperedPlank, headstockSlab, finishJoin, catmullLoop, bindingLoop, strapButton,
} from './instrument_lib.js';

const { which, style } = params;

// Start every build from an empty file so names never collide across variants.
for (const ob of Array.from(D.objects)) D.objects.remove(ob);
for (const me of Array.from(D.meshes)) D.meshes.remove(me);
for (const cu of Array.from(D.curves)) D.curves.remove(cu);
for (const ma of Array.from(D.materials)) D.materials.remove(ma);
for (const im of Array.from(D.images)) D.images.remove(im);

function addOutlined(P, name, ctrl, thickness, zCenter, material, bevelDepth = 0.0014, sharp = false) {
    const loop = sharp ? ctrl.map(p => p.slice()) : catmullLoop(ctrl, 6);
    const ob = extrudeShape(name, loop, thickness, material, bevelDepth, 4);
    ob.location[2] = zCenter;
    setActive(ob);
    bpy.ops.object.transform_apply({ location: true, rotation: false, scale: false });
    planarUV(ob, -0.25, 0.25, -0.35, 0.25);
    P.push(ob);
    return ob;
}

// Thin rim underlay that reads as cream body binding from the front.
function addBinding(P, outline, material, scale = 1.010, cy = -0.015, sharp = false) {
    const rim = outline.map(([x, y]) => [x * scale, cy + (y - cy) * scale]);
    P.push(outlineLoop('binding', rim, 0.040, material, material, 0.008, 5, sharp));
}

// ---- shared instrument hardware -------------------------------------------

function addNeck(P, M, cfg) {
    const g = !cfg.isBass;
    const n = g
        ? { yPocket: 0.12, yNut: 0.60, scale: 0.705, frets: 21, wA: 0.056, wB: 0.043, nb: 0.006, nt: 0.032, bStart: 0.160, bwA: 0.058, bwB: 0.043, bb: 0.032, bt: 0.038, fz: 0.0395, fh: 0.0032, fd: 0.0026, dz: 0.0385, dr: 0.004, dy: 0.016, nw: 0.045, nd: 0.005, nz: 0.040, nh: 0.009, dots: [3, 5, 7, 9, 12, 15, 17, 19], x12: [-0.011, 0.011] }
        : { yPocket: 0.09, yNut: 0.70, scale: 0.864, frets: 20, wA: 0.062, wB: 0.043, nb: 0.012, nt: 0.036, bStart: 0.130, bwA: 0.064, bwB: 0.043, bb: 0.036, bt: 0.042, fz: 0.0435, fh: 0.0034, fd: 0.0030, dz: 0.0425, dr: 0.0042, dy: 0.019, nw: 0.045, nd: 0.006, nz: 0.044, nh: 0.010, dots: [3, 5, 7, 9, 12, 15, 17], x12: [-0.010, 0.010] };
    P.push(taperedPlank('neck', n.yPocket, n.yNut, n.wA, n.wB, n.nb, n.nt, M.maple, 0.003));
    P.push(taperedPlank('board', n.bStart, n.yNut, n.bwA, n.bwB, n.bb, n.bt, cfg.boardMat, 0.0015));
    for (const { n: num, y } of fretPositions(n.yNut, n.scale, n.frets)) {
        if (y < n.bStart + 0.005) continue;
        const w = neckTaperW(y, n.bStart, n.yNut, n.bwA, n.bwB);
        P.push(boxAt('fret', 0, y, n.fz, w - 0.002, n.fd, n.fh, M.chrome, 0.0006));
    }
    for (const num of n.dots) {
        const fr = fretPositions(n.yNut, n.scale, n.frets).find(f => f.n === num);
        if (!fr || fr.y < n.bStart + 0.02) continue;
        const xs = num === 12 ? n.x12 : [0];
        for (const x of xs) P.push(disc('dot', x, fr.y - n.dy, n.dz, n.dr, 0.0008, cfg.dotMat, 12));
    }
    P.push(boxAt('nut', 0, n.yNut, n.nz, n.nw, n.nd, n.nh, M.bone, 0.001));
    return n;
}

function buildHeadstock(P, M, cfg, neck) {
    const h = cfg.head;
    const nStr = cfg.isBass ? 4 : 6;
    const zPost = h.z + h.thick / 2;
    const ft = h.fit || { ny: 0, sy: 1, sx: 1 };
    const fx = x => x * ft.sx, fy = y => ft.ny + (y - ft.ny) * ft.sy;
    const outline = h.outline.map(([x, y]) => [fx(x), fy(y)]);
    P.push(headstockSlab('head', outline, h.thick, h.z, h.mat || M.maple, 0.0028, !!h.sharp));
    if (h.plug) {
        P.push(disc('plug', 0, neck.yNut + 0.022, zPost + 0.0003, 0.0062, 0.0012, M.rose, 14));
        P.push(disc('plug2', 0, neck.yNut + 0.032, zPost + 0.0003, 0.0040, 0.0012, M.rose, 14));
    }
    if (h.truss && typeof h.truss === 'object') {
        const tc = h.truss;
        const cx = fx(tc.x || 0), y0 = fy(neck.yNut + (tc.dy || 0.010)), y1 = fy(neck.yNut + (tc.dy || 0.010) + (tc.l || 0.032));
        const len = y1 - y0, w = (tc.w || 0.022) * ft.sx;
        const pts = [
            [cx - w * 0.34, y0], [cx - w * 0.46, y0 + len * 0.26], [cx - w * 0.50, y0 + len * 0.70],
            [cx - w * 0.34, y1], [cx, y1 + 0.006 * ft.sy], [cx + w * 0.34, y1], [cx + w * 0.50, y0 + len * 0.70],
            [cx + w * 0.46, y0 + len * 0.26], [cx + w * 0.34, y0],
        ];
        addOutlined(P, 'truss', pts, 0.0018, zPost + 0.0005, tc.mat || M.dark, 0.0006);
        P.push(disc('truss_screw', cx, y0 + 0.007, zPost + 0.0022, 0.0017, 0.0008, M.chrome, 8));
        P.push(disc('truss_screw', cx, y1 - 0.003, zPost + 0.0022, 0.0017, 0.0008, M.chrome, 8));
    }
    if (h.face) {
        P.push(headstockSlab('headface', h.face.map(([x, y]) => [fx(x), fy(y)]), 0.0012, zPost + 0.0004, h.faceMat || M.rose, 0.0004, !!h.sharp));
    }
    const posts = [];
    const btnMat = h.btnMat || M.chrome;
    const btnX = cfg.isBass ? 0.018 : 0.015;
    const btnY = cfg.isBass ? 0.026 : 0.021;
    const btnZ = cfg.isBass ? 0.014 : 0.012;
    const zBtn = zPost - (cfg.isBass ? 0.0065 : 0.0055);
    const postR = cfg.isBass ? 0.0054 : 0.0046;
    const bushR = cfg.isBass ? 0.0086 : 0.0074;
    function tuner(x, y, side, bx, idx = -1) {
        posts.push({ x, y, side, idx });
        P.push(disc('post', x, y, zPost + 0.0015, postR, 0.012, M.chrome, 14));
        P.push(disc('bush', x, y, zPost + 0.0004, bushR, 0.0022, h.bushMat || M.chrome, 14));
        P.push(boxAt('gear', x + side * 0.014, y, zBtn, 0.012, btnY * 0.68, btnZ * 0.72, M.chrome, 0.0022));
        P.push(cylinder('stem', [x + side * (bushR * 0.5), y, zPost - 0.001], [bx - side * (btnX * 0.36), y, zBtn], cfg.isBass ? 0.0030 : 0.0026, h.btnMat === M.chrome || h.btnMetal ? M.chrome : (h.stemMat || M.chrome), 8));
        P.push(boxAt('btn', bx, y, zBtn, btnX, btnY, btnZ, h.btnMat || M.chrome, 0.0042));
    }
    if (h.kind === 'inline') {
        const side = h.side || -1;
        const btnOut = h.btnOut || (cfg.isBass ? 0.031 : 0.029);
        for (let i = 0; i < nStr; i++) {
            const yo = h.y0 + i * h.dy, xo = h.x0 + i * h.dx;
            tuner(fx(xo), fy(yo), side, fx(xo + side * btnOut));
        }
    } else {
        const per = h.per;
        for (let side = -1; side <= 1; side += 2) {
            for (let i = 0; i < per; i++) {
                const yo = h.y0 + i * h.dy;
                const xo = side * (h.x0 + i * h.dx), bxo = side * (h.bx0 + i * h.dx);
                tuner(fx(xo), fy(yo), side, fx(bxo), i);
            }
        }
    }
    for (const tree of h.trees || []) {
        const tx = fx(tree[0]), ty = fy(tree[1]);
        P.push(disc('tree', tx, ty, zPost + 0.0022, 0.0044, 0.0040, M.chrome, 12));
        P.push(cylinder('treebar', [tx - 0.010, ty, zPost + 0.0040], [tx + 0.010, ty, zPost + 0.0040], 0.0018, M.chrome, 8));
    }
    // Strings: bridge -> nut, then fan out to the tuner posts.
    const zS = cfg.zString;
    for (let i = 0; i < nStr; i++) {
        const xb = cfg.isBass ? -0.030 + i * 0.020 : -0.0275 + i * 0.011;
        const xn = cfg.isBass ? -0.015 + i * 0.010 : -0.018 + i * 0.0072;
        const r = cfg.isBass ? 0.0026 - i * 0.00028 : 0.0017 - i * 0.00018;
        P.push(cylinder('string', [xb, cfg.bridgeY, zS], [xn, neck.yNut, zS], r, M.chrome, 8));
        let post;
        if (h.kind === 'inline') post = posts[nStr - 1 - i];
        else {
            const side = i < h.per ? -1 : 1;
            const idx = i < h.per ? i : 2 * h.per - 1 - i;
            post = posts.find(p => p.side === side && p.idx === idx);
        }
        P.push(cylinder('strhead', [xn, neck.yNut, zS], [post.x, post.y, zPost + 0.0055], r * 0.95, M.chrome, 8));
        P.push(disc('wrap', post.x, post.y, zPost + 0.0048, r * 2.1, 0.0032, M.chrome, 8));
    }
    return zPost;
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
    const w = opts.w || 0.072;
    const d = opts.d || 0.022;
    if (opts.ring !== false) {
        P.push(boxAt('hb_ring', cx, cy, 0.0286, w + 0.020, d + 0.014, 0.0040, ringMat, 0.0018));
    }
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

function bassPickup(P, cx, cy, ringMat, coverMat, opts = {}) {
    const w = opts.w || 0.092;
    const d = opts.d || 0.034;
    if (opts.ring !== false) P.push(boxAt('bp_ring', cx, cy, 0.0286, w + 0.008, d + 0.008, 0.0040, ringMat, 0.0018));
    P.push(boxAt('bp_cover', cx, cy, 0.0338, w, d, 0.0115, coverMat, 0.0042));
    if (opts.poles) {
        for (let i = 0; i < 4; i++) {
            const lx = (i - 1.5) * (w * 0.66 / 3);
            P.push(disc('bp_pole', cx + lx, cy, 0.0398, 0.0032, 0.0010, opts.poles, 10));
        }
    }
}

function jazzPickup(P, cx, cy, coverMat, poleMat) {
    P.push(boxAt('jp_base', cx, cy, 0.0286, 0.080, 0.023, 0.0034, coverMat, 0.0015));
    P.push(boxAt('jp_cover', cx, cy, 0.0334, 0.074, 0.019, 0.0100, coverMat, 0.0040));
    for (let i = 0; i < 4; i++) {
        const lx = (i - 1.5) * 0.0165;
        P.push(disc('jp_pole', cx + lx, cy, 0.0388, 0.0031, 0.0010, poleMat, 10));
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
    for (let i = 0; i < n; i++) {
        const x = -span + i * (2 * span / (n - 1));
        P.push(cylinder('str_tail', [x, bridgeY - 0.004, 0.0435], [x, stopY, 0.042], 0.0015, chrome, 6));
    }
    return stopY;
}

function teleBridge(P, bridgeY, M) {
    P.push(boxAt('tb_plate', 0, bridgeY, 0.029, 0.096, 0.052, 0.006, M.chrome, 0.0022));
    for (const sx of [-0.050, 0.050]) P.push(boxAt('tb_lip', sx, bridgeY, 0.036, 0.005, 0.052, 0.012, M.chrome, 0.0020));
    for (let i = 0; i < 3; i++) {
        const x = -0.024 + i * 0.024;
        P.push(boxAt('tb_saddle', x, bridgeY - 0.004, 0.0375, 0.020, 0.016, 0.009, M.brass, 0.003));
    }
    P.push(boxAt('tb_pickup', 0, bridgeY + 0.015, 0.0320, 0.068, 0.020, 0.010, M.black, 0.0045, -0.10));
    for (let i = 0; i < 6; i++) {
        const lx = (i - 2.5) * 0.0098;
        P.push(disc('tb_pole', lx, bridgeY + 0.015, 0.0382, 0.0028, 0.0012, M.chrome, 10));
    }
}

function threePointBridge(P, bridgeY, M, n, span) {
    P.push(boxAt('tp_plate', 0, bridgeY - 0.008, 0.0290, span * 2 + 0.058, 0.056, 0.006, M.chrome, 0.0025));
    for (const [sx, sy] of [[-span - 0.020, bridgeY - 0.026], [span + 0.020, bridgeY - 0.026], [0, bridgeY + 0.014]]) {
        P.push(disc('tp_post', sx, sy, 0.0355, 0.008, 0.014, M.chrome, 14));
    }
    for (let i = 0; i < n; i++) {
        const x = -span + i * (2 * span / (n - 1));
        P.push(boxAt('tp_saddle', x, bridgeY, 0.0360, 0.010, 0.028, 0.010, M.chrome, 0.0024));
    }
}

function fHoles(P, x, y0, y1, darkMat, mirror = false, z = 0.0228) {
    // Smooth S-curved f-hole ribbon with round eyes at each end.
    const n = 16, left = [], right = [];
    const bow = mirror ? -1 : 1;
    const center = t => [x + bow * 0.013 * Math.sin((t - 0.5) * Math.PI * 1.25), y0 + (y1 - y0) * t];
    for (let i = 0; i < n; i++) {
        const t = i / (n - 1);
        const [cx, cy] = center(t);
        const w = 0.0024 + 0.0072 * Math.pow(Math.sin(Math.PI * t), 0.55);
        const [cx2, cy2] = center(Math.min(1, t + 0.015));
        const [cx0, cy0] = center(Math.max(0, t - 0.015));
        const tx = cx2 - cx0, ty = cy2 - cy0, tl = Math.hypot(tx, ty) || 1;
        const nx = -ty / tl, ny = tx / tl;
        left.push([cx + nx * w, cy + ny * w]);
        right.push([cx - nx * w, cy - ny * w]);
    }
    const loop = left.concat(right.reverse());
    const ob = extrudeShape('fhole', loop, 0.0016, darkMat, 0.0005, 2);
    ob.location[2] = z;
    setActive(ob);
    bpy.ops.object.transform_apply({ location: true, rotation: false, scale: false });
    P.push(ob);
    for (const t of [0, 1]) {
        const [cx, cy] = center(t);
        P.push(disc('fhole_eye', cx, cy, z, 0.0084, 0.0016, darkMat, 16));
    }
    const [mx, my] = center(0.5);
    P.push(boxAt('fhole_nick', mx + bow * 0.008, my, z, 0.012, 0.0030, 0.0016, darkMat, 0, bow * 0.55));
}

// ---- material sets --------------------------------------------------------

function guitarMats(topTex, guardColor) {
    return {
        top: texMat('EG_top', '#c87a2c', 0.0, 0.18, topTex),
        back: texMat('EG_back', '#2a150a', 0.0, 0.32, 'mahogany.png'),
        maple: texMat('EG_maple', '#e0b77c', 0.0, 0.36, 'maple_neck.png'),
        rose: texMat('EG_rosewood', '#3a2418', 0.0, 0.46, 'fretboard_rosewood.png'),
        chrome: mat('EG_chrome', [0.84, 0.86, 0.88], 1.0, 0.16),
        gold: mat('EG_gold', [0.78, 0.60, 0.24], 1.0, 0.22),
        brass: mat('EG_brass', [0.72, 0.54, 0.22], 1.0, 0.26),
        bone: mat('EG_bone', [0.90, 0.86, 0.76], 0.0, 0.35),
        dark: mat('EG_dark', [0.015, 0.012, 0.01], 0.0, 0.4),
        cream: mat('EG_cream', [0.88, 0.83, 0.70], 0.0, 0.30),
        binding: mat('EG_binding', [0.82, 0.76, 0.62], 0.0, 0.34),
        black: mat('EG_black', [0.026, 0.026, 0.030], 0.0, 0.28),
        guard: mat('EG_guard', guardColor, 0.0, 0.30),
    };
}

function bassMats(topTex, guardColor, opts = {}) {
    return {
        body: texMat('BG_body', '#8a4218', 0.0, 0.18, topTex),
        back: texMat('BG_back', '#1a0906', 0.0, 0.28, 'mahogany.png'),
        maple: texMat('BG_maple', '#e0b77c', 0.0, 0.36, 'maple_neck.png'),
        rose: texMat('BG_rosewood', '#3a2418', 0.0, 0.46, 'fretboard_rosewood.png'),
        chrome: mat('BG_chrome', [0.84, 0.86, 0.88], 1.0, 0.16),
        bone: mat('BG_bone', [0.90, 0.86, 0.76], 0.0, 0.35),
        black: mat('BG_black', [0.022, 0.022, 0.026], 0.0, 0.30),
        dark: mat('BG_dark', [0.012, 0.010, 0.010], 0.0, 0.40),
        cream: mat('BG_cream', [0.88, 0.83, 0.70], 0.0, 0.30),
        binding: mat('BG_binding', [0.82, 0.76, 0.62], 0.0, 0.34),
        tort: texMat('BG_tort', '#5a2410', 0.0, 0.22, 'tortoise.png'),
        guard: opts.guardTex ? texMat('BG_guard', '#8a4218', 0.0, 0.30, opts.guardTex) : mat('BG_guard', guardColor, 0.0, 0.30),
    };
}

// ---- guitar variants ------------------------------------------------------

async function buildGuitar(cfg) {
    const P = [];
    const M = guitarMats(cfg.tex, cfg.guardColor);
    if (!cfg.head.mat) cfg.head.mat = cfg.headTone === 'rose' ? M.rose : cfg.headTone === 'black' ? M.black : M.maple;
    if (!cfg.head.btnMat) cfg.head.btnMat = cfg.btnTone === 'cream' ? M.cream : cfg.btnTone === 'black' ? M.black : M.chrome;
    if (cfg.head.truss && cfg.head.truss.mat === null) cfg.head.truss.mat = cfg.trussTone === 'cream' ? M.cream : M.dark;
    const neck = addNeck(P, M, {
        isBass: false, bridgeY: -0.104, zString: 0.047,
        boardMat: cfg.mapleBoard ? M.maple : M.rose,
        dotMat: cfg.mapleBoard ? M.dark : M.bone,
    });
    if (cfg.binding) P.push(bindingLoop('binding', cfg.outline, M.binding, { steps: 5, sharp: !!cfg.sharp }));
    P.push(outlineLoop('body', cfg.outline, 0.045, M.back, M.top, 0.008, 5, !!cfg.sharp, 4, 0.05));
    const zPost = buildHeadstock(P, M, {
        isBass: false, bridgeY: cfg.bridgeY || -0.104, zString: 0.047,
        head: cfg.head,
    }, neck);

    if (cfg.guard) {
        const gs = cfg.guardScale || 1, px = cfg.guardPx || 0, py = cfg.guardPy || 0, gdy = cfg.guardShiftY || 0;
        const gpts = cfg.guard.map(([x, y]) => [px + (x - px) * gs, py + (y - py) * gs + gdy]);
        addOutlined(P, 'pickguard', gpts, 0.004, 0.0255, M.guard, 0.0014, !!cfg.guardSharp);
        for (const [x, y] of cfg.guardScrews || []) P.push(disc('pgscrew', px + (x - px) * gs, py + (y - py) * gs + gdy, 0.0280, 0.0021, 0.0012, M.chrome, 10));
    }

    if (cfg.hardware) cfg.hardware(P, M, neck, zPost);
    const ob = finishJoin(P, cfg.id);
    const upper = strapButton('StrapUpper', cfg.strap[0][0], cfg.strap[0][1], 0.021, M.chrome, 0.0076);
    const tail = strapButton('StrapTail', cfg.strap[1][0], cfg.strap[1][1], 0.021, M.chrome, 0.0076);
    const out = await ba.export.glb({ path: `assets/instruments/${cfg.id}.glb`, objects: [ob.name, upper.name, tail.name] });
    return { name: ob.name, out, polys: ob.data.polygons.length };
}

const GUITARS = {
    slab: {
        id: 'ElectricGuitarSlab', tex: 'guitar_slab_top.png', guardColor: [0.012, 0.012, 0.016], mapleBoard: true,
        outline: [
            [0.0, -0.258], [0.062, -0.256], [0.122, -0.238], [0.166, -0.202], [0.186, -0.152], [0.186, -0.098],
            [0.170, -0.046], [0.150, 0.000], [0.136, 0.040], [0.128, 0.080], [0.130, 0.112], [0.138, 0.136],
            [0.132, 0.156], [0.116, 0.166], [0.098, 0.160], [0.082, 0.144], [0.068, 0.133], [0.044, 0.134],
            [0.028, 0.140], [-0.028, 0.140], [-0.046, 0.152], [-0.060, 0.178], [-0.078, 0.206], [-0.100, 0.224],
            [-0.122, 0.228], [-0.140, 0.216], [-0.146, 0.196], [-0.144, 0.170], [-0.150, 0.142], [-0.160, 0.106],
            [-0.166, 0.062], [-0.162, 0.016], [-0.152, -0.030], [-0.148, -0.074], [-0.160, -0.122], [-0.172, -0.170],
            [-0.160, -0.210], [-0.126, -0.240], [-0.076, -0.255], [-0.034, -0.259],
        ],
        guard: [
            [0.022, 0.122], [0.052, 0.124], [0.082, 0.134], [0.112, 0.150], [0.126, 0.144], [0.120, 0.126],
            [0.104, 0.106], [0.096, 0.078], [0.094, 0.044], [0.086, 0.008], [0.072, -0.020], [0.054, -0.016],
            [0.042, 0.008], [0.036, 0.040], [0.030, 0.080],
        ],
        guardScrews: [[0.106, 0.136], [0.112, 0.096], [0.106, 0.048], [0.086, 0.006], [0.056, 0.000]],
        strap: [[-0.126, 0.212], [0.0, -0.254]],
        head: {
            kind: 'inline', n: 6, y0: 0.622, dy: 0.0300, x0: -0.022, dx: -0.0025, btnOut: 0.030,
            z: 0.032, thick: 0.014, btnMetal: true, plug: true, trees: [[0.010, 0.620], [0.012, 0.642]], fit: { ny: 0.602, sy: 0.80, sx: 0.82 },
            outline: [
                [-0.026, 0.602], [-0.036, 0.612], [-0.048, 0.628], [-0.054, 0.646], [-0.050, 0.668],
                [-0.042, 0.690], [-0.038, 0.714], [-0.040, 0.738], [-0.046, 0.762], [-0.056, 0.786],
                [-0.060, 0.806], [-0.054, 0.820], [-0.040, 0.830], [-0.022, 0.834], [-0.004, 0.830],
                [0.018, 0.818], [0.034, 0.798], [0.044, 0.772], [0.048, 0.744], [0.048, 0.714],
                [0.044, 0.686], [0.038, 0.660], [0.034, 0.636], [0.028, 0.614], [0.026, 0.602],
            ],
        },
        hardware(P, M) {
            tuneomatic(P, -0.104, M.chrome, 6, 0.0275, 0.042);
            humbucker(P, 0, 0.066, M.black, M.chrome, M.dark, { w: 0.072, d: 0.024 });
            humbucker(P, 0, -0.050, M.black, M.chrome, M.dark, { w: 0.072, d: 0.024 });
            addOutlined(P, 'slab_ctrl_plate', [
                [0.124, -0.058], [0.144, -0.064], [0.156, -0.090], [0.152, -0.130], [0.132, -0.146],
                [0.112, -0.134], [0.108, -0.102], [0.114, -0.076],
            ], 0.004, 0.0268, M.chrome, 0.0014, true);
            knob(P, 0.136, -0.084, M.black, M.bone);
            knob(P, 0.132, -0.122, M.black, M.bone);
            P.push(boxAt('slab_sw_slot', 0.128, -0.062, 0.0302, 0.0042, 0.022, 0.0016, M.dark, 0.0006, 0.18));
            P.push(cylinder('slab_sw_tip', [0.128, -0.070, 0.031], [0.131, -0.060, 0.049], 0.0046, M.cream, 10, true, 0.0030));
            P.push(disc('slab_jack', 0.176, -0.160, 0.020, 0.011, 0.016, M.chrome, 14));
        },
    },

    carved: {
        id: 'ElectricGuitarCarved', tex: 'guitar_carved_top.png', guardColor: [0.80, 0.74, 0.60], binding: true, btnTone: 'cream', trussTone: 'cream',
        outline: [
            [0.0, -0.262], [0.064, -0.260], [0.122, -0.244], [0.162, -0.214], [0.188, -0.172], [0.196, -0.122],
            [0.190, -0.070], [0.172, -0.022], [0.152, 0.024], [0.138, 0.068], [0.134, 0.106], [0.140, 0.130],
            [0.150, 0.148], [0.152, 0.166], [0.142, 0.180], [0.126, 0.180], [0.110, 0.166], [0.096, 0.148],
            [0.078, 0.138], [0.046, 0.136], [0.030, 0.148], [-0.030, 0.148], [-0.052, 0.158], [-0.074, 0.170],
            [-0.098, 0.176], [-0.124, 0.174], [-0.146, 0.164], [-0.160, 0.142], [-0.162, 0.108], [-0.164, 0.070],
            [-0.156, 0.028], [-0.160, -0.016], [-0.178, -0.060], [-0.194, -0.108], [-0.198, -0.152], [-0.186, -0.198],
            [-0.156, -0.234], [-0.110, -0.255], [-0.058, -0.262],
        ],
        guard: [
            [0.032, 0.104], [0.060, 0.106], [0.088, 0.092], [0.108, 0.066], [0.116, 0.036], [0.110, 0.010],
            [0.098, -0.008], [0.088, -0.016], [0.086, -0.034], [0.070, -0.040], [0.056, -0.030], [0.048, -0.006],
            [0.038, 0.024], [0.032, 0.060],
        ],
        guardScrews: [[0.100, 0.078], [0.102, 0.030], [0.080, -0.028], [0.046, 0.020]],
        strap: [[-0.128, 0.166], [0.0, -0.258]],
        head: {
            kind: 'split', per: 3, y0: 0.640, dy: 0.041, x0: 0.022, dx: 0.002, bx0: 0.050, dx: 0.002,
            z: 0.032, thick: 0.014, btnMat: null, bushMat: null, truss: { mat: null, w: 0.018, l: 0.028, dy: 0.010 },
            outline: [
                [-0.026, 0.602], [-0.030, 0.612], [-0.038, 0.624], [-0.045, 0.640], [-0.048, 0.664],
                [-0.047, 0.694], [-0.046, 0.724], [-0.046, 0.752], [-0.038, 0.772], [-0.022, 0.782],
                [0.000, 0.786], [0.022, 0.782], [0.038, 0.772], [0.046, 0.752], [0.046, 0.724],
                [0.047, 0.694], [0.048, 0.664], [0.045, 0.640], [0.038, 0.624], [0.030, 0.612], [0.026, 0.602],
            ],
        },
        hardware(P, M, neck, zPost) {
            tuneomatic(P, -0.104, M.chrome, 6, 0.0275, 0.045);
            humbucker(P, 0, 0.070, M.cream, M.chrome, M.dark, { w: 0.073, d: 0.024 });
            humbucker(P, 0, -0.050, M.cream, M.chrome, M.dark, { w: 0.073, d: 0.024 });
            toggle(P, -0.116, 0.126, M.cream, M.chrome);
            for (const [x, y] of [[0.104, -0.052], [0.146, -0.072], [0.112, -0.104], [0.074, -0.134]]) {
                knob(P, x, y, M.gold, M.dark);
            }
            P.push(disc('carved_jack', 0.190, -0.156, 0.020, 0.012, 0.016, M.chrome, 14));
        },
    },

    reverse: {
        id: 'ElectricGuitarReverse', tex: 'guitar_reverse_top.png', guardColor: [0.82, 0.80, 0.75], mapleBoard: true, sharp: true, headTone: 'rose', trussTone: 'cream',
        outline: [
            [0.030, 0.134], [0.040, 0.142], [0.056, 0.138], [0.074, 0.148], [0.090, 0.172], [0.110, 0.202],
            [0.136, 0.232], [0.162, 0.254], [0.190, 0.268], [0.214, 0.272], [0.232, 0.260], [0.236, 0.240],
            [0.226, 0.218], [0.208, 0.196], [0.188, 0.168], [0.172, 0.140], [0.160, 0.108], [0.160, 0.074],
            [0.174, 0.036], [0.196, -0.006], [0.220, -0.056], [0.238, -0.110], [0.242, -0.162], [0.230, -0.204],
            [0.200, -0.232], [0.158, -0.246], [0.102, -0.252], [0.030, -0.256], [-0.050, -0.256], [-0.120, -0.262],
            [-0.178, -0.278], [-0.218, -0.294], [-0.246, -0.290], [-0.252, -0.268], [-0.236, -0.238], [-0.206, -0.198],
            [-0.176, -0.150], [-0.156, -0.102], [-0.144, -0.052], [-0.140, -0.008], [-0.136, 0.036], [-0.128, 0.074],
            [-0.129, 0.108], [-0.134, 0.133], [-0.126, 0.148], [-0.100, 0.153], [-0.070, 0.154], [-0.046, 0.148], [-0.030, 0.134],
        ],
        guardSharp: true,
        guard: [
            [0.024, 0.120], [0.056, 0.126], [0.084, 0.148], [0.112, 0.188], [0.144, 0.236], [0.132, 0.200], [0.116, 0.162],
            [0.110, 0.124], [0.116, 0.088], [0.134, 0.048], [0.152, 0.004], [0.160, -0.044], [0.152, -0.086],
            [0.128, -0.118], [0.092, -0.138], [0.050, -0.142], [0.012, -0.130], [-0.006, -0.108], [0.004, -0.086],
            [0.030, -0.070], [0.058, -0.050], [0.076, -0.024], [0.084, 0.008], [0.082, 0.044], [0.068, 0.078], [0.046, 0.102],
        ],
        guardScrews: [[0.100, 0.160], [0.124, 0.090], [0.138, 0.010], [0.138, -0.070], [0.090, -0.126], [0.030, -0.108], [0.036, 0.100]],
        strap: [[-0.118, 0.144], [-0.004, -0.252]],
        head: {
            kind: 'inline', n: 6, side: 1, y0: 0.622, dy: 0.0305, x0: 0.012, dx: 0.0040, btnOut: 0.034,
            z: 0.032, thick: 0.014, btnMetal: true, sharp: true, mat: null, fit: { ny: 0.602, sy: 0.88, sx: 0.84 },
            truss: { mat: null, w: 0.018, l: 0.032, dy: 0.010, x: 0.004 },
            outline: [
                [-0.024, 0.602], [-0.032, 0.624], [-0.042, 0.658], [-0.052, 0.700], [-0.060, 0.744],
                [-0.066, 0.786], [-0.070, 0.820], [-0.072, 0.848], [-0.054, 0.856], [-0.034, 0.838],
                [-0.014, 0.814], [0.006, 0.788], [0.024, 0.760], [0.040, 0.730], [0.050, 0.700],
                [0.052, 0.674], [0.044, 0.652], [0.034, 0.632], [0.028, 0.614], [0.026, 0.602],
            ],
        },
        hardware(P, M) {
            tuneomatic(P, -0.104, M.chrome, 6, 0.0275, 0.042);
            humbucker(P, 0, 0.070, M.black, M.black, M.chrome, { w: 0.068, d: 0.022 });
            humbucker(P, 0, -0.056, M.black, M.black, M.chrome, { w: 0.068, d: 0.022 });
            toggle(P, -0.114, 0.108, M.cream, M.chrome);
            for (const [x, y] of [[0.124, -0.060], [0.170, -0.094], [0.130, -0.146], [0.086, -0.120]]) {
                knob(P, x, y, M.cream, M.dark);
            }
            P.push(disc('reverse_jack', 0.230, -0.176, 0.020, 0.012, 0.016, M.chrome, 14));
        },
    },

    arrow: {
        id: 'ElectricGuitarArrow', tex: 'guitar_arrow_top.png', guardColor: [0.012, 0.012, 0.016], sharp: true,
        outline: [
            [0.026, 0.134], [0.052, 0.139], [0.079, 0.132], [0.100, 0.108], [0.116, 0.058], [0.138, -0.004],
            [0.166, -0.074], [0.192, -0.148], [0.212, -0.218], [0.222, -0.268], [0.218, -0.296], [0.205, -0.308],
            [0.190, -0.298], [0.160, -0.266], [0.122, -0.226], [0.083, -0.188], [0.046, -0.158], [0.030, -0.159],
            [0.018, -0.162], [0, -0.165], [-0.018, -0.162], [-0.030, -0.159], [-0.046, -0.158],
            [-0.083, -0.188], [-0.122, -0.226], [-0.160, -0.266], [-0.190, -0.298], [-0.205, -0.308], [-0.218, -0.296],
            [-0.222, -0.268], [-0.212, -0.218], [-0.192, -0.148], [-0.166, -0.074], [-0.138, -0.004], [-0.116, 0.058],
            [-0.100, 0.108], [-0.079, 0.132], [-0.052, 0.139], [-0.026, 0.134],
        ],
        strap: [[-0.090, 0.112], [0.000, -0.150]],
        head: {
            kind: 'split', per: 3, y0: 0.640, dy: 0.041, x0: 0.028, dx: 0.003, bx0: 0.052, dx: 0.003,
            z: 0.032, thick: 0.014, btnMat: null, bushMat: null, sharp: true, fit: { ny: 0.602, sy: 0.80, sx: 0.86 },
            truss: { mat: null, w: 0.016, l: 0.030, dy: 0.008 },
            outline: [
                [-0.026, 0.602], [-0.032, 0.620], [-0.042, 0.648], [-0.050, 0.684], [-0.056, 0.718],
                [-0.064, 0.750], [-0.060, 0.764], [-0.046, 0.786], [-0.026, 0.818], [0.000, 0.856],
                [0.026, 0.818], [0.046, 0.786], [0.060, 0.764], [0.064, 0.750], [0.056, 0.718],
                [0.050, 0.684], [0.042, 0.648], [0.032, 0.620], [0.026, 0.602],
            ],
        },
        hardware(P, M) {
            tuneomatic(P, -0.104, M.chrome, 6, 0.0275, 0.040);
            humbucker(P, 0, 0.070, M.black, M.black, M.chrome, { w: 0.072, d: 0.023 });
            humbucker(P, 0, -0.046, M.black, M.black, M.chrome, { w: 0.072, d: 0.023 });
            toggle(P, 0.090, 0.066, M.cream, M.chrome);
            for (const [x, y] of [[0.118, -0.084], [0.142, -0.136]]) knob(P, x, y, M.black, M.bone);
            P.push(disc('arrow_jack', 0.176, -0.190, 0.020, 0.012, 0.016, M.chrome, 14));
        },
    },

    wedge: {
        id: 'ElectricGuitarWedge', tex: 'korina_natural_top.png', guardColor: [0.012, 0.012, 0.016], sharp: true, btnTone: 'black', trussTone: 'dark', guardScale: 0.90, guardPx: 0, guardPy: -0.03, guardShiftY: -0.012,
        outline: [
            [0.028, 0.134], [0.040, 0.142], [0.060, 0.146], [0.078, 0.158], [0.098, 0.190], [0.122, 0.228],
            [0.150, 0.270], [0.178, 0.306], [0.198, 0.330], [0.212, 0.324], [0.206, 0.292], [0.196, 0.254],
            [0.190, 0.216], [0.194, 0.178], [0.208, 0.140], [0.226, 0.096], [0.238, 0.050], [0.236, 0.010],
            [0.220, -0.022], [0.210, -0.064], [0.228, -0.102], [0.256, -0.144], [0.268, -0.172], [0.260, -0.192],
            [0.232, -0.196], [0.180, -0.200], [0.120, -0.212], [0.050, -0.238], [-0.030, -0.272], [-0.110, -0.308],
            [-0.186, -0.344], [-0.220, -0.352], [-0.232, -0.334], [-0.222, -0.302], [-0.196, -0.254], [-0.164, -0.200],
            [-0.136, -0.146], [-0.110, -0.092], [-0.086, -0.038], [-0.070, 0.010], [-0.064, 0.052], [-0.068, 0.082],
            [-0.106, 0.108], [-0.108, 0.126], [-0.098, 0.140], [-0.076, 0.147], [-0.028, 0.134],
        ],
        guardSharp: true,
        guard: [
            [0.000, 0.124], [0.050, 0.128], [0.088, 0.150], [0.110, 0.190], [0.104, 0.160], [0.094, 0.126],
            [0.096, 0.084], [0.116, 0.042], [0.128, -0.006], [0.120, -0.054], [0.100, -0.096], [0.070, -0.130],
            [0.034, -0.154], [-0.010, -0.172], [-0.060, -0.190], [-0.100, -0.200], [-0.126, -0.186], [-0.114, -0.154],
            [-0.092, -0.114], [-0.074, -0.070], [-0.060, -0.024], [-0.050, 0.024], [-0.042, 0.074], [-0.030, 0.110],
        ],
        guardScrews: [[0.070, 0.118], [0.100, 0.050], [0.100, -0.070], [0.040, -0.140], [-0.060, -0.176], [-0.084, -0.080], [-0.050, 0.060]],
        strap: [[-0.096, 0.128], [0.0, -0.246]],
        head: {
            kind: 'inline', n: 6, side: 1, y0: 0.628, dy: 0.0305, x0: 0.010, dx: 0.0040, btnOut: 0.034,
            z: 0.032, thick: 0.014, btnMat: null, sharp: true, fit: { ny: 0.602, sy: 0.84, sx: 0.86 },
            truss: { mat: null, w: 0.018, l: 0.030, dy: 0.010 },
            outline: [
                [-0.026, 0.602], [-0.046, 0.610], [-0.058, 0.626], [-0.052, 0.646], [-0.038, 0.666],
                [-0.026, 0.692], [-0.022, 0.720], [-0.030, 0.746], [-0.046, 0.768], [-0.064, 0.790],
                [-0.072, 0.812], [-0.066, 0.834], [-0.050, 0.850], [-0.028, 0.858], [-0.008, 0.854],
                [0.010, 0.840], [0.026, 0.818], [0.038, 0.790], [0.050, 0.762], [0.056, 0.732],
                [0.056, 0.702], [0.050, 0.674], [0.042, 0.648], [0.032, 0.624], [0.024, 0.602],
            ],
        },
        hardware(P, M) {
            tuneomatic(P, -0.104, M.chrome, 6, 0.0275, 0.038);
            humbucker(P, 0, 0.070, M.black, M.black, M.chrome, { w: 0.072, d: 0.023 });
            humbucker(P, 0, -0.046, M.black, M.black, M.chrome, { w: 0.072, d: 0.023 });
            toggle(P, 0.138, -0.028, M.cream, M.chrome);
            for (const [x, y] of [[0.156, -0.072], [0.190, -0.112]]) knob(P, x, y, M.black, M.bone);
            P.push(disc('wedge_jack', 0.236, -0.172, 0.020, 0.012, 0.016, M.chrome, 14));
        },
    },

    semihollow: {
        id: 'ElectricGuitarSemiHollow', tex: 'guitar_semi_top.png', guardColor: [0.80, 0.74, 0.60], binding: true, headTone: 'rose', btnTone: 'cream', trussTone: 'cream',
        outline: [
            [0.0, -0.272], [0.070, -0.270], [0.134, -0.250], [0.182, -0.214], [0.212, -0.166], [0.220, -0.112],
            [0.212, -0.058], [0.190, -0.008], [0.164, 0.036], [0.146, 0.078], [0.140, 0.110], [0.146, 0.136],
            [0.156, 0.154], [0.152, 0.172], [0.136, 0.182], [0.118, 0.176], [0.104, 0.160], [0.092, 0.144],
            [0.072, 0.136], [0.044, 0.139], [0.028, 0.146], [-0.028, 0.146], [-0.048, 0.156], [-0.070, 0.170],
            [-0.094, 0.180], [-0.122, 0.184], [-0.145, 0.175], [-0.162, 0.154], [-0.172, 0.120], [-0.182, 0.082],
            [-0.180, 0.040], [-0.170, 0.000], [-0.168, -0.040], [-0.186, -0.088], [-0.208, -0.136], [-0.220, -0.184],
            [-0.208, -0.224], [-0.172, -0.252], [-0.118, -0.268], [-0.060, -0.272],
        ],
        guard: [
            [0.036, 0.112], [0.064, 0.114], [0.094, 0.100], [0.114, 0.072], [0.124, 0.036], [0.118, 0.002],
            [0.102, -0.020], [0.084, -0.018], [0.076, 0.006], [0.066, 0.034], [0.052, 0.060], [0.036, 0.086],
        ],
        guardScrews: [[0.100, 0.078], [0.108, 0.034], [0.088, -0.006], [0.052, 0.066]],
        strap: [[-0.132, 0.172], [0.0, -0.268]],
        head: {
            kind: 'split', per: 3, y0: 0.640, dy: 0.041, x0: 0.022, dx: 0.002, bx0: 0.050, dx: 0.002,
            z: 0.032, thick: 0.014, btnMat: null, bushMat: null, mat: null,
            truss: { mat: null, w: 0.018, l: 0.028, dy: 0.010 },
            outline: [
                [-0.026, 0.602], [-0.030, 0.612], [-0.038, 0.624], [-0.045, 0.640], [-0.048, 0.664],
                [-0.047, 0.694], [-0.046, 0.724], [-0.046, 0.752], [-0.038, 0.772], [-0.022, 0.782],
                [0.000, 0.786], [0.022, 0.782], [0.038, 0.772], [0.046, 0.752], [0.046, 0.724],
                [0.047, 0.694], [0.048, 0.664], [0.045, 0.640], [0.038, 0.624], [0.030, 0.612], [0.026, 0.602],
            ],
        },
        hardware(P, M) {
            fHoles(P, -0.125, -0.168, -0.040, M.dark, false);
            fHoles(P, 0.095, -0.168, -0.040, M.dark, true);
            tuneomatic(P, -0.104, M.chrome, 6, 0.0275, 0.045);
            humbucker(P, 0, 0.066, M.cream, M.chrome, M.dark, { w: 0.073, d: 0.024 });
            humbucker(P, 0, -0.050, M.cream, M.chrome, M.dark, { w: 0.073, d: 0.024 });
            toggle(P, 0.108, 0.114, M.cream, M.chrome);
            for (const [x, y] of [[0.140, -0.070], [0.172, -0.108], [0.142, -0.150], [0.110, -0.186]]) {
                knob(P, x, y, M.cream, M.dark);
            }
            P.push(disc('semi_jack', 0.214, -0.156, 0.020, 0.012, 0.016, M.chrome, 14));
        },
    },
};

// ---- bass variants --------------------------------------------------------

async function buildBass(cfg) {
    const P = [];
    const M = bassMats(cfg.tex, cfg.guardColor, { guardTex: cfg.guardTex || null });
    if (!cfg.head.mat) cfg.head.mat = cfg.headTone === 'rose' ? M.rose : cfg.headTone === 'black' ? M.black : M.maple;
    if (!cfg.head.btnMat) cfg.head.btnMat = cfg.btnTone === 'cream' ? M.cream : cfg.btnTone === 'black' ? M.black : M.chrome;
    if (cfg.head.truss && cfg.head.truss.mat === null) cfg.head.truss.mat = cfg.trussTone === 'cream' ? M.cream : M.dark;
    const neck = addNeck(P, M, {
        isBass: true, bridgeY: -0.164, zString: 0.052,
        boardMat: cfg.mapleBoard ? M.maple : M.rose,
        dotMat: cfg.mapleBoard ? M.dark : M.bone,
    });
    if (cfg.binding) addBinding(P, cfg.outline, M.binding, 1.008, -0.02, !!cfg.sharp);
    P.push(outlineLoop('body', cfg.outline, 0.045, M.back, M.body, 0.008, 5, !!cfg.sharp));
    const zPost = buildHeadstock(P, M, {
        isBass: true, bridgeY: cfg.bridgeY || -0.164, zString: 0.052,
        head: cfg.head,
    }, neck);

    if (cfg.guard) {
        const gs = cfg.guardScale || 1, px = cfg.guardPx || 0, py = cfg.guardPy || 0, gdy = cfg.guardShiftY || 0;
        const gpts = cfg.guard.map(([x, y]) => [px + (x - px) * gs, py + (y - py) * gs + gdy]);
        addOutlined(P, 'pickguard', gpts, 0.004, 0.0255, M.guard, 0.0014, !!cfg.guardSharp);
        for (const [x, y] of cfg.guardScrews || []) P.push(disc('pgscrew', px + (x - px) * gs, py + (y - py) * gs + gdy, 0.0280, 0.0022, 0.0012, M.chrome, 10));
    }

    if (cfg.hardware) cfg.hardware(P, M, neck, zPost);
    const ob = finishJoin(P, cfg.id);
    const upper = disc('StrapUpper', cfg.strap[0][0], cfg.strap[0][1], 0.021, 0.008, 0.013, M.chrome, 12);
    const tail = disc('StrapTail', cfg.strap[1][0], cfg.strap[1][1], 0.021, 0.008, 0.013, M.chrome, 12);
    const out = await ba.export.glb({ path: `assets/instruments/${cfg.id}.glb`, objects: [ob.name, upper.name, tail.name] });
    return { name: ob.name, out, polys: ob.data.polygons.length };
}

const BASSES = {
    offset: {
        id: 'ElectricBassOffset', tex: 'bass_offset_top.png', guardColor: [0.012, 0.012, 0.016], mapleBoard: true,
        outline: [
            [0.0, -0.260], [0.052, -0.258], [0.100, -0.244], [0.140, -0.218], [0.166, -0.182], [0.178, -0.138],
            [0.172, -0.092], [0.152, -0.050], [0.132, -0.010], [0.124, 0.032], [0.126, 0.072], [0.122, 0.110],
            [0.110, 0.144], [0.090, 0.168], [0.066, 0.174], [0.048, 0.162], [0.040, 0.140], [0.028, 0.126],
            [0.010, 0.130], [0.0, 0.134], [-0.020, 0.128], [-0.040, 0.130], [-0.052, 0.148], [-0.064, 0.180],
            [-0.080, 0.216], [-0.098, 0.248], [-0.120, 0.268], [-0.140, 0.272], [-0.152, 0.260], [-0.150, 0.238],
            [-0.146, 0.210], [-0.152, 0.178], [-0.162, 0.138], [-0.168, 0.094], [-0.168, 0.048], [-0.158, 0.004],
            [-0.146, -0.040], [-0.150, -0.086], [-0.162, -0.132], [-0.160, -0.178], [-0.140, -0.216], [-0.100, -0.244], [-0.052, -0.258],
        ],
        guard: [
            [-0.006, 0.118], [0.030, 0.128], [0.070, 0.122], [0.096, 0.100], [0.104, 0.066], [0.098, 0.026],
            [0.084, -0.012], [0.076, -0.050], [0.086, -0.090], [0.102, -0.132], [0.094, -0.168], [0.064, -0.182],
            [0.028, -0.170], [0.008, -0.138], [0.012, -0.098], [0.028, -0.060], [0.036, -0.022], [0.030, 0.018],
            [0.018, 0.056], [0.010, 0.092],
        ],
        guardScrews: [[0.088, 0.086], [0.092, 0.020], [0.084, -0.060], [0.082, -0.140], [0.024, -0.152], [0.004, 0.098]],
        strap: [[-0.136, 0.250], [0.0, -0.254]],
        head: {
            kind: 'inline', n: 4, y0: 0.726, dy: 0.044, x0: -0.012, dx: -0.0040, btnOut: 0.028,
            z: 0.035, thick: 0.016, btnMetal: true, plug: true,
            outline: [
                [-0.024, 0.702], [-0.030, 0.714], [-0.042, 0.730], [-0.050, 0.752], [-0.054, 0.778],
                [-0.054, 0.806], [-0.050, 0.832], [-0.040, 0.854], [-0.026, 0.872], [-0.008, 0.882],
                [0.010, 0.880], [0.026, 0.868], [0.036, 0.850], [0.038, 0.832], [0.032, 0.812],
                [0.026, 0.792], [0.028, 0.772], [0.034, 0.752], [0.036, 0.732], [0.030, 0.714], [0.024, 0.702],
            ],
        },
        hardware(P, M) {
            addOutlined(P, 'offset_plate', [
                [0.084, -0.070], [0.104, -0.070], [0.128, -0.086], [0.138, -0.112],
                [0.136, -0.142], [0.120, -0.162], [0.094, -0.166], [0.076, -0.148], [0.070, -0.112],
            ], 0.004, 0.0270, M.chrome, 0.0014);
            for (const [x, y] of [[0.098, -0.090], [0.112, -0.122], [0.088, -0.140]]) knob(P, x, y, M.chrome, M.black);
            jazzPickup(P, 0, -0.010, M.black, M.chrome);
            jazzPickup(P, 0, -0.112, M.black, M.chrome);
            P.push(boxAt('offset_bridge', 0, -0.172, 0.0285, 0.098, 0.054, 0.006, M.chrome, 0.0022));
            for (const sx of [-0.050, 0.050]) P.push(boxAt('offset_lip', sx, -0.172, 0.032, 0.005, 0.054, 0.010, M.chrome, 0.0018));
            for (let i = 0; i < 4; i++) {
                const x = -0.030 + i * 0.020;
                P.push(boxAt('offset_saddle', x, -0.164, 0.0365, 0.011, 0.026, 0.010, M.chrome, 0.0022));
            }
            P.push(disc('offset_jack', 0.150, -0.160, 0.020, 0.012, 0.016, M.chrome, 14));
        },
    },

    reverse: {
        id: 'ElectricBassReverse', tex: 'bass_reverse_top.png', guardColor: [0.012, 0.012, 0.016], btnTone: 'black', trussTone: 'dark', sharp: true, guardSharp: true,
        outline: [
            [0.030, 0.134], [0.042, 0.144], [0.060, 0.140], [0.080, 0.152], [0.098, 0.178], [0.120, 0.210],
            [0.144, 0.238], [0.170, 0.256], [0.198, 0.268], [0.222, 0.270], [0.240, 0.258], [0.244, 0.238],
            [0.232, 0.216], [0.214, 0.194], [0.194, 0.168], [0.178, 0.140], [0.168, 0.108], [0.168, 0.072],
            [0.184, 0.034], [0.208, -0.008], [0.232, -0.058], [0.250, -0.112], [0.254, -0.166], [0.242, -0.210],
            [0.210, -0.240], [0.166, -0.254], [0.106, -0.262], [0.032, -0.266], [-0.052, -0.268], [-0.126, -0.276],
            [-0.186, -0.294], [-0.228, -0.310], [-0.258, -0.306], [-0.264, -0.282], [-0.246, -0.250], [-0.214, -0.208],
            [-0.182, -0.158], [-0.160, -0.108], [-0.148, -0.056], [-0.142, -0.010], [-0.138, 0.036], [-0.130, 0.074],
            [-0.128, 0.104], [-0.132, 0.126], [-0.122, 0.140], [-0.100, 0.150], [-0.072, 0.154], [-0.046, 0.148], [-0.030, 0.134],
        ],
        guard: [
            [0.024, 0.128], [0.056, 0.134], [0.086, 0.156], [0.116, 0.200], [0.142, 0.244], [0.130, 0.208], [0.114, 0.168],
            [0.108, 0.128], [0.114, 0.090], [0.132, 0.050], [0.148, 0.006], [0.154, -0.042], [0.146, -0.084], [0.122, -0.116],
            [0.088, -0.136], [0.048, -0.140], [0.014, -0.128], [-0.004, -0.106], [0.006, -0.084], [0.032, -0.068], [0.058, -0.048],
            [0.076, -0.022], [0.084, 0.010], [0.082, 0.046], [0.068, 0.080], [0.046, 0.108],
        ],
        guardScrews: [[0.098, 0.168], [0.120, 0.094], [0.132, 0.012], [0.132, -0.070], [0.086, -0.124], [0.030, -0.106], [0.036, 0.098]],
        strap: [[-0.122, 0.146], [-0.004, -0.260]],
        head: {
            kind: 'inline', n: 4, side: 1, y0: 0.726, dy: 0.048, x0: 0.012, dx: 0.0045, btnOut: 0.034,
            z: 0.035, thick: 0.016, btnMat: null, sharp: true, fit: { ny: 0.702, sy: 0.88, sx: 0.84 },
            truss: { mat: null, w: 0.018, l: 0.030, dy: 0.010, x: 0.004 },
            outline: [
                [-0.024, 0.702], [-0.032, 0.724], [-0.042, 0.758], [-0.052, 0.800], [-0.060, 0.844],
                [-0.066, 0.886], [-0.070, 0.920], [-0.072, 0.948], [-0.054, 0.956], [-0.034, 0.938],
                [-0.014, 0.914], [0.006, 0.888], [0.024, 0.860], [0.040, 0.830], [0.050, 0.800],
                [0.052, 0.774], [0.044, 0.752], [0.034, 0.732], [0.028, 0.714], [0.026, 0.702],
            ],
        },
        hardware(P, M) {
            tuneomatic(P, -0.164, M.chrome, 4, 0.030, 0.050);
            bassPickup(P, 0, 0.052, M.black, M.black, { w: 0.094, d: 0.034, poles: M.chrome });
            bassPickup(P, 0, -0.086, M.black, M.black, { w: 0.094, d: 0.034, poles: M.chrome });
            for (const [x, y] of [[0.124, -0.056], [0.174, -0.096], [0.130, -0.146]]) knob(P, x, y, M.cream, M.dark);
            P.push(disc('reverse_b_jack', 0.238, -0.182, 0.020, 0.012, 0.016, M.chrome, 14));
        },
    },

    wedge: {
        id: 'ElectricBassWedge', tex: 'korina_natural_top.png', guardColor: [0.012, 0.012, 0.016], btnTone: 'black', trussTone: 'dark',
        sharp: true, guardSharp: true, guardScale: 0.90, guardPx: 0, guardPy: -0.03, guardShiftY: -0.012,
        outline: [
            [0.028, 0.134], [0.040, 0.142], [0.060, 0.146], [0.078, 0.158], [0.098, 0.190], [0.122, 0.228],
            [0.150, 0.270], [0.178, 0.306], [0.198, 0.330], [0.212, 0.324], [0.206, 0.292], [0.196, 0.254],
            [0.190, 0.216], [0.194, 0.178], [0.208, 0.140], [0.226, 0.096], [0.238, 0.050], [0.236, 0.010],
            [0.220, -0.022], [0.210, -0.064], [0.228, -0.102], [0.256, -0.144], [0.268, -0.172], [0.260, -0.192],
            [0.232, -0.196], [0.180, -0.200], [0.120, -0.212], [0.050, -0.238], [-0.030, -0.272], [-0.110, -0.308],
            [-0.186, -0.344], [-0.220, -0.352], [-0.232, -0.334], [-0.222, -0.302], [-0.196, -0.254], [-0.164, -0.200],
            [-0.136, -0.146], [-0.110, -0.092], [-0.086, -0.038], [-0.070, 0.010], [-0.064, 0.052], [-0.062, 0.092],
            [-0.064, 0.120], [-0.058, 0.140], [-0.044, 0.146], [-0.028, 0.134],
        ],
        guard: [
            [0.000, 0.124], [0.050, 0.128], [0.088, 0.150], [0.110, 0.190], [0.104, 0.160], [0.094, 0.126],
            [0.096, 0.084], [0.116, 0.042], [0.128, -0.006], [0.120, -0.054], [0.100, -0.096], [0.070, -0.130],
            [0.034, -0.154], [-0.010, -0.172], [-0.060, -0.190], [-0.100, -0.200], [-0.126, -0.186], [-0.114, -0.154],
            [-0.092, -0.114], [-0.074, -0.070], [-0.060, -0.024], [-0.050, 0.024], [-0.042, 0.074], [-0.030, 0.110],
        ],
        guardScrews: [[0.070, 0.118], [0.100, 0.050], [0.100, -0.070], [0.040, -0.140], [-0.060, -0.176], [-0.084, -0.080], [-0.050, 0.060]],
        strap: [[-0.096, 0.128], [0.0, -0.246]],
        head: {
            kind: 'inline', n: 4, side: 1, y0: 0.726, dy: 0.046, x0: 0.012, dx: 0.0040, btnOut: 0.034,
            z: 0.035, thick: 0.016, btnMat: null, sharp: true, fit: { ny: 0.702, sy: 0.86, sx: 0.86 },
            truss: { mat: null, w: 0.018, l: 0.030, dy: 0.010 },
            outline: [
                [-0.026, 0.702], [-0.046, 0.710], [-0.058, 0.726], [-0.052, 0.746], [-0.038, 0.766],
                [-0.026, 0.792], [-0.022, 0.820], [-0.030, 0.846], [-0.046, 0.868], [-0.064, 0.890],
                [-0.072, 0.912], [-0.066, 0.934], [-0.050, 0.950], [-0.028, 0.958], [-0.008, 0.954],
                [0.010, 0.940], [0.026, 0.918], [0.038, 0.890], [0.050, 0.862], [0.056, 0.832],
                [0.056, 0.802], [0.050, 0.774], [0.042, 0.748], [0.032, 0.724], [0.024, 0.702],
            ],
        },
        hardware(P, M) {
            tuneomatic(P, -0.164, M.chrome, 4, 0.030, 0.045);
            bassPickup(P, 0, 0.050, M.black, M.black, { w: 0.096, d: 0.036, poles: M.chrome });
            bassPickup(P, 0, -0.088, M.black, M.black, { w: 0.096, d: 0.036, poles: M.chrome });
            toggle(P, 0.136, -0.030, M.cream, M.chrome);
            for (const [x, y] of [[0.154, -0.072], [0.190, -0.112]]) knob(P, x, y, M.black, M.bone);
            P.push(disc('wedge_b_jack', 0.236, -0.172, 0.020, 0.012, 0.016, M.chrome, 14));
        },
    },

    compact: {
        id: 'ElectricBassCompact', tex: 'bass_compact_top.png', guardColor: [0.012, 0.012, 0.016], guardSharp: true, headTone: 'black', trussTone: 'cream',
        outline: [
            [0.0, -0.236], [0.058, -0.234], [0.112, -0.218], [0.150, -0.188], [0.172, -0.146], [0.174, -0.100],
            [0.162, -0.056], [0.144, -0.016], [0.132, 0.024], [0.126, 0.064], [0.132, 0.100], [0.146, 0.128],
            [0.156, 0.156], [0.152, 0.186], [0.138, 0.208], [0.120, 0.214], [0.102, 0.202], [0.088, 0.178],
            [0.076, 0.152], [0.060, 0.134], [0.040, 0.128], [0.024, 0.138], [-0.024, 0.138], [-0.044, 0.150],
            [-0.060, 0.176], [-0.078, 0.202], [-0.096, 0.218], [-0.114, 0.216], [-0.128, 0.198], [-0.134, 0.174],
            [-0.132, 0.142], [-0.140, 0.104], [-0.154, 0.064], [-0.170, 0.022], [-0.180, -0.024], [-0.178, -0.076],
            [-0.164, -0.126], [-0.144, -0.174], [-0.110, -0.210], [-0.062, -0.232], [-0.026, -0.237],
        ],
        guard: [
            [0.016, 0.118], [0.060, 0.128], [0.098, 0.152], [0.128, 0.192], [0.138, 0.184], [0.126, 0.148], [0.112, 0.106],
            [0.112, 0.064], [0.124, 0.020], [0.132, -0.026], [0.130, -0.074], [0.116, -0.120], [0.090, -0.156],
            [0.052, -0.176], [0.012, -0.178], [-0.014, -0.160], [-0.008, -0.132], [0.014, -0.110], [0.040, -0.090],
            [0.060, -0.060], [0.070, -0.020], [0.068, 0.024], [0.056, 0.064], [0.038, 0.094], [0.020, 0.108],
        ],
        guardScrews: [[0.086, 0.138], [0.108, 0.060], [0.118, -0.040], [0.092, -0.140], [0.036, -0.164], [-0.002, -0.142], [0.030, 0.096]],
        strap: [[-0.100, 0.204], [0.0, -0.232]],
        head: {
            kind: 'split', per: 2, y0: 0.742, dy: 0.046, x0: 0.023, dx: 0.002, bx0: 0.049, dx: 0.002,
            z: 0.035, thick: 0.016, btnMat: null, bushMat: null, mat: null,
            truss: { mat: null, w: 0.016, l: 0.028, dy: 0.010 },
            outline: [
                [-0.026, 0.702], [-0.030, 0.712], [-0.038, 0.724], [-0.045, 0.740], [-0.048, 0.762],
                [-0.047, 0.790], [-0.046, 0.820], [-0.046, 0.850], [-0.038, 0.870], [-0.022, 0.880],
                [0.000, 0.886], [0.022, 0.880], [0.038, 0.870], [0.046, 0.850], [0.046, 0.820],
                [0.047, 0.790], [0.048, 0.762], [0.045, 0.740], [0.038, 0.724], [0.030, 0.712], [0.026, 0.702],
            ],
        },
        hardware(P, M) {
            tuneomatic(P, -0.164, M.chrome, 4, 0.030, 0.042);
            bassPickup(P, 0, 0.052, M.black, M.black, { w: 0.092, d: 0.030, poles: M.chrome });
            bassPickup(P, 0, -0.080, M.black, M.black, { w: 0.092, d: 0.030, poles: M.chrome });
            toggle(P, 0.094, 0.062, M.cream, M.chrome);
            for (const [x, y] of [[0.096, -0.058], [0.128, -0.082], [0.126, -0.120], [0.094, -0.144]]) knob(P, x, y, M.black, M.bone);
            P.push(disc('compact_jack', 0.158, -0.146, 0.020, 0.012, 0.016, M.chrome, 14));
        },
    },

    semihollow: {
        id: 'ElectricBassSemiHollow', tex: 'bass_semi_top.png', guardColor: [0.30, 0.12, 0.06], guardTex: 'tortoise.png', binding: true, headTone: 'rose', btnTone: 'cream', trussTone: 'cream',
        outline: [
            [0.0, -0.272], [0.070, -0.270], [0.134, -0.250], [0.182, -0.214], [0.212, -0.166], [0.220, -0.112],
            [0.212, -0.058], [0.190, -0.008], [0.164, 0.036], [0.146, 0.078], [0.140, 0.110], [0.146, 0.136],
            [0.156, 0.154], [0.152, 0.172], [0.136, 0.182], [0.118, 0.176], [0.104, 0.160], [0.092, 0.144],
            [0.072, 0.136], [0.044, 0.136], [0.028, 0.146], [-0.028, 0.146], [-0.048, 0.156], [-0.070, 0.170],
            [-0.094, 0.180], [-0.118, 0.180], [-0.140, 0.170], [-0.158, 0.150], [-0.172, 0.120], [-0.182, 0.082],
            [-0.180, 0.040], [-0.170, 0.000], [-0.168, -0.040], [-0.186, -0.088], [-0.208, -0.136], [-0.220, -0.184],
            [-0.208, -0.224], [-0.172, -0.252], [-0.118, -0.268], [-0.060, -0.272],
        ],
        guard: [
            [0.036, 0.116], [0.066, 0.118], [0.096, 0.104], [0.116, 0.076], [0.128, 0.038], [0.130, -0.004],
            [0.124, -0.048], [0.130, -0.088], [0.118, -0.126], [0.092, -0.142], [0.064, -0.128], [0.054, -0.098],
            [0.060, -0.064], [0.054, -0.026], [0.044, 0.014], [0.036, 0.056], [0.032, 0.090],
        ],
        guardScrews: [[0.102, 0.080], [0.116, 0.028], [0.114, -0.056], [0.104, -0.118], [0.062, -0.092], [0.050, 0.054]],
        strap: [[-0.132, 0.172], [0.0, -0.268]],
        head: {
            kind: 'split', per: 2, y0: 0.742, dy: 0.046, x0: 0.023, dx: 0.002, bx0: 0.049, dx: 0.002,
            z: 0.035, thick: 0.016, btnMat: null, bushMat: null, mat: null,
            truss: { mat: null, w: 0.016, l: 0.028, dy: 0.010 },
            outline: [
                [-0.026, 0.702], [-0.030, 0.712], [-0.038, 0.724], [-0.045, 0.740], [-0.048, 0.762],
                [-0.047, 0.790], [-0.046, 0.820], [-0.046, 0.850], [-0.038, 0.870], [-0.022, 0.880],
                [0.000, 0.886], [0.022, 0.880], [0.038, 0.870], [0.046, 0.850], [0.046, 0.820],
                [0.047, 0.790], [0.048, 0.762], [0.045, 0.740], [0.038, 0.724], [0.030, 0.712], [0.026, 0.702],
            ],
        },
        hardware(P, M) {
            fHoles(P, -0.126, -0.172, -0.040, M.dark, false);
            fHoles(P, 0.100, -0.172, -0.040, M.dark, true);
            tuneomatic(P, -0.164, M.chrome, 4, 0.030, 0.040);
            bassPickup(P, 0, 0.048, M.black, M.chrome, { w: 0.096, d: 0.034, poles: false });
            bassPickup(P, 0, -0.085, M.black, M.chrome, { w: 0.096, d: 0.034, poles: false });
            toggle(P, 0.108, 0.114, M.cream, M.chrome);
            for (const [x, y] of [[0.142, -0.060], [0.174, -0.098], [0.146, -0.144], [0.112, -0.184]]) knob(P, x, y, M.cream, M.dark);
            P.push(disc('semi_b_jack', 0.214, -0.156, 0.020, 0.012, 0.016, M.chrome, 14));
        },
    },
};

let cfg;
if (which === 'electric') cfg = GUITARS[style];
else if (which === 'bass') cfg = BASSES[style];
else throw new Error('unknown which ' + which);
if (!cfg) throw new Error('unknown style ' + style);

C.scene.frame_set(1);
return which === 'electric' ? await buildGuitar(cfg) : await buildBass(cfg);
