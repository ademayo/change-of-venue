import numpy as np, zlib, struct, os

OUT = '/home/gus/Projects/Code/change-of-venue/assets/instruments/textures'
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

N = 1024
y, x = np.mgrid[0:N, 0:N] / (N - 1.0)
rng = np.random.default_rng(7)

def smooth_noise(shape, grid):
    gh, gw = grid
    g = rng.random((gh, gw))
    yi = np.linspace(0, gh - 1.001, shape[0]); xi = np.linspace(0, gw - 1.001, shape[1])
    y0 = yi.astype(int)[:, None]; x0 = xi.astype(int)[None, :]
    yf = (yi - yi.astype(int))[:, None]; xf = (xi - xi.astype(int))[None, :]
    yf = yf * yf * (3 - 2 * yf); xf = xf * xf * (3 - 2 * xf)
    a = g[y0, x0]; b = g[y0, x0 + 1]; c = g[y0 + 1, x0]; d = g[y0 + 1, x0 + 1]
    return (a * (1 - xf) + b * xf) * (1 - yf) + (c * (1 - xf) + d * xf) * yf

def mix(c1, c2, t):
    c1 = np.array(c1, dtype=float); c2 = np.array(c2, dtype=float)
    return c1 + (c2 - c1) * t[..., None]

# --- Electric guitar: amber sunburst flame maple ---------------------------------
grain = 0.5 * np.sin((x * 34 + smooth_noise((N, N), (14, 5)) * 4.0) * np.pi) + 0.5
fine = smooth_noise((N, N), (260, 90))
flame = 0.55 * (0.5 + 0.5 * np.sin((y * 30 + smooth_noise((N, N), (8, 28)) * 3.0) * np.pi))
streak = 0.65 * grain + 0.35 * flame
center = np.array([0.5, 0.58])
dx = (x - center[0]) / 0.56
dy = (y - center[1]) / 0.58
d = np.sqrt(dx * dx + dy * dy)
d = np.clip(d + (smooth_noise((N, N), (24, 24)) - 0.5) * 0.08, 0, 1.4)
base = mix([0.93, 0.58, 0.20], [0.56, 0.23, 0.06], np.clip((d - 0.25) / 0.55, 0, 1))
edge = np.clip((d - 0.72) / 0.22, 0, 1)
col = mix(base, [0.06, 0.025, 0.012], edge ** 1.2)
col *= (0.72 + 0.46 * streak)[..., None]
col *= (0.90 + 0.20 * fine)[..., None]
write_png('electric_guitar_top.png', col)

# --- Acoustic top: spruce ---------------------------------------------------------
lines = np.clip(0.5 + 0.5 * np.sin((x * 120 + smooth_noise((N, N), (10, 40)) * 3.0) * np.pi), 0, 1)
fineg = smooth_noise((N, N), (220, 40))
base = mix([0.87, 0.72, 0.47], [0.68, 0.49, 0.27], 0.35 * lines + 0.25 * fineg)
# subtle warm center
r = np.sqrt((x - 0.5) ** 2 + (y - 0.55) ** 2)
base *= (0.93 + 0.12 * np.exp(-r * 2.2))[..., None]
write_png('acoustic_top.png', base)

# --- Rosewood / ebony fretboard ---------------------------------------------------
streak = smooth_noise((N // 4, N // 4), (120, 16)); streak = np.kron(streak, np.ones((4, 4)))
fine = smooth_noise((N, N), (300, 20))
col = mix([0.105, 0.062, 0.042], [0.20, 0.12, 0.075], 0.55 * streak + 0.25 * fine)
write_png('fretboard_rosewood.png', col)

# --- Maple neck -------------------------------------------------------------------
streak = smooth_noise((N // 4, N // 4), (160, 20)); streak = np.kron(streak, np.ones((4, 4)))
fine = smooth_noise((N, N), (300, 30))
col = mix([0.85, 0.67, 0.41], [0.96, 0.82, 0.57], 0.55 * streak + 0.3 * fine)
write_png('maple_neck.png', col)

# --- Mahogany sides/back ----------------------------------------------------------
streak = smooth_noise((N // 4, N // 4), (140, 20)); streak = np.kron(streak, np.ones((4, 4)))
col = mix([0.19, 0.075, 0.04], [0.38, 0.16, 0.075], 0.6 * streak + 0.2 * smooth_noise((N, N), (60, 60)))
write_png('mahogany.png', col)

# --- Electric bass: black cherry gloss --------------------------------------------
gloss = 0.92 + 0.08 * smooth_noise((N, N), (14, 14))
col = np.dstack([0.035 * gloss, 0.028 * gloss, 0.032 * gloss])
write_png('bass_black.png', col)

# --- Drum wrap: deep teal sparkle --------------------------------------------------
sp = rng.random((N, N))
sp = (sp > 0.972).astype(float) * rng.random((N, N))
sp2 = (rng.random((N, N)) > 0.994).astype(float)
g = smooth_noise((N, N), (30, 30))
base = mix([0.018, 0.085, 0.105], [0.03, 0.20, 0.23], 0.35 + 0.35 * g)
base += (sp * 0.50 + sp2 * 0.75)[..., None] * np.array([0.55, 0.82, 0.86])
write_png('drum_teal_sparkle.png', base)

# --- White coated drum head -------------------------------------------------------
g = smooth_noise((N, N), (40, 40)) * 0.08 + smooth_noise((N, N), (200, 200)) * 0.04
col = np.dstack([0.88 + g, 0.86 + g, 0.80 + g])
write_png('drum_head.png', col)
print('textures written')

# --- Upgraded Fender-style finishes (own RNG so earlier textures stay identical) ---
rng = np.random.default_rng(23)

def burst(cx, cy, rx, ry, stops, vstreak, wav=0.05):
    dx = (x - cx) / rx
    dy = (y - cy) / ry
    d = np.sqrt(dx * dx + dy * dy)
    d = np.clip(d + (smooth_noise((N, N), (18, 18)) - 0.5) * wav, 0.0, 1.25)
    ds = [s[0] for s in stops]
    col = np.dstack([np.interp(d, ds, [s[1][c] for s in stops]) for c in range(3)])
    col *= vstreak[..., None]
    return col

# Strat 3-tone sunburst: amber heart -> red-brown band -> black edge, subtle alder grain
grainv = 0.55 * smooth_noise((N, N), (3, 190)) + 0.45 * smooth_noise((N, N), (7, 70))
finev = smooth_noise((N, N), (320, 120))
flame = 0.5 + 0.5 * np.sin((y * 9.0 + smooth_noise((N, N), (4, 16)) * 2.0) * np.pi)
strength = 0.86 + 0.20 * grainv + 0.07 * finev + 0.06 * (flame - 0.5)
stops = [
    (0.00, [0.93, 0.70, 0.28]),
    (0.34, [0.88, 0.55, 0.16]),
    (0.55, [0.66, 0.26, 0.075]),
    (0.72, [0.36, 0.085, 0.035]),
    (0.86, [0.075, 0.022, 0.014]),
    (1.00, [0.018, 0.010, 0.008]),
]
write_png('electric_guitar_top.png', burst(0.50, 0.50, 0.58, 0.58, stops, strength))

# P-bass sunburst: darker, redder 1960s burst with tighter amber centre
fineb = smooth_noise((N, N), (300, 110))
grainsb = 0.55 * smooth_noise((N, N), (3, 180)) + 0.45 * smooth_noise((N, N), (6, 60))
strengthb = 0.86 + 0.20 * grainsb + 0.05 * fineb
stops_bass = [
    (0.00, [0.88, 0.58, 0.20]),
    (0.28, [0.80, 0.44, 0.12]),
    (0.50, [0.56, 0.18, 0.055]),
    (0.68, [0.30, 0.060, 0.028]),
    (0.84, [0.060, 0.018, 0.012]),
    (1.00, [0.014, 0.008, 0.007]),
]
write_png('bass_sunburst.png', burst(0.50, 0.50, 0.58, 0.58, stops_bass, strengthb))

# Tortoiseshell pickguard: warm amber-brown base with dark mottled blotches and flecks
t1 = smooth_noise((N, N), (7, 7))
t2 = smooth_noise((N, N), (20, 20))
t3 = smooth_noise((N, N), (64, 64))
t4 = smooth_noise((N, N), (130, 130))
tm = np.clip((t1 * 0.50 + t2 * 0.32 + t3 * 0.18 - 0.43) * 5.2, 0.0, 1.0)
tcol = mix([0.36, 0.115, 0.030], [0.022, 0.008, 0.006], tm)
tcol = mix(tcol, [0.68, 0.27, 0.055], np.clip((t4 - 0.74) * 4.0, 0.0, 1.0) * (1.0 - tm) * 0.55)
write_png('tortoise.png', tcol)
print('upgraded textures written')
