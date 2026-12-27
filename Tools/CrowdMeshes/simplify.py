# PROMPT_38b: crowd LODs from the dumped Lite meshes (CrowdBuilder.Dump). Headless Blender:
#   blender -b --factory-startup --python Tools/CrowdMeshes/simplify.py -- [slots e.g. 1,11] [--look DIR]
# Writes Tools/CrowdMeshes/out/NN_LODk.bin (read by CrowdBuilder.Build).
import sys, os, math, struct
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from crowdlib import *
from mathutils.bvhtree import BVHTree

# triangles per piece kind: (LOD0, LOD1). A kind that is missing from a LOD (0) is dropped.
MALE = {"head": (470, 150), "hair": (170, 60), "hand": (112, 44), "jacket": (380, 170), "pants": (260, 110), "shirt": (60, 16), "collar": (40, 0), "shoe": (60, 30), "ankle": (16, 8), "eye": (18, 6)}
FEMALE = {"skin": (1380, 390), "hair": (240, 80), "shirt": (340, 100), "shorts": (260, 120), "shoe": (100, 36), "eye": (20, 6)}
LAYER = {"skin": 0, "head": 0, "ankle": 1, "pants": 2, "shorts": 2, "trim": 3, "shirt": 3, "jacket": 4, "collar": 5}

def bone_stats(o, bones):
    count = {}
    for v in o.data.vertices:
        if v.groups:
            g = max(v.groups, key=lambda g: g.weight).group; count[bones[g]] = count.get(bones[g], 0) + 1
    return max(count, key=count.get)

def split(o, faces, name):
    """new object from a subset of the faces of o (keeps UVs and groups)."""
    d = o.copy(); d.data = o.data.copy(); d.name = name; bpy.context.scene.collection.objects.link(d)
    keep = set(faces); bm = bmesh.new(); bm.from_mesh(d.data); bm.faces.ensure_lookup_table()
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.index not in keep], context="FACES")
    bm.to_mesh(d.data); bm.free(); return d

def info(o, bones):
    co = [v.co for v in o.data.vertices]
    lo = Vector((min(c.x for c in co), min(c.y for c in co), min(c.z for c in co)))
    hi = Vector((max(c.x for c in co), max(c.y for c in co), max(c.z for c in co)))
    return dict(o=o, n=len(o.data.polygons), lo=lo, hi=hi, c=(lo + hi) / 2, bone=bone_stats(o, bones))

def classify(pieces, female):
    kinds = {}
    def add(k, p): kinds.setdefault(k, []).append(p)
    if female:
        body = max(pieces, key=lambda p: p["n"]); add("skin", body)
        for p in pieces:
            if p is body: continue
            z0, z1, n = p["lo"].z, p["hi"].z, p["n"]
            if z1 < 0.3: add("shoe", p)
            elif z0 > 1.45 and p["bone"] == "Head":
                if n >= 250 and z1 - z0 < 0.05 and p["hi"].x - p["lo"].x < 0.05: add("eye", p)
                else: add("hair", p)
            elif n >= 600 and z0 > 1.0: add("shirt", p)
            elif n >= 600: add("shorts", p)
            elif p["bone"] == "Head" or z0 > 1.4: add("hair", p)
            elif n >= 20 and z1 < 1.2: add("shorts", p)
    else:
        rest = []
        for p in pieces:
            z0, z1, n = p["lo"].z, p["hi"].z, p["n"]
            if "Hand" in p["bone"] or (z0 > 1.3 and abs(p["c"].x) > 0.55): add("hand", p)
            elif z0 > 1.58 and z1 - z0 < 0.06 and n < 400: add("eye", p)
            elif z1 < 0.13: add("shoe", p)
            elif z1 < 0.35 and n < 200: add("ankle", p)
            elif z0 > 1.35 and z1 > 1.68: rest.append(p)
            elif p["hi"].x - p["lo"].x > 1.0: add("jacket", p)
            elif z1 < 1.15 and z0 < 0.35: add("pants", p)
            elif z0 > 1.2: add("collar", p)
            else: add("shirt", p)
        rest.sort(key=lambda p: p["lo"].z)
        add("head", rest[0])
        for p in rest[1:]: add("hair", p)
    return kinds

SWATCH = Vector((0.08, 0.92))   # unused (transparent) corner of every female atlas; CrowdBuilder paints the hair colour there

def hair_colour(tex, cards):
    """median colour of what the hair cards show (they are semi-transparent strands, so no single texel is safe)."""
    img = bpy.data.images.load(os.path.join(PROJECT, tex), check_existing=True)
    W, H = img.size; px = pixels(img)
    found = []
    for p in cards:
        uvl = p["o"].data.uv_layers.active.data
        for f in p["o"].data.polygons:
            c = [uvl[i].uv for i in f.loop_indices]
            for a in range(1, 8):
                for b in range(1, 8 - a):
                    u = c[0] * (a / 8) + c[1] * (b / 8) + c[2] * ((8 - a - b) / 8)
                    i = ((int(u.y * H) % H) * W + int(u.x * W) % W) * 4
                    if px[i + 3] > 0.6: found.append((px[i] + px[i + 1] + px[i + 2], px[i], px[i + 1], px[i + 2]))
    found.sort()
    mid = found[int(len(found) * 0.3):int(len(found) * 0.6)]
    return [sum(t[k] for t in mid) / len(mid) for k in (1, 2, 3)]

HAIR = [0.0, 0.0, 0.0]

def make_hair(kinds, tex, bones, mat, face_info):
    cards = kinds.pop("hair")
    eye_z, head_y = face_info
    texel = SWATCH
    HAIR[:] = hair_colour(tex, cards)
    keep = [p for p in cards if not (p["c"].y < head_y - 0.055 and p["c"].z < eye_z + 0.065)]
    cos = []; faces = []
    for p in keep:
        base = len(cos); me = p["o"].data
        cos += [v.co.copy() for v in me.vertices]; faces += [[base + i for i in f.vertices] for f in me.polygons]
    # scalp: paint the skin under the hair with the hair colour
    bvh = BVHTree.FromPolygons(cos, faces)
    body = kinds["skin"][0]["o"]; me = body.data; uvl = me.uv_layers.active.data
    head = bones.index("Head")
    painted = 0
    for f in me.polygons:
        c = f.center
        if c.z < eye_z - 0.04: continue
        if not (c.z > eye_z + 0.075 or (c.y > head_y + 0.015 and c.z > eye_z - 0.01)): continue
        hit = bvh.find_nearest(c, 0.035)
        if hit[0] is None and c.z < eye_z + 0.09: continue
        for li in f.loop_indices: uvl[li].uv = texel
        painted += 1
    hm = bpy.data.meshes.new("hair"); hm.from_pydata(cos, [], faces); hm.materials.append(mat)
    o = bpy.data.objects.new("hair", hm); bpy.context.scene.collection.objects.link(o)
    bpy.context.view_layer.objects.active = o
    s = o.modifiers.new("s", "SOLIDIFY"); s.thickness = 0.012; s.offset = 0
    r = o.modifiers.new("r", "REMESH"); r.mode = "VOXEL"; r.voxel_size = 0.011
    dg = bpy.context.evaluated_depsgraph_get()
    new = bpy.data.meshes.new_from_object(o.evaluated_get(dg))
    o.modifiers.clear(); o.data = new
    # drop crumbs
    bm = bmesh.new(); bm.from_mesh(new); bmesh.ops.triangulate(bm, faces=bm.faces); bm.to_mesh(new); bm.free()
    cs = components(new); big = [i for c in cs if len(c) > 120 for i in c]
    h = split(o, big, "haircap"); bpy.data.objects.remove(o)
    me = h.data
    if not me.materials: me.materials.append(mat)
    uvl = me.uv_layers.new(name="uv") if not me.uv_layers else me.uv_layers.active
    for l in uvl.data: l.uv = texel
    groups = [h.vertex_groups.get(b) or h.vertex_groups.new(name=b) for b in bones]
    groups[head].add(list(range(len(me.vertices))), 1.0, "REPLACE")
    kinds["hair"] = [info(h, bones)]
    for p in cards: bpy.data.objects.remove(p["o"])
    return painted

_PX = {}
def pixels(img):
    if img.name not in _PX: _PX[img.name] = img.pixels[:]
    return _PX[img.name]

def opacity(tex, p):
    img = bpy.data.images.load(os.path.join(PROJECT, tex), check_existing=True)
    W, H = img.size; uvl = p["o"].data.uv_layers.active.data; a = 0.0; px = pixels(img)
    for f in p["o"].data.polygons:
        u = sum((uvl[i].uv for i in f.loop_indices), Vector((0, 0))) / f.loop_total
        a += px[((int(u.y * H) % H) * W + int(u.x * W) % W) * 4 + 3]
    return a / len(p["o"].data.polygons)

def remove_hidden(kinds):
    """delete the faces that lie under a higher clothing layer (they would poke through after the collapse)."""
    layered = [(LAYER[k], p) for k, ps in kinds.items() if k in LAYER for p in ps]
    todo = []
    for lv, p in layered:
        cos = []; faces = []
        for lv2, q in layered:
            if lv2 <= lv: continue
            base = len(cos); me = q["o"].data
            cos += [v.co.copy() for v in me.vertices]; faces += [[base + i for i in f.vertices] for f in me.polygons]
        if not faces: continue
        bvh = BVHTree.FromPolygons(cos, faces)
        me = p["o"].data
        def covered(pt, n):
            return bvh.ray_cast(pt - n * 0.004, n, 0.06)[0] is not None
        vn = [v.normal.copy() for v in me.vertices]
        vc = [covered(v.co, vn[v.index]) for v in me.vertices]
        fc = [all(vc[i] for i in f.vertices) and covered(f.center, f.normal) for f in me.polygons]
        # keep one ring under the hem
        open_v = set(i for f in me.polygons if not fc[f.index] for i in f.vertices)
        dead = [f.index for f in me.polygons if fc[f.index] and not any(i in open_v for i in f.vertices)]
        sink = [(i, vn[i]) for i in range(len(me.vertices)) if vc[i]]   # what stays under cloth goes a little deeper
        for i, n in sink: me.vertices[i].co -= n * 0.007
        todo.append((p, set(dead)))
    for p, dead in todo:
        bm = bmesh.new(); bm.from_mesh(p["o"].data); bm.faces.ensure_lookup_table()
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.index in dead], context="FACES")
        bm.to_mesh(p["o"].data); bm.free(); p["n"] = len(p["o"].data.polygons)

def tris_of(me): return sum(len(f.vertices) - 2 for f in me.polygons)

def decimate(o, target, select=None):
    """collapse to `target` triangles; with `select` only that vertex set is touched (and counted)."""
    me = o.data
    def count():
        me2 = o.data
        if select is None: return tris_of(me2)
        g = o.vertex_groups["_sel"].index
        sel = set(v.index for v in me2.vertices if any(x.group == g and x.weight > 0.5 for x in v.groups))
        return sum(1 for f in me2.polygons if all(i in sel for i in f.vertices))
    if select is not None:
        sg = o.vertex_groups.new(name="_sel"); sg.add(list(select), 1.0, "REPLACE")
    bpy.context.view_layer.objects.active = o
    for attempt in range(4):
        have = count()
        if have <= target * 1.08: break
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_mode(type="VERT"); bpy.ops.mesh.select_all(action="DESELECT")
        bm = bmesh.from_edit_mesh(o.data); bm.verts.ensure_lookup_table()
        if select is None:
            for v in bm.verts: v.select = True
        else:
            dl = bm.verts.layers.deform.active; g = o.vertex_groups["_sel"].index
            for v in bm.verts: v.select = v[dl].get(g, 0) > 0.5
        bm.select_mode = {"VERT"}; bm.select_flush_mode(); bmesh.update_edit_mesh(o.data)
        bpy.ops.mesh.decimate(ratio=max(0.02, target / have))
        bpy.ops.object.mode_set(mode="OBJECT")
    if select is not None: o.vertex_groups.remove(o.vertex_groups["_sel"])

def budget_skin(o, bones, total, lod):
    """female skin is one piece: head, hands, feet and the rest get their own share."""
    def region(v):
        b = bones[max(v.groups, key=lambda g: g.weight).group]
        if "Hand" in b: return "hand"
        if b in ("Head", "Neck"): return "head"
        return "body"
    share = {"head": 0.36, "hand": 0.2, "body": 0.44} if lod == 0 else {"head": 0.24, "hand": 0.06, "body": 0.70}   # at 25 m and more the limbs matter, not the fingers
    for name in ("body", "hand", "head"):
        sel = [v.index for v in o.data.vertices if v.groups and region(v) == name]
        decimate(o, int(total * share[name]), sel)

def build(slot, lod):
    tex, bones, verts, tris = load(slot); mat = material(tex)
    whole = make_object("whole", verts, tris, bones, mat)
    cs = components(whole.data)
    pieces = [info(split(whole, c, "p%d" % i), bones) for i, c in enumerate(cs)]
    bpy.data.objects.remove(whole)
    female = slot > 10
    kinds = classify(pieces, female)
    used = set(p["o"].name for ps in kinds.values() for p in ps)
    for p in pieces:
        if p["o"].name not in used: bpy.data.objects.remove(p["o"])
    budgets = FEMALE if female else MALE
    for k, ps in kinds.items():
        if k != "hair":
            for p in ps: p["o"].name = k
    if female:
        eyes = kinds["eye"]; body = kinds["skin"][0]
        eye_z = sum(p["c"].z for p in eyes) / len(eyes)
        headv = [v.co for v in body["o"].data.vertices if v.co.z > eye_z]
        head_y = (min(c.y for c in headv) + max(c.y for c in headv)) / 2
        make_hair(kinds, tex, bones, mat, (eye_z, head_y))
    if lod == 1:   # loose pocket / waistband scraps cannot collapse and do not read beyond 25 m
        for p in [p for p in kinds.get("shorts", []) if p["n"] < 100]:
            kinds["shorts"].remove(p); bpy.data.objects.remove(p["o"])
    for k in [k for k in kinds if budgets[k][lod] == 0]:
        for p in kinds.pop(k): bpy.data.objects.remove(p["o"])
    remove_hidden(kinds)
    if "eye" in kinds:   # two shells per eye (eyeball and clear cornea): keep the opaque one of each side
        best = {}
        for p in kinds["eye"]:
            s = p["c"].x > 0; p["a"] = opacity(tex, p)
            print("eye shell", slot, s, p["n"], round(p["a"], 2), round(p["lo"].y, 4))
            if s not in best or p["a"] > best[s]["a"] + 0.02: best[s] = p
        for p in kinds["eye"]:
            if p not in best.values(): bpy.data.objects.remove(p["o"])
        kinds["eye"] = list(best.values())
    out = []
    for k, ps in kinds.items():
        target = budgets[k][lod]
        if target == 0:
            for p in ps: bpy.data.objects.remove(p["o"])
            continue
        total = sum(tris_of(p["o"].data) for p in ps)
        for p in ps:
            o = p["o"]
            share = target if k in ("hand", "shoe", "ankle", "eye") else max(8, int(target * tris_of(o.data) / max(1, total)))
            if k == "shorts" and tris_of(o.data) <= 120: share = max(share, 10) if lod == 0 else share
            if k == "skin": budget_skin(o, bones, share, lod)
            else: decimate(o, share)
            if k in ("shirt", "shorts", "pants", "jacket", "collar", "trim"):   # lift the cloth a little off the skin
                me = o.data; push = 0.005 if lod == 0 else 0.008
                ns = [v.normal.copy() for v in me.vertices]
                for v in me.vertices: v.co += ns[v.index] * push
            out.append((k, o))
    return tex, bones, out

def export(objs, path):
    keys = {}; V = []; I = []
    for k, o in objs:
        me = o.data; me.calc_loop_triangles(); uvl = me.uv_layers.active.data
        names = [g.name for g in o.vertex_groups]
        normals = [v.normal.copy() for v in me.vertices]
        for t in me.loop_triangles:
            if t.area < 1e-9: continue
            for li, vi in zip(t.loops, t.vertices):
                uv = uvl[li].uv
                key = (o.name, vi, round(uv.x, 5), round(uv.y, 5))
                if key not in keys:
                    w = sorted(((bone_index[names[g.group]], g.weight) for g in me.vertices[vi].groups if g.weight > 0), key=lambda a: -a[1])[:2]
                    if not w: w = [(0, 1.0)]
                    while len(w) < 2: w.append((w[0][0], 0.0))
                    s = w[0][1] + w[1][1]
                    keys[key] = len(V)
                    V.append(tuple(me.vertices[vi].co) + tuple(normals[vi]) + (uv.x, uv.y, w[0][0], w[0][1] / s, w[1][0], w[1][1] / s))
                I.append(keys[key])
    with open(path, "wb") as f:
        f.write(struct.pack("<3f", *HAIR))     # hair colour (sRGB), zero when there is no swatch
        f.write(struct.pack("<i", len(V)))
        for v in V: f.write(struct.pack("<8fifif", *v))
        f.write(struct.pack("<i", len(I))); f.write(struct.pack("<%di" % len(I), *I))
    return len(I) // 3

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
look = None
if "--look" in args:
    i = args.index("--look"); look = args[i + 1]; del args[i:i + 2]
slots = [int(s) for s in args[0].split(",")] if args else list(range(1, 21))
os.makedirs(os.path.join(PROJECT, "Tools/CrowdMeshes/out"), exist_ok=True)
for slot in slots:
    for lod in (0, 1):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        _PX.clear()
        HAIR[:] = [0.0, 0.0, 0.0]
        tex, bones, objs = build(slot, lod)
        bone_index = {b: i for i, b in enumerate(bones)}
        n = export(objs, os.path.join(PROJECT, "Tools/CrowdMeshes/out/%02d_LOD%d.bin" % (slot, lod)))
        by = {}
        for k, o in objs: by[k] = by.get(k, 0) + tris_of(o.data)
        if HAIR[0] > 0: print("RESULT hair", [round(c, 2) for c in HAIR])
        print("RESULT slot %d lod %d tris %d %s" % (slot, lod, n, by))
        if look:
            src = [o for k, o in objs]
            if HAIR[0] > 0:
                img = next(i for i in bpy.data.images if i.filepath.endswith("Atlas.png"))
                W, H = img.size; px = list(img.pixels)
                for y in range(int(H * .86), int(H * .98)):
                    for x in range(int(W * .02), int(W * .14)): px[(y * W + x) * 4:(y * W + x) * 4 + 4] = HAIR + [1.0]
                img.pixels = px
            for j, ang in enumerate((0, 90, 180)):   # raw mesh faces -y: 180 is the front for this camera
                for o in src:
                    d = o if j == 0 else o.copy()
                    if j: bpy.context.scene.collection.objects.link(d)
                    d.rotation_euler = (0, 0, math.radians(ang)); d.location = (1.6 * (1 - j), 0, 0)
            render(4.8, os.path.join(look, "n%02d_%d.png" % (slot, lod)), (1800, 800))
