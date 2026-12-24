"""Convert the four specified Sketchfab exports to the flat GLB subset used by AutoPulse."""

import io
import json
import struct
import subprocess
import sys
import tempfile
from collections import defaultdict
from pathlib import Path

import numpy as np
from geom import read, split
from PIL import Image

COLORS = dict(
    paint="6293ca",
    rim="a2b1c0",
    tire="1b1c21",
    black="10121a",
    dark="242830",
    trim="3c4149",
    seat="aa9078",
    cloth="c5c0b6",
    white="eceae2",
    chrome="bfc9d0",
    steel="777d83",
    glass="213246",
    red="b71322",
    amber="f6a44a",
    led="effbff",
    ice="94dfff",
    wood="965837",
    plastic="454a52",
    piano="101319",
    leather="433531",
    brake="b01e21",
    rubber="191c23",
)


class Car:
    def __init__(self, name):
        self.name = name
        self.groups = defaultdict(list)
        self.textures = {}
        self.sources = []

    def source(self, name):
        self.d, items, self.bin = read(name)
        self.sources.append(self.d["asset"]["extras"])
        return items

    def texture(self, mat, index, limit=1024):
        if mat in self.textures:
            return mat
        src = self.d["textures"][index]["source"]
        v = self.d["bufferViews"][self.d["images"][src]["bufferView"]]
        a = v.get("byteOffset", 0)
        pic = Image.open(io.BytesIO(self.bin[a : a + v["byteLength"]])).convert("RGB")
        pic.thumbnail((limit, limit))
        file = io.BytesIO()
        pic.save(file, "JPEG", quality=92, subsampling=0)
        self.textures[mat] = file.getvalue()
        return mat

    def add(self, key, mat, p, n, t, uv=None):
        if not len(t):
            return
        use, idx = np.unique(t, return_inverse=True)
        v = np.column_stack(
            [
                p[use],
                n[use],
                uv[use]
                if mat in self.textures and uv is not None
                else np.zeros((len(use), 2)),
            ]
        )
        self.groups[key, mat].append((v.astype("f"), idx.flatten()))

    def piece(self, key, mat, p, n, t, uv=None):
        # Replace side and axle tokens in both part names and hinge references.
        pieces = [(key, t)]
        for token, axis, a, b in [("?", 2, "L", "R"), ("*", 0, "B", "F")]:
            if token not in key:
                continue
            chunks = []
            for k, tri in pieces:
                mask = p[tri, axis].mean(1) < 0
                chunks.extend(
                    [
                        (k.replace(token, a), tri[mask]),
                        (k.replace(token, b), tri[~mask]),
                    ]
                )
            pieces = chunks
        for k, tri in pieces:
            self.add(k, mat, p, n, tri, uv)

    def box(self, key, mat, center, dims):
        for i in range(3):
            for sign in [-1, 1]:
                sides = np.roll(
                    [[sign, 1, 1], [sign, -1, 1], [sign, -1, -1], [sign, 1, -1]],
                    i,
                    axis=1,
                )
                n = np.zeros((4, 3))
                n[:, i] = sign
                t = np.array([[0, 1, 2], [2, 3, 0]])
                self.add(
                    key,
                    mat,
                    center + sides * np.array(dims) / 2,
                    n,
                    t if sign == 1 else t[:, ::-1],
                )

    def save(self):
        doc = dict(
            asset=dict(
                version="2.0", generator="AutoPulse", extras=dict(sources=self.sources)
            ),
            nodes=[],
            meshes=[],
            materials=[],
            accessors=[],
            bufferViews=[],
            images=[],
            textures=[],
        )
        buf = bytearray()

        def view(data):
            doc["bufferViews"].append(
                dict(buffer=0, byteOffset=len(buf), byteLength=len(data))
            )
            buf.extend(data)
            buf.extend(bytes(-len(buf) % 4))
            return len(doc["bufferViews"]) - 1

        def acc(a, size=1):
            spec = dict(
                bufferView=view(a.tobytes()),
                componentType=5126 if size > 1 else 5125,
                count=len(a),
                type="SCALAR" if size == 1 else "VEC" + str(size),
            )
            if size == 3:
                spec.update(min=a.min(0).tolist(), max=a.max(0).tolist())
            doc["accessors"].append(spec)
            return len(doc["accessors"]) - 1

        materials = {}
        meshes = defaultdict(list)
        with tempfile.TemporaryDirectory() as tmp:
            src = Path(tmp) / "vertices"
            dst = Path(tmp) / "indices"
            vs = []
            with src.open("wb") as stream:
                for (key, mat), group in self.groups.items():
                    offsets = np.cumsum([0] + [len(v) for v, t in group])
                    vertices = np.vstack([v for v, t in group])
                    indices = np.concatenate(
                        [t + offsets[i] for i, (v, t) in enumerate(group)]
                    ).astype("I")
                    ratio = {"Sedan": 0.24, "Hatchback": 0.09, "Crossover": 0.70}[
                        self.name
                    ]
                    if key.startswith(("badge", "mirror", "rim", "handle", "wiper")):
                        ratio *= 0.47
                    if mat == "paint" or key.startswith(
                        ("door", "wing", "hood", "nose", "tail")
                    ):
                        ratio = max(ratio, 0.34)
                    target = max(48, round(len(indices) * ratio / 3)) * 3
                    stream.write(
                        struct.pack("<3I", len(vertices), len(indices), target)
                    )
                    stream.write(vertices.tobytes())
                    stream.write(indices.tobytes())
                    vs.append(vertices)
            subprocess.run(
                ["node", Path(__file__).with_name("simplify.mjs"), src, dst], check=True
            )
            count = 0
            with dst.open("rb") as stream:
                for (key, mat), verts in zip(self.groups, vs):
                    num = struct.unpack("<I", stream.read(4))[0]
                    if not num:
                        continue
                    ids, indices = np.unique(
                        np.frombuffer(stream.read(num * 4), "I"), return_inverse=True
                    )
                    v = verts[ids]
                    attrs = dict(POSITION=acc(v[:, :3], 3), NORMAL=acc(v[:, 3:6], 3))
                    if mat in self.textures:
                        attrs["TEXCOORD_0"] = acc(v[:, 6:], 2)
                    if mat not in materials:
                        rgb = bytes.fromhex(COLORS.get(mat, "ffffff"))
                        pbr = dict(baseColorFactor=[c / 255 for c in rgb] + [1])
                        if mat in self.textures:
                            pbr["baseColorTexture"] = dict(index=len(doc["textures"]))
                            doc["textures"].append(dict(source=len(doc["images"])))
                            doc["images"].append(
                                dict(
                                    mimeType="image/jpeg",
                                    bufferView=view(self.textures[mat]),
                                )
                            )
                        materials[mat] = len(materials)
                        doc["materials"].append(
                            dict(name=mat, pbrMetallicRoughness=pbr, doubleSided=True)
                        )
                    meshes[key].append(
                        dict(
                            attributes=attrs,
                            indices=acc(indices.astype("I")),
                            material=materials[mat],
                        )
                    )
                    count += num // 3
        for k, prim in meshes.items():
            doc["nodes"].append(dict(name=k, mesh=len(doc["meshes"])))
            doc["meshes"].append(dict(name=k, primitives=prim))
        doc.update(
            scenes=[dict(nodes=list(range(len(meshes))))],
            scene=0,
            buffers=[dict(byteLength=len(buf))],
        )
        js = json.dumps(doc, separators=(",", ":")).encode()
        js += b" " * (-len(js) % 4)
        with (OUT / (self.name + ".glb")).open("wb") as f:
            f.write(
                struct.pack(
                    "<4sIII4s", b"glTF", 2, 28 + len(js) + len(buf), len(js), b"JSON"
                )
                + js
                + struct.pack("<I4s", len(buf), b"BIN\0")
                + buf
            )
        print(self.name, count, len(buf), sorted({x.split("@")[0] for x in meshes}))


def compartments(car, front, back):
    # Cargo well, side covers and service compartment on the EVs.
    x, y, w, l = front
    compartment = "frunk" if car.name == "Sedan" else "serviceBay"
    car.box(compartment, "black", (x, y - 0.17, 0), (l, 0.1, w))
    for sign in [-1, 1]:
        car.box(compartment, "dark", (x, y - 0.09, sign * w * 0.408), (l, 0.18, w * 0.185))
        for j in range(7):
            car.box(
                compartment,
                "trim",
                (x - 0.17 + j * 0.054, y + 0.002, sign * w * 0.412),
                (0.018, 0.007, w * 0.117),
            )
        car.box(
            compartment,
            "dark",
            (x + sign * l * 0.423, y - 0.09, 0),
            (l * 0.154, 0.18, w * 0.64),
        )
    car.box(compartment, "trim", (x - l * 0.33, y - 0.015, 0), (0.04, 0.045, w * 0.52))
    car.box(compartment, "ice", (x - 0.06, y + 0.005, w * 0.41), (0.07, 0.014, 0.07))
    x, y, w, l = back
    car.box("cargo", "black", (x, y, 0), (l, 0.08, w))
    for sign in [-1, 1]:
        car.box("cargo", "dark", (x, y + 0.12, sign * w * 0.48), (l, 0.3, 0.06))
    car.box("cargo", "trim", (x - l * 0.46, y + 0.034, 0), (0.06, 0.02, w * 0.90))


def toyota():
    car = Car("Crossover")
    for i, path, m, raw, n, t, uv in car.source("lcin"):
        if i in [24, 26, 82, 84, 89, 90, 91, 100, 102, 128, 130, 157, 158]:
            continue
        p = raw[:, [2, 1, 0]] * [1, 1, -1]
        n = n[:, [2, 1, 0]] * [1, 1, -1]
        if i >= 152:
            # The exported wheel is lying flat on its local axis.
            angle = 1.11
            c, s = np.cos(angle), np.sin(angle)
            rot = np.array([[c, -s, 0], [s, c, 0], [0, 0, 1]])
            pivot = [0.45, 1.07, -0.41]
            p = (p - pivot) @ rot + pivot
            n = n @ rot
        mat = [
            "black",
            "paint",
            "chrome",
            "led",
            "seat",
            "red",
            "cloth",
            "red",
            "glass",
            "trim",
            "wood",
            "chrome",
            "black",
            "steel",
            "piano",
            "led",
            "amber",
            "ice",
            "led",
            "amber",
            "red",
            "red",
            "red",
            "led",
        ][m]
        if m in [0, 4, 6, 9, 10] and uv is not None:
            mat = car.texture(
                "fabric" + str(m),
                {0: 0, 4: 1, 6: 2, 9: 3, 10: 4}[m],
                1536 if m == 9 else 768,
            )

        def put(key, faces=t, color=mat):
            car.piece(key, color, p, n, faces, uv)

        if i <= 9:
            put("hood")
        elif i <= 22:
            put(
                "backGlass@trunk"
                if i == 22
                else "lamp?@trunk"
                if i in [12, 19, 20]
                else "trunk"
            )
        elif i < 80:
            door = "F?" if i <= 42 or 55 <= i <= 68 else "B?"
            hinge = "@door" + door
            if "mirror" in path[-1]:
                put("mirror?" + hinge)
            elif m == 8:
                put("glass" + door + hinge)
            elif m == 2:
                for q, lo, hi in split(p, t):
                    put(
                        "handle" + door + hinge
                        if lo[1] > 0.9 and hi[1] < 1 and abs(lo[2]) > 0.8
                        else "trim?" + hinge
                        if lo[1] > 1
                        else "door" + door,
                        t[q],
                    )
            elif m in [0, 1]:
                put("door" + door)
            else:
                put("trim?" + hinge)
        elif i == 81:
            x, y, z = p[t].mean(1).T
            roof = y > 1.18
            sill = (~roof) & (x < 0.94) & (x > -0.83) & (y < 0.49)
            put("roof", t[roof])
            put("sill?", t[sill])
            put("wing*?", t[~(roof | sill)])
        elif i <= 88:
            for q, lo, hi in split(p, t):
                x, y, z = (lo + hi) / 2
                if lo[0] > 2.14 and hi[1] < 0.95 and lo[1] > 0.83:
                    continue
                if lo[0] > 1.05 and y > 0.6:
                    key = "engine"
                elif y < 0.47:
                    key = "sill?" if abs(z) > 0.7 else "floor"
                elif y > 1.42 and abs(z) < 0.15 and x > 0.41:
                    key = "insideMirror"
                elif y > 1.42 or i == 87:
                    key = "roof"
                elif x < -0.48:
                    key = "seats" if x > -1.24 and abs(z) < 0.7 else "cargo"
                elif hi[0] - lo[0] > 1.8:
                    key = "floor"
                elif x > 0.57:
                    key = "dash"
                elif abs(z) < 0.17:
                    key = "console"
                else:
                    key = "seat?"
                put(key, t[q])
        elif i <= 109:
            put("light?")
        elif i <= 113:
            put("quarter?")
        elif i <= 130:
            put("lamp?")
        elif i == 132:
            for q, lo, hi in split(p, t):
                put("roof" if lo[1] > 1.6 else "windshield", t[q])
        elif i <= 140:
            put("lamp?" if m in [21, 22] else "tail")
        elif i in (142, 144):
            for q, lo, hi in split(p, t):
                if hi[1] < 0.69 and min(abs(lo[2]), abs(hi[2])) > 0.55:
                    key = "fog?"
                elif lo[1] > 0.8 and hi[1] < 0.94 and hi[2] - lo[2] < 0.21:
                    key = "badge"
                elif lo[1] > 0.7 or (lo[1] > 0.5 and hi[1] < 0.73):
                    key = "grille"
                else:
                    key = "nose"
                put(key, t[q], mat if m == 2 else "dark")
        elif i <= 146:
            put("fog?" if i == 146 else "nose")
        elif i <= 150:
            put("dash", t, "red")
        else:
            put("steering")
    for i, path, m, p, n, t, uv in car.source("lc200"):
        if i < 80 or m == 1:
            continue
        front = p[0, 2] > -4
        x = p[:, 2] + (1.49 if front else 5.98)
        p = np.column_stack(
            [
                x * 0.585 + (1.396 if front else -1.235),
                (p[:, 1] + 0.01) * 0.585,
                (-p[:, 0] - 1.79) * 0.60,
            ]
        )
        n = n[:, [2, 1, 0]] * [1, 1, -1]
        tire = (i - 80) % 238 == 0
        car.piece(
            "wheel*?" if tire else "rim*?",
            "tire" if tire else "rim" if m == 2 else "dark",
            p,
            n,
            t,
        )
    for side in [-1, 1]:
        car.box(
            "sillL" if side < 0 else "sillR",
            "dark",
            (0.103, 0.302, side * 0.827),
            (1.35, 0.057, 0.186),
        )
        car.box(
            "sillL" if side < 0 else "sillR",
            "steel",
            (0.103, 0.299, side * 0.922),
            (1.35, 0.025, 0.008),
        )
    car.box("cargo", "black", (-1.58, 0.55, 0), (0.96, 0.065, 1.24))
    car.box("engine", "black", (1.56, 0.69, 0), (1.02, 0.05, 1.4))
    car.save()


def tesla():
    car = Car("Sedan")
    for i, path, m, p, n, t, uv in car.source("tm3"):
        if i in (27, 64, 183, 267, 278) or len(t) < 3:
            continue
        p = (p[:, [2, 1, 0]] * [-1, 1, 1] + [0, 75.16, 0]) * 0.009
        n = n[:, [2, 1, 0]] * [-1, 1, 1]
        mat = {
            4: "chrome",
            5: "black",
            8: "paint",
            9: "paint",
            11: "chrome",
            12: "dark",
            13: "red",
            14: "red",
            15: "led",
            16: "led",
            17: "led",
            18: "led",
            19: "chrome",
            21: "led",
            22: "amber",
            23: "amber",
            25: "trim",
            27: "red",
            30: "steel",
            31: "cloth",
            36: "white",
            37: "chrome",
            38: "glass",
            39: "glass",
            40: "white",
            42: "amber",
            43: "amber",
            44: "red",
            45: "led",
            48: "paint",
            51: "red",
            52: "dark",
            53: "chrome",
            55: "tire",
            56: "steel",
            57: "rim",
        }.get(m, "dark")
        if (
            m in (5, 34, 35, 40)
            and uv is not None
            and "baseColorTexture" in car.d["materials"][m]["pbrMetallicRoughness"]
        ):
            mat = car.texture(
                "display" if m == 35 else "fabric" + str(m),
                car.d["materials"][m]["pbrMetallicRoughness"]["baseColorTexture"][
                    "index"
                ],
            )

        def put(key, faces=t, color=mat):
            car.piece(key, color, p, n, faces, uv)

        if i <= 13 or i >= 286:
            put("wheel*?" if m == 55 else "rim*?")
        elif i <= 19:
            put("wipers")
        elif i <= 24:
            put("steering")
        elif i == 33:
            for q, lo, hi in split(p, t):
                if lo[0] > 0:
                    put("wingF?", t[q])
                elif lo[1] > 0.75:
                    put("roof", t[q])
                else:
                    x, y, z = p[t[q]].mean(1).T
                    sill = (x > -0.79) & (y < 0.33)
                    put("sill?", t[q[sill]])
                    put("wingB?", t[q[~sill]])
        elif i == 31:
            put("cargo")
        elif i in [29, 35, 72, 127, 135, 139]:
            put("floor")
        elif i in [37, 41, 43, 45, 47, 49, 60, 272, 276]:
            put("lamp?")
        elif i in [39, 51, 53, 55, 56, 58, 62, 68, 70, 74]:
            put("light?")
        elif i in [66, 90, 109, 121, 133]:
            put("roof")
        elif i in [76, 117]:
            put("frunk")
        elif i in [92, 93, 143, 144]:
            put("wheel*?")
        elif i in [97, 99, 101]:
            put("wingF?")
        elif i == 103:
            put("tail")
        elif i in [78, 105, 107, 129, 137, 146]:
            put("dash")
        elif i in [82, 84, 86, 95, 111, 119, 123, 125, 131, 141, 150]:
            for q, lo, hi in split(p, t):
                put("seats" if (lo[0] + hi[0]) < -0.62 else "seat?", t[q])
        elif i in [80, 88, 113, 115, 148, 152]:
            for q, lo, hi in split(p, t):
                x, y, z = (lo + hi) / 2
                put(
                    "dash"
                    if x > 0.57
                    else "roof"
                    if y > 1.15
                    else "seats"
                    if x < -0.45
                    else "console",
                    t[q],
                )
        elif i == 154:
            put("insideMirror")
        elif i == 156:
            put("quarter?")
        elif i == 157:
            for q, lo, hi in split(p, t):
                put("backGlass" if hi[0] < 0 else "roof", t[q])
        elif i <= 169:
            put("plateB@trunk" if 164 <= i <= 167 else "trunk")
        elif i <= 183:
            put("lamp?@trunk")
        elif i < 252:
            door = ("F" if path[-1][6] == "f" else "B") + "?"
            hinge = "@door" + door
            if m == 38:
                put("glass" + door + hinge)
            elif m == 37:
                put("mirror?" + hinge)
            elif m in [4, 8]:
                for q, lo, hi in split(p, t):
                    if max(abs(hi[2]), abs(lo[2])) > 1:
                        key = "mirror?" + hinge
                    elif m == 4 and hi[1] < 0.89:
                        key = "handle" + door + hinge
                    else:
                        key = "door" + door
                    put(key, t[q])
            elif m == 48:
                put("door" + door)
            else:
                put("trim?" + hinge)
        elif i == 252:
            put("windshield")
        elif i == 255:
            put("grille")
        elif i <= 265:
            put("fog?")
        elif i == 269:
            put("nose")
        elif i == 274:
            put("tail")
        elif i == 281:
            put("hood")
        else:
            put("badge@hood")
    compartments(car, (1.676, 0.608, 1.01, 0.78), (-1.764, 0.43, 1.12, 0.752))
    car.save()


def honda():
    car = Car("Hatchback")
    for i, path, m, p, n, t, uv in car.source("honda"):
        if i in [104, 110, 456, 464, 751, 753]:
            continue
        p = (p * [-1, 1, -1] + [133, 19.33, 0]) * 0.01
        n = n * [-1, 1, -1]
        mat = {
            0: "piano",
            1: "tire",
            2: "chrome",
            3: "paint",
            4: "glass",
            5: "dark",
            6: "led",
            11: "red",
            12: "red",
            13: "chrome",
            14: "led",
            16: "glass",
            18: "ice",
            19: "black",
            20: "dark",
            23: "red",
            24: "cloth",
            25: "trim",
            26: "dark",
            27: "chrome",
            29: "cloth",
            30: "chrome",
            32: "cloth",
            33: "cloth",
            34: "chrome",
            35: "led",
            36: "steel",
            40: "trim",
            42: "steel",
            43: "dark",
        }.get(m, "black")
        if m in [22, 24, 25, 28, 31, 37, 39]:
            mat = car.texture(
                "display" if m == 39 else "fabric" + str(m),
                car.d["materials"][m]["pbrMetallicRoughness"]["baseColorTexture"][
                    "index"
                ],
                1024 if m in [28, 37, 39] else 512,
            )

        def put(key, faces=t, color=mat):
            car.piece(key, color, p, n, faces, uv)

        if i <= 20 or i == 173:
            put("wheel*?" if m == 1 else "rim*?", t, "rim" if i in [4, 16] else mat)
        elif i in [22, 40]:
            put("tail")
        elif i in [24, 26, 36, 58, 170, 171, 177, 185, 201] or 72 <= i <= 75:
            put("trunk", t, "piano" if i == 177 else mat)
        elif i == 28:
            put("wingF?")
        elif i == 30:
            put("sill?")
        elif i in [32, 52]:
            put("nose")
        elif i == 34:
            put("wingB?")
        elif i == 38:
            put("handleF?@doorF?")
        elif i in [42, 43]:
            put("doorF?")
        elif i in [45, 46, 151, 157]:
            put("doorB?")
        elif i in [48, 50]:
            put("hood")
        elif i in [54, 179, 181, 183] or 77 <= i <= 80:
            put("grille")
        elif i in [56, 60, 62, 155]:
            put("roof")
        elif i == 64:
            put("handleB?@doorB?")
        elif i in [66, 68, 70]:
            put("fog?", t, "led" if i == 66 else mat)
        elif 82 <= i <= 90 or 159 <= i <= 165:
            put("mirror?@doorF?")
        elif i in [92, 94]:
            front = p[t, 0].mean(1) > 0
            put("nose", t[front])
            put("tail", t[~front])
        elif i <= 114:
            put("lamp?@trunk")
        elif i <= 128:
            put("light?", t, "ice" if i == 120 else mat)
        elif i in [130, 136, 139, 149]:
            put("glassF?@doorF?")
        elif i in [132, 141]:
            put("backGlass@trunk")
        elif i in [134, 143, 145, 147, 193]:
            put("windshield")
        elif i == 137:
            put("glassB?@doorB?")
        elif i == 153:
            mask = p[t, 0].mean(1) > -0.34
            put("doorF?", t[mask])
            put("doorB?", t[~mask])
        elif i in [167, 168]:
            put("badge")
        elif i == 175:
            put("floor")
        elif i == 187:
            put("wipers@trunk")
        elif i == 189:
            put("plateF")
        elif i == 191:
            put("plateB")
        elif i == 195:
            put("lamp?")
        elif i == 197:
            continue
        elif i <= 249:
            put("seat?")
        elif i <= 291:
            put("seats")
        elif i <= 329:
            put("console")
        elif i <= 414:
            put("insideMirror" if 341 <= i <= 362 else "roof")
        elif i <= 454:
            put("steering")
        elif i <= 585 or i >= 747:
            put("dash")
        elif i <= 675:
            put("trim?@door" + ("B?" if i <= 613 or i in [665, 669] else "F?"))
        elif i <= 695:
            put("floor")
        elif i <= 701 or i == 745:
            put("cargo")
        else:
            put("roof")
    compartments(car, (1.32, 0.754, 1.22, 0.94), (-1.52, 0.52, 1.12, 0.55))
    car.save()


if __name__ == "__main__":
    OUT = Path(sys.argv[1])
    for make in [toyota, tesla, honda]:
        if len(sys.argv) == 2 or make.__name__ in sys.argv[2:]:
            make()
