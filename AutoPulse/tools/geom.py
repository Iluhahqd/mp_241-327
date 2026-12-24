import json
import struct

import numpy as np
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import connected_components


def split(p, t):
    welded, inv = np.unique(p.round(5), axis=0, return_inverse=True)
    a, b, c = inv.reshape(-1)[t].T
    g = coo_matrix(
        (np.ones(2 * len(t), np.int8), (np.r_[a, b], np.r_[b, c])),
        shape=(len(welded), len(welded)),
    )
    _, labels = connected_components(g, directed=False)
    labels = labels[a]
    order = np.argsort(labels)
    for q in np.split(order, np.where(np.diff(labels[order]))[0] + 1):
        xyz = p[t[q].ravel()]
        yield q, xyz.min(0), xyz.max(0)


def read(name):
    with open(name + ".glb", "rb") as f:
        f.seek(12)
        length, _ = struct.unpack("<II", f.read(8))
        d = json.loads(f.read(length))
        f.read(8)
        blob = f.read()

    def a(index):
        spec = d["accessors"][index]
        v = d["bufferViews"][spec["bufferView"]]
        ty = {5121: "u1", 5123: "<u2", 5125: "<u4", 5126: "<f4"}[spec["componentType"]]
        n = {"VEC3": 3, "VEC2": 2, "SCALAR": 1, "VEC4": 4}[spec["type"]]
        return np.ndarray(
            (spec["count"], n),
            ty,
            buffer=blob,
            offset=v.get("byteOffset", 0) + spec.get("byteOffset", 0),
            strides=(
                v.get("byteStride", n * np.dtype(ty).itemsize),
                np.dtype(ty).itemsize,
            ),
        )

    def traverse(i, mat, path):
        node = d["nodes"][i]
        local = np.eye(4)
        if "matrix" in node:
            local = np.array(node["matrix"]).reshape(4, 4).T
        else:
            x, y, z, w = node.get("rotation", [0, 0, 0, 1])
            local[:3, :3] = np.array(
                [
                    [
                        1 - 2 * y * y - 2 * z * z,
                        2 * x * y - 2 * w * z,
                        2 * x * z + 2 * w * y,
                    ],
                    [
                        2 * x * y + 2 * w * z,
                        1 - 2 * x * x - 2 * z * z,
                        2 * y * z - 2 * w * x,
                    ],
                    [
                        2 * x * z - 2 * w * y,
                        2 * y * z + 2 * w * x,
                        1 - 2 * x * x - 2 * y * y,
                    ],
                ]
            ) * node.get("scale", [1, 1, 1])
            local[:3, 3] = node.get("translation", [0, 0, 0])
        m = mat @ local
        if "mesh" in node:
            for p in d["meshes"][node["mesh"]]["primitives"]:
                attrs = p["attributes"]
                pos = a(attrs["POSITION"]) @ m[:3, :3].T + m[:3, 3]
                no = a(attrs["NORMAL"]) @ np.linalg.inv(m[:3, :3])
                no /= np.maximum(1e-6, np.linalg.norm(no, axis=1, keepdims=True))
                faces = a(p["indices"]).astype(np.int32).reshape(-1, 3)
                uv = a(attrs["TEXCOORD_0"]) if "TEXCOORD_0" in attrs else None
                yield (i, path, p["material"], pos, no, faces, uv)
        for c in node.get("children", []):
            yield from traverse(c, m, path + [node.get("name", "_")])

    items = [
        item
        for i in d["scenes"][d.get("scene", 0)]["nodes"]
        for item in traverse(i, np.eye(4), [])
    ]
    return d, items, blob
