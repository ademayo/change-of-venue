"""Bake MakeHuman face targets into the character GLBs as glTF morph targets.

The character GLBs ship without blend shapes. This adds six symmetric face
controls (jaw, chin, cheeks, nose width, nose length, lips), each with a
positive and negative blend shape, using the CC0 targets bundled with MPFB.
Run with plain Python + numpy; it only reads the MPFB data folder.
"""

import glob
import gzip
import json
import os
import struct
import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
MPFB = os.environ.get(
    "MPFB_DATA",
    os.path.expanduser("~/.config/blender/5.2/extensions/blender_org/mpfb/data"),
)
TARGETS = os.path.join(MPFB, "targets")
BASE_OBJ = os.path.join(MPFB, "3dobjs", "base.obj")

# (blend shape name, [(target file, weight), ...])
SHAPES = [
    ("JawNarrow", [("chin/chin-width-decr", 1.0)]),
    ("JawWide", [("chin/chin-width-incr", 1.0)]),
    ("ChinShort", [("chin/chin-height-decr", 1.0)]),
    ("ChinLong", [("chin/chin-height-incr", 1.0)]),
    ("CheeksLean", [("cheek/l-cheek-volume-decr", 1.0), ("cheek/r-cheek-volume-decr", 1.0)]),
    ("CheeksFull", [("cheek/l-cheek-volume-incr", 1.0), ("cheek/r-cheek-volume-incr", 1.0)]),
    ("NoseNarrow", [("nose/nose-scale-horiz-decr", 1.0)]),
    ("NoseWide", [("nose/nose-scale-horiz-incr", 1.0)]),
    ("NoseShort", [("nose/nose-scale-vert-decr", 1.0)]),
    ("NoseLong", [("nose/nose-scale-vert-incr", 1.0)]),
    ("LipsThin", [("mouth/mouth-upperlip-volume-decr", 1.0), ("mouth/mouth-lowerlip-volume-decr", 1.0)]),
    ("LipsFull", [("mouth/mouth-upperlip-volume-incr", 1.0), ("mouth/mouth-lowerlip-volume-incr", 1.0)]),
]


def load_obj():
    faces = []
    with open(BASE_OBJ, "r", encoding="utf-8") as f:
        for line in f:
            if line.startswith("f "):
                idx = [int(p.split("/")[0]) - 1 for p in line.split()[1:]]
                if max(idx) < 13380:
                    faces.append(idx)
    return faces


def load_target(name):
    values = []
    with gzip.open(os.path.join(TARGETS, name + ".target.gz"), "rt", encoding="utf-8") as f:
        for line in f:
            line = line.strip()
            if not line or line.startswith("#") or line.startswith('"'):
                continue
            parts = line.split()
            values.append([int(parts[0]), float(parts[1]), float(parts[2]), float(parts[3])])
    return values


def read_glb(path):
    data = open(path, "rb").read()
    magic, version, _ = struct.unpack("<4sII", data[:12])
    assert magic == b"glTF" and version == 2
    offset = 12
    chunks = []
    while offset < len(data):
        length, kind = struct.unpack("<I4s", data[offset:offset + 8])
        chunks.append((kind, data[offset + 8:offset + 8 + length]))
        offset += 8 + length
    doc = json.loads(chunks[0][1].decode("utf-8"))
    binary = bytearray(chunks[1][1]) if len(chunks) > 1 else bytearray()
    return doc, binary


def write_glb(path, doc, binary):
    while len(binary) % 4:
        binary.append(0)
    doc["buffers"][0]["byteLength"] = len(binary)
    json_bytes = bytearray(json.dumps(doc, separators=(",", ":")).encode("utf-8"))
    while len(json_bytes) % 4:
        json_bytes.append(0x20)
    total = 12 + 8 + len(json_bytes) + 8 + len(binary)
    out = bytearray()
    out += struct.pack("<4sII", b"glTF", 2, total)
    out += struct.pack("<I4s", len(json_bytes), b"JSON") + json_bytes
    out += struct.pack("<I4s", len(binary), b"BIN\x00") + binary
    open(path, "wb").write(out)


def accessor_array(doc, binary, index):
    acc = doc["accessors"][index]
    view = doc["bufferViews"][acc["bufferView"]]
    dtype = {5126: np.float32, 5123: np.uint16, 5121: np.uint8, 5125: np.uint32}[acc["componentType"]]
    comps = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}[acc["type"]]
    start = view.get("byteOffset", 0) + acc.get("byteOffset", 0)
    arr = np.frombuffer(binary, dtype=dtype, count=acc["count"] * comps, offset=start)
    return arr.reshape(acc["count"], comps) if comps > 1 else arr


def vertex_normals(positions, triangles):
    normals = np.zeros_like(positions, dtype=np.float64)
    a = positions[triangles[:, 0]]
    b = positions[triangles[:, 1]]
    c = positions[triangles[:, 2]]
    face = np.cross(b - a, c - a)
    for k in range(3):
        np.add.at(normals, triangles[:, k], face)
    length = np.linalg.norm(normals, axis=1, keepdims=True)
    length[length == 0] = 1.0
    return normals / length


def build_mapping(faces, triangles):
    base_tris = []
    for f in faces:
        for k in range(1, len(f) - 1):
            base_tris.append((f[0], f[k], f[k + 1]))
    assert len(base_tris) == len(triangles), (len(base_tris), len(triangles))
    return base_tris


def bake(path, faces):
    doc, binary = read_glb(path)
    prim = doc["meshes"][0]["primitives"][0]
    positions = accessor_array(doc, binary, prim["attributes"]["POSITION"]).astype(np.float64)
    triangles = accessor_array(doc, binary, prim["indices"]).astype(np.int64).reshape(-1, 3)
    base_tris = build_mapping(faces, triangles)

    glb_to_base = {}
    for gt, bt in zip(triangles, base_tris):
        for g, b in zip(gt, bt):
            glb_to_base[int(g)] = int(b)

    base_normals = vertex_normals(positions, triangles)

    def shape_delta(target_list):
        per_base = {}
        for name, weight in target_list:
            for idx, x, y, z in load_target(name):
                if idx in per_base:
                    per_base[idx] += np.array([x, y, z]) * 0.1 * weight
                else:
                    per_base[idx] = np.array([x, y, z]) * 0.1 * weight
        delta = np.zeros_like(positions)
        for g, b in glb_to_base.items():
            if b in per_base:
                delta[g] = per_base[b]
        return delta

    # Drop any previous morph targets from the primitive but keep prior binary data.
    prim.pop("targets", None)
    names = []
    target_refs = []

    def add_accessor(arr, include_bounds):
        while len(binary) % 4:
            binary.append(0)
        offset = len(binary)
        raw = arr.astype(np.float32).tobytes()
        binary.extend(raw)
        doc["bufferViews"].append({
            "buffer": 0,
            "byteOffset": offset,
            "byteLength": len(raw),
            "target": 34962,
        })
        acc = {
            "bufferView": len(doc["bufferViews"]) - 1,
            "componentType": 5126,
            "count": int(len(arr)),
            "type": "VEC3",
        }
        if include_bounds:
            acc["min"] = arr.min(axis=0).astype(float).tolist()
            acc["max"] = arr.max(axis=0).astype(float).tolist()
        doc["accessors"].append(acc)
        return len(doc["accessors"]) - 1

    for shape_name, target_list in SHAPES:
        delta = shape_delta(target_list)
        moved = positions + delta
        new_normals = vertex_normals(moved, triangles)
        normal_delta = new_normals - base_normals
        names.append(shape_name)
        target_refs.append({
            "POSITION": add_accessor(delta, True),
            "NORMAL": add_accessor(normal_delta, False),
        })

    prim["targets"] = target_refs
    mesh = doc["meshes"][0]
    mesh["weights"] = [0.0] * len(names)
    mesh.setdefault("extras", {})["targetNames"] = names
    write_glb(path, doc, binary)
    print(f"{os.path.basename(path)}: {len(names)} blend shapes")


def main():
    faces = load_obj()
    for path in sorted(glob.glob(os.path.join(ROOT, "assets", "characters", "*.glb"))):
        bake(path, faces)


if __name__ == "__main__":
    main()
