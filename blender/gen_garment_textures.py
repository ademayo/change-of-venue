import numpy as np, zlib, struct, os

OUT = '/home/gus/Projects/Code/change-of-venue/assets/characters/garments'
os.makedirs(OUT, exist_ok=True)

def write_png(name, arr):
    arr = np.clip(arr, 0, 1)
    img = (arr * 255 + 0.5).astype(np.uint8)
    h, w, _ = img.shape
    raw = b''.join(b'\x00' + img[y].tobytes() for y in range(h))
    def chunk(tag, data):
        return struct.pack('>I', len(data)) + tag + data + struct.pack('>I', zlib.crc32(tag + data) & 0xffffffff)
    png = b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, 2, 0, 0, 0)) + chunk(b'IDAT', zlib.compress(raw, 9)) + chunk(b'IEND', b'')
    open(os.path.join(OUT, name), 'wb').write(png)

def smooth_noise(shape, grid, seed):
    rng = np.random.default_rng(seed)
    gh, gw = grid
    g = rng.random((gh, gw))
    yi = np.linspace(0, gh - 1.001, shape[0]); xi = np.linspace(0, gw - 1.001, shape[1])
    y0 = yi.astype(int)[:, None]; x0 = xi.astype(int)[None, :]
    yf = (yi - yi.astype(int))[:, None]; xf = (xi - xi.astype(int))[None, :]
    yf = yf * yf * (3 - 2 * yf); xf = xf * xf * (3 - 2 * xf)
    a = g[y0, x0]; b = g[y0, x0 + 1]; c = g[y0 + 1, x0]; d = g[y0 + 1, x0 + 1]
    return (a * (1 - xf) + b * xf) * (1 - yf) + (c * (1 - xf) + d * xf) * yf

def mix(c1, c2, t):
    a = np.array(c1, dtype=float); b = np.array(c2, dtype=float)
    return a + (b - a) * t[..., None]

N = 512
y, x = np.mgrid[0:N, 0:N] / (N - 1.0)

# ---- band tee: charcoal heather + lightning bolts + stars -----------------------
heather = 0.035 + 0.018 * smooth_noise((N, N), (120, 120), 71) + 0.012 * smooth_noise((N, N), (300, 300), 72)
img = np.dstack([heather * 0.95, heather * 0.98, heather * 1.04])

def seg_dist(px, py, ax, ay, bx, by):
    vx, vy = bx - ax, by - ay
    wx, wy = px - ax, py - ay
    t = np.clip((wx * vx + wy * vy) / (vx * vx + vy * vy + 1e-9), 0, 1)
    return np.sqrt((px - (ax + t * vx)) ** 2 + (py - (ay + t * vy)) ** 2)

def bolt(cx, cy, s, color, strength=1.0):
    pts = [(0.0, -1.0), (-0.45, -0.05), (-0.05, -0.05), (-0.35, 1.0), (0.55, -0.25), (0.1, -0.25), (0.45, -1.0)]
    d = np.full((N, N), 9.0)
    for i in range(len(pts)):
        ax, ay = cx + pts[i][0] * s, cy + pts[i][1] * s
        bx, by = cx + pts[(i + 1) % len(pts)][0] * s, cy + pts[(i + 1) % len(pts)][1] * s
        d = np.minimum(d, seg_dist(x, y, ax, ay, bx, by))
    mask = np.clip((0.028 - d) / 0.012, 0, 1) * strength
    for ch in range(3):
        img[..., ch] = img[..., ch] * (1 - mask) + color[ch] * mask

def ring(cx, cy, r, thick, color, strength=1.0):
    rr = np.sqrt((x - cx) ** 2 + (y - cy) ** 2)
    mask = np.clip((thick - np.abs(rr - r)) / 0.018, 0, 1) * strength
    for ch in range(3):
        img[..., ch] = img[..., ch] * (1 - mask) + color[ch] * mask

def star(cx, cy, s, color):
    d = np.minimum(np.minimum(seg_dist(x, y, cx - s, cy, cx + s, cy), seg_dist(x, y, cx, cy - s, cx, cy + s)),
                   np.minimum(seg_dist(x, y, cx - s * .6, cy - s * .6, cx + s * .6, cy + s * .6),
                              seg_dist(x, y, cx - s * .6, cy + s * .6, cx + s * .6, cy - s * .6)) * 0.8)
    mask = np.clip((0.022 - d) / 0.01, 0, 1)
    for ch in range(3):
        img[..., ch] = img[..., ch] * (1 - mask) + color[ch] * mask

amber = (0.88, 0.56, 0.16); teal = (0.18, 0.68, 0.64); bone = (0.82, 0.78, 0.68); rust = (0.65, 0.25, 0.16)
bolt(0.24, 0.26, 0.13, amber, 0.92)
bolt(0.76, 0.30, 0.15, teal, 0.9)
bolt(0.50, 0.72, 0.17, amber, 0.88)
bolt(0.12, 0.78, 0.10, bone, 0.8)
bolt(0.88, 0.82, 0.11, rust, 0.85)
ring(0.50, 0.36, 0.15, 0.022, teal, 0.75)
ring(0.50, 0.36, 0.10, 0.016, amber, 0.75)
for (sx, sy, ss) in [(0.38, 0.52, 0.018), (0.66, 0.57, 0.016), (0.30, 0.62, 0.014), (0.82, 0.14, 0.015), (0.16, 0.12, 0.015), (0.62, 0.90, 0.016), (0.42, 0.88, 0.013)]:
    star(sx, sy, ss, bone)
# subtle fabric grain
img *= (0.92 + 0.16 * smooth_noise((N, N), (220, 220), 73))[..., None]
write_png('tee_band.png', img)

# ---- flannel plaid: red/black with cream and teal overcheck --------------------
base = mix([0.20, 0.035, 0.035], [0.34, 0.06, 0.055], 0.5 + 0.5 * np.sin(x * 6 * np.pi))
band_x = (np.sin(x * 12 * np.pi) > 0.55).astype(float) * 0.35
band_y = (np.sin(y * 12 * np.pi) > 0.55).astype(float) * 0.35
dark_x = (np.abs(np.sin(x * 6 * np.pi)) < 0.25).astype(float) * 0.55
dark_y = (np.abs(np.sin(y * 6 * np.pi)) < 0.25).astype(float) * 0.55
imgf = base.copy()
imgf *= (1.0 - 0.35 * dark_x[..., None] - 0.35 * dark_y[..., None]).clip(0.15, 1)
imgf = imgf + (band_x[..., None] + band_y[..., None]) * np.array([0.62, 0.5, 0.36]) * 0.5
thin_x = (np.abs(np.sin(x * 24 * np.pi)) < 0.06).astype(float) * 0.5
thin_y = (np.abs(np.sin(y * 24 * np.pi)) < 0.06).astype(float) * 0.5
imgf = imgf * (1 - thin_x[..., None] * 0.6) + np.array([0.75, 0.72, 0.62]) * thin_x[..., None] * 0.6
imgf = imgf * (1 - thin_y[..., None] * 0.6) + np.array([0.75, 0.72, 0.62]) * thin_y[..., None] * 0.6
weave = 0.5 + 0.25 * np.sin(x * 180 * np.pi) * np.sin(y * 180 * np.pi)
imgf *= (0.84 + 0.26 * weave)[..., None]
write_png('tee_flannel.png', imgf)

# ---- tour tee: vintage cream tie-dye / sunburst ---------------------------------
n1 = smooth_noise((N, N), (7, 7), 81)
n2 = smooth_noise((N, N), (30, 30), 82)
r = np.sqrt((x - 0.5) ** 2 + ((y - 0.48) * 1.05) ** 2)
swirl = 0.5 + 0.5 * np.sin((r * 22 + n1 * 4.5 + n2 * 1.6) * np.pi)
swirl = swirl * (0.65 + 0.35 * smooth_noise((N, N), (12, 12), 83))
imgt = mix([0.78, 0.73, 0.62], [0.86, 0.60, 0.26], np.clip(swirl * 1.25 - 0.1, 0, 1))
imgt = mix(imgt, [0.16, 0.52, 0.5], np.clip((swirl - 0.62) * 2.3, 0, 1) * 0.85)
imgt = mix(imgt, [0.55, 0.2, 0.14], np.clip((0.35 - swirl) * 2.0, 0, 1) * 0.55)
grain = 0.9 + 0.18 * smooth_noise((N, N), (240, 240), 84)
imgt *= grain[..., None]
write_png('tee_tour.png', imgt)
print('garment textures written')
