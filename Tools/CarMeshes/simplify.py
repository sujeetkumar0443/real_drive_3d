# PROMPT_39: traffic car LOD1 (about 3,000 triangles) and far (about 600) meshes from the parts dumped by TrafficLodBuilder.Dump. Headless Blender:
#   blender -b --factory-startup --python Tools/CarMeshes/simplify.py -- [car ids ...]
# Writes Tools/CarMeshes/out/<car>_Lod1.bin / _Lod2.bin (read by TrafficLodBuilder.Run). Coordinates are Unity car space (Y up, Z forward), same winding.
import sys, os, math, struct, shutil
import bpy, bmesh
from mathutils import Vector
from mathutils.bvhtree import BVHTree

HERE = os.path.dirname(os.path.abspath(__file__))
PAINT, BODY, GLASS, WHEEL, HEAD, BRAKE = range(6)
# triangles per part for (LOD1, far); paint gets everything the other parts leave
TOTAL = (3000, 1200)
CAP = {BODY: (650, 90), GLASS: (320, 64), HEAD: (90, 14), BRAKE: (90, 14)}
WHEEL_SIDES = (12, 10)

def read(car):
    with open(os.path.join(HERE, "src", car + ".bin"), "rb") as f:
        def rd(fmt): return struct.unpack("<" + fmt, f.read(struct.calcsize("<" + fmt)))
        tris = []
        for _ in range(rd("i")[0]):
            cls = f.read(1)[0]; col = rd("3f"); p = rd("9f")
            tris.append((cls, col, (p[0:3], p[3:6], p[6:9])))
        wheels = [rd("5f") for _ in range(rd("i")[0])]
    return tris, wheels

def directions(n=96):
    res = []
    for i in range(n):
        y = 1 - (i + 0.5) * 1.2 / n          # from straight up to a little below the horizon
        r = math.sqrt(max(0.0, 1 - y * y)); a = i * 2.399963
        res.append(Vector((r * math.cos(a), y, r * math.sin(a))))
    return res

DIRS = directions()

def visible(tris):
    """triangles that a camera around or above the car can see: some ray from the triangle leaves the car."""
    verts = [Vector(p) for t in tris for p in t[2]]
    tree = BVHTree.FromPolygons(verts, [(i, i + 1, i + 2) for i in range(0, len(verts), 3)])
    keep = []
    for k, t in enumerate(tris):
        a, b, c = verts[3 * k], verts[3 * k + 1], verts[3 * k + 2]
        n = (b - a).cross(c - a)
        if n.length < 1e-9: continue
        n.normalize(); m = (a + b + c) / 3
        pts = [m, a.lerp(m, 0.15), b.lerp(m, 0.15), c.lerp(m, 0.15)]
        seen = False
        for d in DIRS:
            if d.dot(n) < 0.05: continue      # only the front side is ever drawn
            for p in pts:
                if tree.ray_cast(p + d * 0.004 + n * 0.002, d, 20.0)[0] is None: seen = True; break
            if seen: break
        if seen: keep.append(t)
    return keep

def decimate(tris, target):
    """collapse decimation of one part. Loose pieces stop the collapse early: then tiny pieces are dropped and the weld distance grows a little,
    but never so far that the body crumples (the part may stay up to a quarter over its share)."""
    best = None
    for weld, speck in ((0.004, 0.0), (0.012, 0.006), (0.02, 0.02), (0.032, 0.05)):
        out = collapse(tris, target, weld, speck)
        if best is None or len(out) < len(best): best = out
        if len(out) <= target * 1.25: break
    return best

def collapse(tris, target, weld, speck):
    """returns [(colour, (p0, p1, p2))]."""
    if not tris or target <= 0: return []
    me = bpy.data.meshes.new("part")
    index = {}; verts = []; faces = []; cols = []
    for _, col, ps in tris:
        f = []
        for p in ps:
            key = (round(p[0], 3), round(p[1], 3), round(p[2], 3))
            i = index.get(key)
            if i is None: i = index[key] = len(verts); verts.append(p)
            f.append(i)
        if len(set(f)) == 3: faces.append(f); cols.append(col)
    if not faces: return []
    me.from_pydata(verts, [], faces)
    attr = me.attributes.new("col", "FLOAT_COLOR", "CORNER")
    for i, p in enumerate(me.polygons):
        for li in p.loop_indices: attr.data[li].color = (cols[i][0], cols[i][1], cols[i][2], 1.0)
    bm = bmesh.new(); bm.from_mesh(me)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=weld)
    if speck > 0:                       # loose pieces smaller than `speck` m2 (screws, trim, badges) are not visible from far away
        done = set(); drop = []
        for f in bm.faces:
            if f in done: continue
            island = [f]; done.add(f); k = 0
            while k < len(island):
                for e in island[k].edges:
                    for g in e.link_faces:
                        if g not in done: done.add(g); island.append(g)
                k += 1
            if sum(g.calc_area() for g in island) < speck: drop += island
        if len(drop) < len(bm.faces): bmesh.ops.delete(bm, geom=drop, context="FACES")
    bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new("part", me); bpy.context.scene.collection.objects.link(o)
    result = me
    ratio = 1.0
    if len(me.polygons) > target:
        mod = o.modifiers.new("d", "DECIMATE"); mod.decimate_type = "COLLAPSE"; mod.use_collapse_triangulate = True
        lo, hi = 0.0, 1.0
        best = None
        for _ in range(12):
            mid = (lo + hi) / 2; mod.ratio = mid
            dg = bpy.context.evaluated_depsgraph_get()
            n = len(o.evaluated_get(dg).data.polygons)
            if n <= target: best = mid; lo = mid
            else: hi = mid
        mod.ratio = best if best is not None else lo
        dg = bpy.context.evaluated_depsgraph_get()
        result = bpy.data.meshes.new_from_object(o.evaluated_get(dg))
    attr = result.attributes["col"]
    out = []
    for p in result.polygons:
        li = list(p.loop_indices)
        c = [sum(attr.data[i].color[k] for i in li) / len(li) for k in range(3)]
        ps = [tuple(result.vertices[result.loops[i].vertex_index].co) for i in li]
        for k in range(1, len(ps) - 1): out.append((tuple(c), (ps[0], ps[k], ps[k + 1])))
    bpy.data.objects.remove(o)
    return out

def wheel(w, sides):
    """a round closed wheel (axis = x): tyre ring, outer and inner face; LOD1 gets a lighter rim disc."""
    cx, cy, cz, r, hw = w
    tyre = (0.07, 0.07, 0.075); rim = (0.42, 0.43, 0.45)
    out = []
    side = 1.0 if cx >= 0 else -1.0
    def p(x, radius, i):
        a = 2 * math.pi * i / sides
        return (x, cy + radius * math.cos(a), cz + radius * math.sin(a))
    def add(col, a, b, c, want):
        n = (Vector(b) - Vector(a)).cross(Vector(c) - Vector(a))
        out.append((col, (a, b, c) if n.dot(Vector(want)) >= 0 else (a, c, b)))
    xo, xi = cx + side * hw, cx - side * hw
    for i in range(sides):
        a = 2 * math.pi * (i + 0.5) / sides
        rad = (0.0, math.cos(a), math.sin(a))
        add(tyre, p(xo, r, i), p(xi, r, i), p(xi, r, i + 1), rad)
        add(tyre, p(xo, r, i), p(xi, r, i + 1), p(xo, r, i + 1), rad)
    for x, sgn, col in ((xo, side, tyre), (xi, -side, tyre)):
        for i in range(1, sides - 1): add(col, p(x, r, 0), p(x, r, i), p(x, r, i + 1), (sgn, 0, 0))
    hub = r * 0.62; xr = xo + side * 0.006
    for i in range(1, sides - 1): add(rim, p(xr, hub, 0), p(xr, hub, i), p(xr, hub, i + 1), (side, 0, 0))
    return out

def write(path, parts):
    """parts = [(class, colour, (p0, p1, p2))]; vertices are split at hard edges (50 degrees) and colour borders."""
    normals = []; around = {}
    for i, (_, _, ps) in enumerate(parts):
        n = (Vector(ps[1]) - Vector(ps[0])).cross(Vector(ps[2]) - Vector(ps[0]))
        normals.append(n)
        for p in ps: around.setdefault((parts[i][0], tuple(round(v, 3) for v in p)), []).append(i)
    index = {}; verts = []; idx = []
    for i, (cls, col, ps) in enumerate(parts):
        if normals[i].length < 1e-10: continue
        fn = normals[i].normalized()
        for p in ps:
            n = Vector((0, 0, 0))
            for j in around[(cls, tuple(round(v, 3) for v in p))]:
                if normals[j].length > 1e-10 and normals[j].normalized().dot(fn) > 0.64: n += normals[j]
            n = n.normalized() if n.length > 1e-9 else fn
            key = (cls, tuple(round(v, 4) for v in p), tuple(round(v, 1) for v in n), tuple(round(v, 2) for v in col))
            k = index.get(key)
            if k is None: k = index[key] = len(verts); verts.append((p, n, cls, col))
            idx.append(k)
    with open(path, "wb") as f:
        f.write(struct.pack("<i", len(verts)))
        for p, n, cls, col in verts: f.write(struct.pack("<6fB3f", p[0], p[1], p[2], n.x, n.y, n.z, cls, col[0], col[1], col[2]))
        f.write(struct.pack("<i", len(idx))); f.write(struct.pack("<%di" % len(idx), *idx))
    return len(idx) // 3

FAR_SLICES = 26

def shell(seen, wheels):
    """the far body (PROMPT_41): a closed skin lofted over cross sections of the car. A ring has seven side points (sill .. roof edge) and three top points per half, every point
    the outermost surface seen along a ray from outside, so the roof, hood and boot keep their shape. Nose and tail follow the real surface too. It cannot have holes,
    whatever loose panels the model is made of; every panel takes the part and colour most of its surface shows, and the window band stays dark."""
    verts = [Vector(p) for t in seen for p in t[2]]
    tree = BVHTree.FromPolygons(verts, [(i, i + 1, i + 2) for i in range(0, len(verts), 3)])
    ys = sorted(v.y for v in verts)
    glass = sorted(p[1] for t in seen if t[0] == GLASS for p in t[2])
    floor = max(ys[0], 0.22)
    belt = glass[len(glass) // 20] if glass else floor + (ys[-1] - floor) * 0.55
    wtop = glass[-1 - len(glass) // 20] if glass else floor + (ys[-1] - floor) * 0.85
    z0, z1 = min(v.z for v in verts) + 0.03, max(v.z for v in verts) - 0.03
    # slices are a little closer together at the two ends, where the shape turns
    zs = [z0 + (z1 - z0) * (0.75 * t + 0.25 * t * t * (3 - 2 * t)) for t in (k / (FAR_SLICES - 1) for k in range(FAR_SLICES))]
    gap = (z1 - z0) / (FAR_SLICES - 1)

    def side_x(y, z):
        hit = tree.ray_cast(Vector((6.0, y, z)), Vector((-1, 0, 0)), 6.0)[0]
        return None if hit is None or hit.x < 0.15 else hit.x

    def top_y(x, z):
        hit = tree.ray_cast(Vector((x, 6.0, z)), Vector((0, -1, 0)), 7.0)[0]
        return None if hit is None else hit.y

    def median(v):
        return sorted(v)[len(v) // 2]

    def close(vals, reach=2):
        """fills notches (a wheel arch, a panel gap) without moving the rest of the outline: dilate, then erode."""
        n = len(vals)
        big = [max(vals[max(0, k - reach):k + reach + 1]) for k in range(n)]
        return [max(v, min(big[max(0, k - reach):k + reach + 1])) for k, v in enumerate(vals)]

    los, his, halves = [], [], []
    for z in zs:
        band = [v for v in verts if abs(v.z - z) < 0.18] or verts
        los.append(max(min(v.y for v in band), floor))
        tops = [t for t in (top_y(x, z + dz) for x in (0.0, 0.2, -0.2) for dz in (-gap * 0.3, 0.0, gap * 0.3)) if t is not None]
        his.append(max(tops) if tops else max(v.y for v in band))
        halves.append(max(abs(v.x) for v in band))
    sill = median(los)
    # one straight sill between the axles; only the overhangs may rise
    axles = sorted(w[2] for w in wheels) or [z0, z1]
    los = [sill if axles[0] - 0.2 <= z <= axles[-1] + 0.2 else min(max(lo, sill), sill + 0.3) for z, lo in zip(zs, los)]
    his = [max(h, lo + 0.14) for h, lo in zip(close(his), los)]

    widths = []
    levels = []
    for z, lo, hi, half in zip(zs, los, his, halves):
        b = min(belt, hi - 0.05)
        w = max(b, min(wtop, hi - 0.03))
        heights = [lo, lo + (b - lo) * 0.33, lo + (b - lo) * 0.7, b, (b + w) * 0.5, w, hi - (hi - w) * 0.25]
        xs = []
        for y in heights:
            found = [x for x in (side_x(min(max(y, lo + 0.03), hi - 0.025), z + dz) for dz in (-gap * 0.35, 0.0, gap * 0.35)) if x is not None]
            xs.append(min(max(found) if found else (xs[-1] if xs else half * 0.8), half))
        levels.append(heights); widths.append(xs)
    LEVELS = 7
    cols = [close([w[n] for w in widths]) for n in range(LEVELS)]

    rings = []
    for k, (z, hi) in enumerate(zip(zs, his)):
        right = []
        for n, y in enumerate(levels[k]):
            x = cols[n][k]
            if n >= 4: x = min(x, cols[n - 1][k])                      # the cabin only narrows upwards
            if n < 3: x = max(x, cols[3][k] * 0.93)                    # the flank never caves in below the belt line
            if n == 0: x *= 0.97
            right.append(Vector((x, y, z)))
        edge = right[-1]
        for f in (0.68, 0.34):                                         # across the roof / hood / boot
            t = top_y(edge.x * f, z)
            y = hi if t is None else min(max(t, edge.y), hi)
            right.append(Vector((edge.x * f, y, z)))
        rings.append(right + [Vector((0.0, hi, z))] + [Vector((-q.x, q.y, q.z)) for q in reversed(right)])

    # nose and tail: each point of the end rings moves to the surface seen from straight in front / behind (at most 0.45 m)
    for ring, dz in ((rings[0], -1.0), (rings[-1], 1.0)):
        for i, q in enumerate(ring):
            y = min(max(q.y, floor + 0.06), max(q.y, floor + 0.06) - 0.015)
            hit = tree.ray_cast(Vector((q.x * 0.9, y, dz * 8.0)), Vector((0, 0, -dz)), 16.0)[0]
            if hit is None: continue
            back = min(max((q.z - hit.z) * dz, 0.0), min(0.45, gap * 1.6))
            ring[i] = Vector((q.x, q.y, q.z - dz * back))

    out = []
    def panel(quad, outward, direction, window=False):
        """one flat panel (two triangles); its part and colour are voted by rays cast against `direction`."""
        a, b, c, d = quad
        votes = {}
        for u in (0.2, 0.5, 0.8):
            for v in (0.2, 0.5, 0.8):
                m = a.lerp(b, u).lerp(d.lerp(c, u), v)
                hit, _, index, _ = tree.ray_cast(m + direction * 3.0, -direction, 6.0)
                if index is None: continue
                votes.setdefault(seen[index][0], []).append(seen[index][1])
        middle = (a + b + c + d) / 4
        arch = direction.x != 0 and any((middle.y - w[1]) ** 2 + (middle.z - w[2]) ** 2 < (w[3] * 1.7) ** 2 for w in wheels)
        if votes:
            cls = max(votes, key=lambda k: len(votes[k]))
            if cls == BODY and len(votes[BODY]) < 6 and len(votes.get(PAINT, ())) >= 2: cls = PAINT      # a little chrome or trim does not blotch a panel
            if window and len(votes.get(GLASS, ())) >= 2: cls = GLASS
            col = tuple(sum(c_[i] for c_ in votes[cls]) / len(votes[cls]) for i in range(3)) if cls in votes else (1.0, 1.0, 1.0)
            if arch and cls in (BODY, GLASS) and max(col) < 0.3: cls, col = PAINT, (1.0, 1.0, 1.0)     # a ray into the wheel well sees its dark liner
        else: cls, col = PAINT, (1.0, 1.0, 1.0)
        for tri in ((a, b, c), (a, c, d)):
            p0, p1, p2 = tri
            n = (p1 - p0).cross(p2 - p0)
            if n.length < 2e-4: continue
            if n.dot(outward) < 0: p1, p2 = p2, p1
            out.append((cls, col, (tuple(p0), tuple(p1), tuple(p2))))

    n = len(rings[0])
    for k in range(FAR_SLICES - 1):
        r0, r1 = rings[k], rings[k + 1]
        for j in range(n - 1):
            q = (r0[j], r0[j + 1], r1[j + 1], r1[j])
            m = (q[0] + q[1] + q[2] + q[3]) / 4
            side = j < LEVELS - 1 or j >= n - LEVELS
            outward = Vector((1 if m.x >= 0 else -1, 0, 0)) if side else Vector((0, 1, 0))
            panel(q, outward, outward, window=side and (j in (3, 4) or n - 2 - j in (3, 4)))
        under = (r0[n - 1], r0[0], r1[0], r1[n - 1])
        p0, p1, p2, p3 = under
        dark = (0.08, 0.08, 0.09)
        for tri in ((p0, p1, p2), (p0, p2, p3)):
            a, b, c = tri
            if (b - a).cross(c - a).y > 0: b, c = c, b
            out.append((BODY, dark, (tuple(a), tuple(b), tuple(c))))
    half_n = n // 2
    for ring, dz in ((rings[0], -1.0), (rings[-1], 1.0)):
        d = Vector((0, 0, dz))
        for j in range(half_n):                      # horizontal strips between the two sides, in two halves so lamps stay at the corners
            a, b = ring[j], ring[j + 1]
            a2, b2 = ring[n - 1 - j], ring[n - 2 - j]
            ma, mb = (a + a2) / 2, (b + b2) / 2
            qa, qb = a.lerp(a2, 0.22), b.lerp(b2, 0.22)
            qa2, qb2 = a.lerp(a2, 0.78), b.lerp(b2, 0.78)
            if j < LEVELS - 1:
                for quad in ((a, qa, qb, b), (qa, qa2, qb2, qb), (qa2, a2, b2, qb2)):
                    panel(quad, d, d)
            else:
                panel((a, a2, b2, b), d, d)
    return out

def build(car):
    tris, wheels = read(car)
    body = [t for t in tris if t[0] != WHEEL]
    seen = visible(body)
    counts = []
    for lod in (0, 1):
        parts = []
        if lod == 1:
            for w in wheels: parts += [(WHEEL, c, p) for c, p in wheel(w, WHEEL_SIDES[lod])]
            skin = shell(seen, wheels)
            flank = [Vector(p) for _, _, ps in skin for p in ps]
            proud = []
            for cx, cy, cz, r, hw in wheels:
                near = [abs(v.x) for v in flank if abs(v.z - cz) < r and v.y < cy + r and v.x * cx > 0]
                face = max([abs(cx) + hw] + [x + 0.015 for x in near])
                proud.append((math.copysign(face - hw, cx), cy, cz, r, hw))
            parts = []
            for w in proud: parts += [(WHEEL, c, p) for c, p in wheel(w, WHEEL_SIDES[lod])]
            parts += skin
            counts.append(write(os.path.join(HERE, "out", "%s_Lod2.bin" % car), parts))
            if counts[0] <= counts[1]:          # a very low-poly source: LOD1 is already lighter than the far shell, so it is the far mesh too
                shutil.copyfile(os.path.join(HERE, "out", "%s_Lod1.bin" % car), os.path.join(HERE, "out", "%s_Lod2.bin" % car))
                counts[1] = counts[0]
            break
        for w in wheels: parts += [(WHEEL, c, p) for c, p in wheel(w, WHEEL_SIDES[lod])]
        for cls in (HEAD, BRAKE, GLASS, BODY):
            parts += [(cls, c, p) for c, p in decimate([t for t in seen if t[0] == cls], CAP[cls][lod])]
        parts += [(PAINT, c, p) for c, p in decimate([t for t in seen if t[0] == PAINT], TOTAL[lod] - len(parts))]
        counts.append(write(os.path.join(HERE, "out", "%s_Lod%d.bin" % (car, lod + 1)), parts))
    for me in list(bpy.data.meshes): bpy.data.meshes.remove(me)
    print("CAR %s: source %d, visible %d, LOD1 %d, far %d" % (car, len(body), len(seen), counts[0], counts[1]), flush=True)

os.makedirs(os.path.join(HERE, "out"), exist_ok=True)
args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
for car in args or sorted(f[:-4] for f in os.listdir(os.path.join(HERE, "src")) if f.endswith(".bin")):
    build(car)
