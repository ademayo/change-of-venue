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
dx = x - 0.5; dy = y - 0.5
r = np.sqrt(dx * dx + dy * dy)

def radial(stops, rx=0.58, ry=0.58, seed=1, wav=0.06):
    d = np.sqrt((dx / rx) ** 2 + (dy / ry) ** 2)
    d = np.clip(d + (smooth_noise((N, N), (16, 16), seed) - 0.5) * wav, 0, 1.3)
    ds = [s[0] for s in stops]
    return np.dstack([np.interp(d, ds, [s[1][c] for s in stops]) for c in range(3)])

def grain(seed, vertical=True, fine=True):
    if vertical:
        g = 0.55 * smooth_noise((N, N), (3, 150), seed) + 0.45 * smooth_noise((N, N), (8, 50), seed + 1)
    else:
        g = 0.55 * smooth_noise((N, N), (150, 3), seed) + 0.45 * smooth_noise((N, N), (50, 8), seed + 1)
    f = smooth_noise((N, N), (250, 100), seed + 2) if fine else np.full((N, N), 0.5)
    return g, f

def flame(seed, freq=12.0):
    return 0.5 + 0.5 * np.sin((y * freq + smooth_noise((N, N), (5, 18), seed) * 2.1) * np.pi)

# Slab: butterscotch blonde ash
g, f = grain(11)
base = mix([0.90, 0.74, 0.36], [0.62, 0.41, 0.14], np.clip((r - 0.20) / 0.50, 0, 1))
col = base * (0.80 + 0.36 * g + 0.08 * f)[..., None]
write_png('guitar_slab_top.png', col)

# Carved: warm honey-amber flame maple burst
g, f = grain(21)
fl = flame(22, 11.0)
stops = [(0.0, [0.93, 0.71, 0.29]), (0.30, [0.87, 0.55, 0.17]), (0.55, [0.68, 0.30, 0.07]),
         (0.78, [0.36, 0.10, 0.025]), (0.93, [0.13, 0.035, 0.012]), (1.0, [0.06, 0.02, 0.01])]
col = radial(stops, seed=23) * (0.86 + 0.18 * g + 0.16 * (fl - 0.5) + 0.06 * f)[..., None]
write_png('guitar_carved_top.png', col)

# Reverse: deep cherry sunburst flame
g, f = grain(31)
fl = flame(32, 10.0)
stops = [(0.0, [0.90, 0.48, 0.14]), (0.28, [0.80, 0.30, 0.07]), (0.50, [0.56, 0.09, 0.035]),
         (0.72, [0.30, 0.028, 0.022]), (0.88, [0.10, 0.01, 0.012]), (1.0, [0.035, 0.006, 0.008])]
col = radial(stops, seed=33) * (0.86 + 0.20 * g + 0.14 * (fl - 0.5) + 0.05 * f)[..., None]
write_png('guitar_reverse_top.png', col)

# Arrow: cherry red flame
g, f = grain(41)
fl = flame(42, 9.0)
base = mix([0.70, 0.085, 0.065], [0.24, 0.012, 0.02], np.clip((r - 0.20) / 0.52, 0, 1))
col = base * (0.88 + 0.15 * g + 0.12 * (fl - 0.5) + 0.05 * f)[..., None]
write_png('guitar_arrow_top.png', col)

# Natural korina (wedge guitar & wedge bass)
g, f = grain(51)
streak = smooth_noise((N, N), (4, 70), 52)
col = mix([0.91, 0.75, 0.44], [0.56, 0.38, 0.15], np.clip(0.20 + 0.58 * g + 0.26 * streak, 0, 1))
col *= (0.86 + 0.22 * streak + 0.06 * f)[..., None]
col = mix(col, [0.48, 0.30, 0.11], np.clip((r - 0.42) / 0.28, 0, 1) * 0.45)
write_png('korina_natural_top.png', col)

# Semi-hollow guitar: cherry flame maple with soft burst
g, f = grain(61)
fl = flame(62, 13.0)
stops = [(0.0, [0.76, 0.11, 0.08]), (0.45, [0.64, 0.075, 0.065]), (0.74, [0.42, 0.032, 0.042]),
         (0.92, [0.18, 0.014, 0.024]), (1.0, [0.07, 0.008, 0.014])]
col = radial(stops, seed=63) * (0.86 + 0.14 * g + 0.18 * (fl - 0.5) + 0.05 * f)[..., None]
write_png('guitar_semi_top.png', col)

# Offset bass: natural ash blonde
g, f = grain(71)
col = mix([0.91, 0.80, 0.57], [0.62, 0.47, 0.24], np.clip(0.15 + 0.65 * g + 0.15 * f, 0, 1))
col *= (0.88 + 0.16 * f)[..., None]
col = mix(col, [0.58, 0.42, 0.20], np.clip((r - 0.44) / 0.26, 0, 1) * 0.35)
write_png('bass_offset_top.png', col)

# Reverse bass: classic 3-tone sunburst
g, f = grain(81)
stops = [(0.0, [0.94, 0.68, 0.26]), (0.30, [0.86, 0.48, 0.13]), (0.52, [0.62, 0.20, 0.05]),
         (0.72, [0.28, 0.06, 0.025]), (0.88, [0.05, 0.014, 0.01]), (1.0, [0.012, 0.007, 0.007])]
col = radial(stops, seed=82) * (0.86 + 0.24 * g + 0.07 * f)[..., None]
write_png('bass_reverse_top.png', col)

# Compact bass: deep cherry red
g, f = grain(91)
base = mix([0.68, 0.075, 0.055], [0.22, 0.010, 0.018], np.clip((r - 0.22) / 0.50, 0, 1))
col = base * (0.88 + 0.17 * g + 0.06 * f)[..., None]
write_png('bass_compact_top.png', col)

# Semi-hollow bass: violin amber-to-brown burst
g, f = grain(101)
stops = [(0.0, [0.93, 0.67, 0.27]), (0.32, [0.80, 0.43, 0.12]), (0.56, [0.48, 0.19, 0.05]),
         (0.78, [0.20, 0.06, 0.02]), (1.0, [0.06, 0.02, 0.008])]
col = radial(stops, seed=102) * (0.86 + 0.24 * g + 0.07 * f)[..., None]
write_png('bass_semi_top.png', col)
print('generic instrument textures written')
