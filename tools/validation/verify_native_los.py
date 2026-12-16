#!/usr/bin/env python3
"""Validate OCC files and exercise WarZone64 against isolated generated data.

Python 3, Windows x64. Synthetic fixtures are explicitly test data, written only
under --scratch-root. This verifies the ProjectWAR contract, not retail parity.
"""
from __future__ import annotations

import argparse
import ctypes as C
import hashlib
import json
import math
import struct
import uuid
from pathlib import Path


class Hit(C.Structure):
    _fields_ = [("result", C.c_int)] + [
        (name, C.c_float) for name in ("x", "y", "z", "safe_x", "safe_y", "safe_z")
    ] + [("fixture", C.c_int), ("surface", C.c_int), ("depth", C.c_float)]


def require(condition, message):
    if not condition:
        raise ValueError(message)


class Occ:
    def __init__(self, path):
        self.path = path
        self.data = path.read_bytes()
        require(self.data[:5] == b"OCC\x03\x10", f"{path}: OCC v3 header")
        self.chunks = {}
        pos = 16
        while pos < len(self.data):
            require(pos + 8 <= len(self.data), f"{path}: truncated chunk header")
            kind, size = struct.unpack_from("<II", self.data, pos)
            pos += 8
            require(pos + size <= len(self.data), f"{path}: truncated chunk")
            require(kind not in self.chunks, f"{path}: duplicate chunk {kind}")
            self.chunks[kind] = (pos, size)
            pos += size
        require({4, 5, 7}.issubset(self.chunks), f"{path}: missing required chunks")
        p, size = self.chunks[7]
        require(size == 28, "expected one-zone region chunk")
        self.region, count, self.zone, self.ox, self.oy, _, _ = struct.unpack_from("<7i", self.data, p)
        require(count == 1 and 0 <= self.zone < 500, "native zone range")
        p, size = self.chunks[4]
        region, zone, self.width, self.height, self.hw, self.hh = struct.unpack_from("<6I", self.data, p)
        require((region, zone) == (self.region, self.zone), "terrain zone metadata")
        require((self.width, self.height) == (1024, 1024), "runtime terrain dimensions")
        require((self.hw, self.hh) in ((0, 0), (256, 256)), "runtime hole dimensions")
        require(size == 24 + self.width * self.height * 2 + self.hw * self.hh, "terrain chunk size")
        self.heights = p + 24
        self.holes = self.heights + self.width * self.height * 2

    def geometry(self, kind):
        if kind not in self.chunks:
            return None
        p, size = self.chunks[kind]
        region, zone, nv = struct.unpack_from("<3I", self.data, p)
        require((region, zone) == (self.region, self.zone), "geometry zone metadata")
        q = p + 12 + nv * 12
        require(q + 12 <= p + size, "truncated geometry vertices")
        fixtures, nt, index_size = struct.unpack_from("<3I", self.data, q)
        require(index_size == 4 and size == 24 + nv * 12 + nt * 16, "geometry chunk size")
        return {"vertices": nv, "triangles": nt, "fixtures": fixtures, "vp": p + 12, "tp": q + 12}

    def vertex(self, geo, index):
        return struct.unpack_from("<3f", self.data, geo["vp"] + index * 12)

    def triangle(self, geo, index):
        return struct.unpack_from("<4I", self.data, geo["tp"] + index * 16)

    def validate(self):
        report = {"zone": self.zone, "bytes": len(self.data), "sha256": hashlib.sha256(self.data).hexdigest()}
        for kind, name in ((5, "collision"), (8, "water")):
            geo = self.geometry(kind)
            if geo is None:
                report[name] = None
                continue
            vp, nv, tp, nt = (geo[k] for k in ("vp", "vertices", "tp", "triangles"))
            for vertex in struct.iter_unpack("<3f", memoryview(self.data)[vp:vp + nv * 12]):
                require(all(math.isfinite(v) for v in vertex), "non-finite vertex")
            ids = set()
            previous = None
            for a, b, c, fixture in struct.iter_unpack("<4I", memoryview(self.data)[tp:tp + nt * 16]):
                require(max(a, b, c) < nv, "out-of-range triangle index")
                if fixture != previous:
                    require(fixture not in ids, "ungrouped fixture triangles")
                    ids.add(fixture)
                    previous = fixture
            require(len(ids) == geo["fixtures"], "fixture count")
            report[name] = {key: geo[key] for key in ("vertices", "triangles", "fixtures")}
        return report

    def world(self, point):
        x, y, z = point
        return 65535 - x + self.ox, y + self.oy, z


class Runtime:
    def __init__(self, dll):
        self.dll = C.CDLL(str(dll.resolve()))
        signatures = {
            "InitZones": ([C.c_char_p, C.c_int], None),
            "LoadZone": ([C.c_int], None),
            "UnLoadZone": ([C.c_int], None),
            "GetFixtureCount": ([C.c_int], C.c_int),
            "SegmentIntersect": ([C.c_int, C.c_int] + [C.c_float] * 6 + [C.c_bool, C.c_bool, C.c_int, C.POINTER(Hit)], C.c_int),
            "TerrainIntersect": ([C.c_int, C.c_int] + [C.c_float] * 6 + [C.c_int, C.POINTER(Hit)], C.c_bool),
            "SetFixtureVisible": ([C.c_int, C.c_uint, C.c_ubyte, C.c_bool], C.c_bool),
            "GetFixtureVisible": ([C.c_int, C.c_uint, C.c_ubyte], C.c_bool),
        }
        for name, (args, result) in signatures.items():
            function = getattr(self.dll, name)
            function.argtypes = args
            function.restype = result

    def initialize(self, root):
        self.dll.InitZones(str(root.resolve()).encode("mbcs"), 190)

    def segment(self, zone, start, end, terrain=False):
        hit = Hit()
        result = self.dll.SegmentIntersect(zone, zone, *start, *end, terrain, False, 190, C.byref(hit))
        return result, hit

    def terrain(self, zone, x, y, high=65535, low=0):
        hit = Hit()
        result = self.dll.TerrainIntersect(zone, zone, x, y, high, x, y, low, 190, C.byref(hit))
        return result, hit


def pack_chunk(kind, data):
    return struct.pack("<II", kind, len(data)) + data


def write_synthetic(root, zone, water=False, holes=False, geometry=False):
    header = b"OCC\x03\x10" + bytes(11)
    region = struct.pack("<7I", 1, 1, zone, 0, 0, 0, 0)
    holemap = bytearray([255]) * (256 * 256) if holes else bytearray()
    if holes:
        holemap[20 * 256 + 20] = 0
        holemap[8 * 256 + 4] = 0
    terrain = struct.pack("<6I", 1, zone, 1024, 1024, 256 if holes else 0, 256 if holes else 0)
    terrain += struct.pack("<H", 100) * (1024 * 1024) + holemap
    vertices = [(65535 - x, y, 200) for x, y in ((1000, 2000), (2000, 2000), (1000, 3000))]

    def geo(present, fixture):
        result = struct.pack("<3I", 1, zone, 3 if present else 0)
        if present:
            result += b"".join(struct.pack("<3f", *v) for v in vertices)
        result += struct.pack("<3I", int(present), int(present), 4)
        if present:
            result += struct.pack("<4I", 0, 1, 2, fixture)
        return result

    data = header + pack_chunk(7, region) + pack_chunk(4, terrain) + pack_chunk(5, geo(geometry, 42))
    if water:
        data += pack_chunk(8, geo(True, (13 << 24) | 65536))
    (root / f"{zone}.bin").write_bytes(data)


def synthetic_checks(runtime, scratch):
    root = scratch.resolve() / ("synthetic-los-" + uuid.uuid4().hex)
    root.mkdir(parents=True)
    write_synthetic(root, 1, geometry=True)
    write_synthetic(root, 2, water=True)
    write_synthetic(root, 3, holes=True, water=True)
    runtime.initialize(root)
    result, hit = runtime.segment(1, (1250, 2250, 300), (1250, 2250, 150))
    require(result == 1 and hit.fixture == 42, "first query loads and hits geometry")
    require(runtime.dll.GetFixtureVisible(1, 42, 0), "initial fixture visibility")
    require(runtime.dll.SetFixtureVisible(1, 42, 0, False), "hide fixture")
    require(runtime.segment(1, (1250, 2250, 300), (1250, 2250, 150))[0] == 0, "hidden fixture clears LOS")
    require(runtime.dll.SetFixtureVisible(1, 42, 0, True), "restore fixture")
    require(runtime.segment(1, (1250, 2250, 300), (1250, 2250, 250), True)[0] == 0, "vertical ray above surfaces is clear")
    for x, y in ((10000, 10000), (65535, 65535)):
        result, hit = runtime.terrain(1, x, y)
        require(result and hit.surface == 28 and hit.z == 100, "terrain without water or holes, including edge")
    result, hit = runtime.terrain(2, 1250, 2250)
    require(result and hit.surface == 13 and hit.z == 200 and hit.depth == 100, "asymmetric water coordinates/depth")
    result, hit = runtime.terrain(2, 65535 - 1250, 2250)
    require(result and hit.surface == 28 and hit.z == 100, "water must not be mirrored in world coordinates")
    require(not runtime.terrain(2, 1250, 2250, 400, 300)[0], "water outside segment is clear")
    require(not runtime.terrain(3, 20 * 256 + 128, 20 * 256 + 128)[0], "terrain hole stays open")
    result, hit = runtime.terrain(3, 1250, 2250)
    require(result and hit.surface == 13 and hit.z == 200 and hit.depth == 0, "water over a hole has unmeasured depth")
    require(not runtime.terrain(3, 1250, 2250, 200, 200)[0], "zero-length height query")
    require(runtime.segment(-1, (0, 0, 300), (1, 1, 300))[0] == -1, "negative zone ID")
    require(runtime.segment(500, (0, 0, 300), (1, 1, 300))[0] == -1, "zone ID upper bound")
    for zone in (1, 2, 3):
        runtime.dll.UnLoadZone(zone)
    require(runtime.segment(1, (1250, 2250, 300), (1250, 2250, 150))[0] == 1, "unload/reload geometry")
    return str(root)


def client_checks(runtime, occ):
    geo = occ.geometry(5)
    # A clear ray above every authored collision vertex also exercises lazy load.
    maximum = max((occ.vertex(geo, i)[2] for i in range(geo["vertices"])), default=0)
    start = (occ.ox + 32768, occ.oy + 32768, maximum + 4096)
    end = (start[0] + 64, start[1] + 64, start[2])
    require(runtime.segment(occ.zone, start, end)[0] == 0, f"zone {occ.zone}: clear ray/lazy load")
    require(runtime.dll.GetFixtureCount(occ.zone) == geo["fixtures"], "native fixture count")
    tested = 0
    step = max(1, geo["triangles"] // 32)
    for index in range(0, geo["triangles"], step):
        a, b, c, fixture = occ.triangle(geo, index)
        vertices = [occ.vertex(geo, i) for i in (a, b, c)]
        ab = [vertices[1][i] - vertices[0][i] for i in range(3)]
        ac = [vertices[2][i] - vertices[0][i] for i in range(3)]
        normal = [ab[1]*ac[2] - ab[2]*ac[1], ab[2]*ac[0] - ab[0]*ac[2], ab[0]*ac[1] - ab[1]*ac[0]]
        length = math.sqrt(sum(v*v for v in normal))
        if length < 64 or fixture == 0:
            continue
        center = [sum(v[i] for v in vertices) / 3 for i in range(3)]
        start, end = [occ.world([center[i] + sign * normal[i] / length * 8 for i in range(3)]) for sign in (-1, 1)]
        result, hit = runtime.segment(occ.zone, start, end)
        require(result == 1 and hit.fixture > 0, f"zone {occ.zone}: triangle {index} ray, result {result}")
        tested += 1
    require(tested > 0 or geo["triangles"] == 0, "no usable collision probes")
    height_probes = [(1024, 2048), (8192, 16384), (32768, 32768), (60000, 60000)]
    water = occ.geometry(8)
    if water:
        for index in range(0, water["triangles"], max(1, water["triangles"] // 8)):
            triangle = occ.triangle(water, index)
            vertices = [occ.vertex(water, i) for i in triangle[:3]]
            x = round(65535 - sum(v[0] for v in vertices) / 3)
            y = round(sum(v[1] for v in vertices) / 3)
            if 0 <= x < 65472 and 0 <= y < 65472:
                height_probes.append((x, y))
    water_hits = 0
    for x, y in height_probes:
        expected = expected_height(occ, water, x, y)
        result, hit = runtime.terrain(occ.zone, occ.ox + x, occ.oy + y)
        if expected is None:
            require(not result, "source hole has no terrain/water intersection")
        else:
            height, surface = expected
            require(result and hit.surface == surface and abs(hit.z - height) <= 1.01,
                    f"zone {occ.zone}: height ({x},{y}) expected {expected}, got {result}/{hit.z}/{hit.surface}")
            water_hits += surface != 28
    runtime.dll.UnLoadZone(occ.zone)
    return {"zone": occ.zone, "blocked_rays": tested, "clear_rays": 1, "fixtures": geo["fixtures"],
            "height_probes": len(height_probes), "water_hits": water_hits}


def expected_height(occ, water, x, y):
    """Independent triangle interpolation over OCC samples for downward rays."""
    floor = None
    if not occ.hw or occ.data[occ.holes + (y // 256) * occ.hw + x // 256] != 0:
        col, row = x // 64, y // 64
        dx, dy = x / 64 - col, y / 64 - row
        z1, z2, z3, z4 = [struct.unpack_from("<H", occ.data, occ.heights + 2 * (r * occ.width + c))[0]
                          for c, r in ((col, row), (col + 1, row), (col + 1, row + 1), (col, row + 1))]
        z = z1 + (z2 - z1) * dx + (z4 - z1) * dy if dx + dy <= 1 else z2 * (1 - dy) + z4 * (1 - dx) + z3 * (dx + dy - 1)
        floor = (math.floor(z), 28)
    if water:
        wx = 65535 - x
        for index in range(water["triangles"]):
            ia, ib, ic, fixture = occ.triangle(water, index)
            a, b, c = [occ.vertex(water, i) for i in (ia, ib, ic)]
            det = (b[1] - c[1]) * (a[0] - c[0]) + (c[0] - b[0]) * (a[1] - c[1])
            if abs(det) < 1e-8:
                continue
            u = ((b[1] - c[1]) * (wx - c[0]) + (c[0] - b[0]) * (y - c[1])) / det
            v = ((c[1] - a[1]) * (wx - c[0]) + (a[0] - c[0]) * (y - c[1])) / det
            if min(u, v, 1-u-v) < -1e-7:
                continue
            z = u * a[2] + v * b[2] + (1-u-v) * c[2]
            if 0 < z < 65535 and (floor is None or z > floor[0]):
                floor = (z, fixture >> 24)
    return floor


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dll", type=Path, required=True)
    parser.add_argument("--los-root", type=Path, required=True)
    parser.add_argument("--scratch-root", type=Path, required=True)
    parser.add_argument("--zone", type=int, action="append", required=True)
    parser.add_argument("--validate-all", action="store_true")
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    runtime = Runtime(args.dll)
    report = {"dll_sha256": hashlib.sha256(args.dll.read_bytes()).hexdigest(), "synthetic_inputs": synthetic_checks(runtime, args.scratch_root)}
    print("Synthetic native runtime checks passed.", flush=True)
    paths = sorted(args.los_root.glob("*.bin"), key=lambda p: int(p.stem)) if args.validate_all else [args.los_root / f"{z}.bin" for z in args.zone]
    report["files"] = []
    report["runtime"] = []
    runtime.initialize(args.los_root)
    for index, path in enumerate(paths):
        occ = Occ(path)
        report["files"].append(occ.validate())
        if occ.zone in args.zone:
            report["runtime"].append(client_checks(runtime, occ))
            print("Native zone", occ.zone, report["runtime"][-1], flush=True)
        if (index + 1) % 25 == 0:
            print("Validated", index + 1, "OCC files.", flush=True)
    require({r["zone"] for r in report["runtime"]} == set(args.zone), "requested runtime zone file missing")
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print("PASS:", len(report["files"]), "OCC files;", len(report["runtime"]), "client zones through native runtime.")


if __name__ == "__main__":
    main()
