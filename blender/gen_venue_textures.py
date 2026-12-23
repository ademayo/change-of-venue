import numpy as np, zlib, struct, os

OUT = '/home/gus/Projects/Code/change-of-venue/assets/venues/textures'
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

# --- old dark wood planks (vertical boards with grain, seams, nail heads) -------
planks = 6
px = x * planks
pi = np.floor(px).astype(int) % planks
fx = px - np.floor(px)
rng = np.random.default_rng(11)
tone = np.array([0.86, 0.74, 0.95, 0.80, 0.90, 0.70])[pi]
grain = 0.5 + 0.5 * np.sin((y * 46 + smooth_noise((N, N), (6, 48), 3) * 5 + pi * 1.7) * np.pi)
fine = smooth_noise((N, N), (200, 40), 4)
col = mix([0.115, 0.065, 0.035], [0.29, 0.175, 0.095], 0.45 * grain + 0.25 * fine)
col *= tone[..., None]
seam = np.clip(np.minimum(fx, 1 - fx) * 40, 0, 1)
col *= (0.45 + 0.55 * seam)[..., None]
knot = np.exp(-(((fx - 0.5) / 0.2) ** 2 + ((y * 3 % 1 - 0.5) / 0.1) ** 2)) * 0.15
col *= (1 - knot)[..., None]
write_png('vb_wood_planks.png', col)

# --- scuffed stage floorboards (broader horizontal boards) ----------------------
rows = 8
fy = y * rows
ri = np.floor(fy).astype(int) % rows
gy = fy - np.floor(fy)
offset = (ri * 0.37) % 1.0
gx = (x + offset) % 1.0
grain2 = 0.5 + 0.5 * np.sin((x * 22 + smooth_noise((N, N), (40, 6), 5) * 4 + ri * 2.3) * np.pi)
col2 = mix([0.085, 0.062, 0.045], [0.21, 0.16, 0.115], 0.5 * grain2 + 0.3 * smooth_noise((N, N), (60, 20), 6))
col2 *= np.array([0.86, 0.96, 1.05, 0.9, 0.8, 1.0, 0.92, 0.82])[ri][..., None]
seam2 = np.clip(np.minimum(gy, 1 - gy) * 34, 0, 1)
col2 *= (0.42 + 0.58 * seam2)[..., None]
scuff = smooth_noise((N, N), (30, 30), 9)
col2 = mix(col2, np.clip(col2 * 1.35 + 0.02, 0, 1), np.clip((scuff - 0.62) * 3, 0, 1) * 0.5)
write_png('vb_stage_boards.png', col2)

# --- velvet curtain fabric (fine vertical nap noise + subtle sheen variation) ---
nap = smooth_noise((N, N), (220, 20), 12)
weave = 0.5 + 0.5 * np.sin(x * 190 * np.pi) * 0.5 + 0.5 * np.sin(y * 120 * np.pi) * 0.08
folds = 0.5 + 0.5 * np.sin(x * 14 * np.pi + np.sin(x * 4 * np.pi) * 1.2)
v = 0.62 + 0.25 * nap + 0.16 * folds - 0.08 * (1 - weave)
velvet = mix([0.17, 0.015, 0.03], [0.62, 0.12, 0.16], np.clip(v, 0, 1))
write_png('vb_velvet.png', velvet)

# --- dirty painted brick ---------------------------------------------------------
rows = 10
by = y * rows
ri = np.floor(by).astype(int)
ry = by - np.floor(by)
gx2 = (x * 4 + (ri % 2) * 0.5) % 1.0
mortar = np.minimum(np.minimum(ry, 1 - ry) * 24, np.minimum(gx2, 1 - gx2) * 26)
mortar = np.clip(mortar, 0, 1)
brick_tone = 0.62 + 0.3 * smooth_noise((N, N), (40, 40), 17)
brick_col = mix([0.16, 0.095, 0.075], [0.42, 0.24, 0.18], brick_tone * 0.8 + 0.1 * smooth_noise((N, N), (200, 200), 18))
mortar_col = np.array([0.16, 0.15, 0.14])[None, None, :]
colb = mortar_col + (brick_col - mortar_col) * (0.25 + 0.75 * mortar[..., None])
write_png('vb_brick.png', colb)

# --- dark club concrete / panels ------------------------------------------------
c1 = smooth_noise((N, N), (6, 6), 21)
c2 = smooth_noise((N, N), (40, 40), 22)
c3 = smooth_noise((N, N), (180, 180), 23)
panel = np.clip(np.minimum((x * 4) % 1, 1 - (x * 4) % 1) * 60, 0, 1) * np.clip(np.minimum((y * 3) % 1, 1 - (y * 3) % 1) * 60, 0, 1)
v2 = 0.10 + 0.12 * c1 + 0.06 * c2 + 0.035 * c3
colc = np.dstack([v2 * 0.85, v2 * 0.95, v2 * 1.08])
colc *= (0.55 + 0.45 * panel)[..., None]
write_png('vb_concrete.png', colc)

# --- speaker grille / perforated metal ------------------------------------------
gxx = (x * 28) % 1 - 0.5
gyy = (y * 28 + ((np.floor(x * 28) % 2) * 0.5)) % 1 - 0.5
hole = np.clip(1 - np.sqrt(gxx * gxx + gyy * gyy) * 2.3, 0, 1)
grille = 0.10 + 0.16 * hole + 0.04 * smooth_noise((N, N), (100, 100), 31)
colg = np.dstack([grille, grille * 1.02, grille * 1.12])
write_png('vb_grille.png', colg)

# --- night grass / festival field ------------------------------------------------
n1 = smooth_noise((N, N), (8, 8), 41)
n2 = smooth_noise((N, N), (90, 90), 42)
n3 = smooth_noise((N, N), (240, 240), 43)
grass = mix([0.07, 0.11, 0.055], [0.19, 0.28, 0.115], np.clip(0.35 * n1 + 0.45 * n2 + 0.25 * n3, 0, 1))
dirt = smooth_noise((N, N), (5, 5), 44)
grass = mix(grass, np.array([0.17, 0.13, 0.085])[None, None, :], np.clip((dirt - 0.63) * 3.0, 0, 1) * 0.5)
write_png('vb_grass.png', grass)

# --- brushed dark metal / truss -------------------------------------------------
streak = smooth_noise((N, N), (180, 6), 51)
streak2 = smooth_noise((N, N), (40, 40), 52)
metal = 0.16 + 0.18 * streak + 0.10 * streak2
colmet = np.dstack([metal * 0.88, metal * 0.96, metal * 1.12])
write_png('vb_metal.png', colmet)

print('venue textures written to', OUT)

# --- LED screen content: panel grid, diode cells, abstract arena visuals ---------
N2 = 512
y2, x2 = np.mgrid[0:N2, 0:N2] / (N2 - 1.0)
rng = np.random.default_rng(77)
# dark navy base with cyan/magenta geometric shapes + bright bars
img = np.zeros((N2, N2, 3), dtype=float)
img[..., 0] = 0.012; img[..., 1] = 0.018; img[..., 2] = 0.045
# vertical colour gradients
img[..., 0] += 0.55 * np.exp(-((x2 - 0.18) / 0.16) ** 2) * (0.35 + 0.65 * (1 - y2))
img[..., 1] += 0.45 * np.exp(-((x2 - 0.18) / 0.16) ** 2) * (0.25 + 0.75 * (1 - y2))
img[..., 2] += 0.65 * np.exp(-((x2 - 0.18) / 0.22) ** 2) * (0.2 + 0.8 * (1 - y2))
img[..., 0] += 0.72 * np.exp(-((x2 - 0.82) / 0.14) ** 2) * (0.25 + 0.75 * y2)
img[..., 2] += 0.62 * np.exp(-((x2 - 0.82) / 0.17) ** 2) * (0.25 + 0.75 * y2)
# diagonal light streaks
for k in range(3):
    line = np.abs((x2 * 0.5 + y2 * 0.5) - (0.3 + k * 0.22))
    band = np.exp(-(line / 0.028) ** 2)
    c = [0.2, 0.85, 1.0] if k != 1 else [1.0, 0.25, 0.65]
    for ch in range(3):
        img[..., ch] += band * c[ch] * 0.75
# horizontal ticker bars bottom
bars = ((x2 * 90) % 1 > 0.35) & (y2 > 0.84) & (y2 < 0.92)
for ch in range(3):
    img[..., ch] = np.where(bars, [0.95, 0.82, 0.58][ch], img[..., ch])
# blocky text-like clusters center top
for k in range(5):
    cx = 0.28 + k * 0.11
    m = (np.abs(x2 - cx) < 0.03) & (y2 > 0.12) & (y2 < 0.3)
    for ch in range(3):
        img[..., ch] = np.where(m, [0.9, 0.94, 0.98][ch] * 0.7, img[..., ch])
# LED diode grid + panel seams
cell_u = (x2 * 128) % 1.0; cell_v = (y2 * 80) % 1.0
diode = np.clip(0.55 + 0.45 * np.cos((cell_u - 0.5) * np.pi) * np.cos((cell_v - 0.5) * np.pi), 0, 1)
img *= (0.72 + 0.34 * diode)[..., None]
seam_x = np.clip(np.minimum((x2 * 4) % 1, 1 - (x2 * 4) % 1) * 90, 0, 1)
seam_y = np.clip(np.minimum((y2 * 3) % 1, 1 - (y2 * 3) % 1) * 90, 0, 1)
img *= (0.35 + 0.65 * np.minimum(seam_x, seam_y))[..., None]
write_png('vb_led_content.png', img)

# --- festival canvas/banner fabric (weave + subtle folds) ------------------------
N3 = 512
y3, x3 = np.mgrid[0:N3, 0:N3] / (N3 - 1.0)
weave = 0.5 + 0.25 * np.sin(x3 * 260 * np.pi) + 0.25 * np.sin(y3 * 260 * np.pi)
n3 = smooth_noise((N3, N3), (30, 30), 61)
fold = 0.5 + 0.5 * np.sin(x3 * 7 * np.pi + np.sin(y3 * 3 * np.pi) * 0.8)
val = 0.55 + 0.18 * n3 + 0.18 * fold + 0.08 * weave
canvas = np.dstack([val * 0.95, val * 0.9, val * 0.82])
write_png('vb_canvas.png', canvas)
print('extra venue textures written')

# --- LED content v2: stronger diode grid, saturated non-white peaks, second variant
def finish_led(img):
    # clamp peaks below white, add diode cell grid + panel seams
    img = np.clip(img, 0, 0.8)
    di = np.clip(0.5 + 0.5 * np.cos((cell_u - 0.5) * np.pi) * np.cos((cell_v - 0.5) * np.pi), 0, 1)
    img *= (0.45 + 0.55 * di)[..., None]
    img *= (0.28 + 0.72 * np.minimum(seam_x, seam_y))[..., None]
    return img

imgA = finish_led(img * 0.86)
write_png('vb_led_content.png', imgA)

img2 = np.zeros((N2, N2, 3), dtype=float)
img2[..., 0] = 0.01; img2[..., 1] = 0.015; img2[..., 2] = 0.04
# equalizer bars
for k in range(12):
    cx = 0.06 + k * 0.078
    h = 0.18 + 0.45 * abs(np.sin(k * 1.9 + 0.6))
    m = (np.abs(x2 - cx) < 0.025) & (y2 > 0.78 - h) & (y2 < 0.78)
    c = [0.1, 0.85, 0.95] if k % 3 != 0 else [0.95, 0.2, 0.6]
    for ch in range(3):
        img2[..., ch] = np.where(m, c[ch] * 0.85, img2[..., ch])
# concentric ring emblem center-top
rr = np.sqrt((x2 - 0.5) ** 2 + ((y2 - 0.32) * 1.2) ** 2)
ring = (np.abs(rr - 0.16) < 0.03)
for ch, v in enumerate([1.0, 0.55, 0.2]):
    img2[..., ch] = np.where(ring, v * 0.9, img2[..., ch])
dot = (rr < 0.055)
for ch, v in enumerate([0.2, 0.9, 1.0]):
    img2[..., ch] = np.where(dot, v * 0.85, img2[..., ch])
# scanlines + text-like blocks
for k in range(6):
    bx = 0.14 + k * 0.13
    m = (np.abs(x2 - bx) < 0.04) & (y2 > 0.88) & (y2 < 0.94)
    for ch in range(3):
        img2[..., ch] = np.where(m, [0.92, 0.86, 0.7][ch] * 0.6, img2[..., ch])
write_png('vb_led_content_b.png', finish_led(img2 * 0.95))
print('led v2 written')

# --- soft star sprite ------------------------------------------------------------
S = 64
ys, xs = np.mgrid[0:S, 0:S] / (S - 1.0)
r = np.sqrt((xs - 0.5) ** 2 + (ys - 0.5) ** 2)
a = np.clip(1.0 - r * 2.6, 0, 1) ** 2.2
star = np.dstack([np.ones((S, S)) * 0.9, np.ones((S, S)) * 0.94, np.ones((S, S)) * 1.0, a])
img8 = (np.clip(star, 0, 1) * 255 + 0.5).astype(np.uint8)
raw = b''.join(b'\x00' + img8[y].tobytes() for y in range(S))
def chunk4(tag, data):
    return struct.pack('>I', len(data)) + tag + data + struct.pack('>I', zlib.crc32(tag + data) & 0xffffffff)
png = b'\x89PNG\r\n\x1a\n' + chunk4(b'IHDR', struct.pack('>IIBBBBB', S, S, 8, 6, 0, 0, 0)) + chunk4(b'IDAT', zlib.compress(raw, 9)) + chunk4(b'IEND', b'')
open(os.path.join(OUT, 'vb_star.png'), 'wb').write(png)
print('star sprite written')
