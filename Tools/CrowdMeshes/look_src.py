import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from crowdlib import *
out = sys.argv[sys.argv.index("--") + 1]
bpy.ops.wm.read_factory_settings(use_empty=True)
x = 0
for slot in (1, 11):
    tex, bones, verts, tris = load(slot); m = material(tex)
    for ang in (0, 90, 180):
        o = make_object("s%d_%d" % (slot, ang), verts, tris, bones, m)
        o.rotation_euler = (0, 0, math.radians(ang)); o.location = (2.9 - x * 1.15, 0, 0); x += 1
render(6.9, out + "/src_look.png", (2400, 800))
# pieces of one male and one female, coloured separately
import colorsys
for slot in (1, 11):
    tex, bones, verts, tris = load(slot)
    o = make_object("p", verts, tris, bones, material(tex))
    cs = components(o.data)
    print("RESULT slot", slot, "pieces", len(cs))
    for c in cs[:20]:
        vs = set(v for i in c for v in o.data.polygons[i].vertices)
        b = {}
        for v in vs:
            g = max(o.data.vertices[v].groups, key=lambda g: g.weight).group; b[bones[g]] = b.get(bones[g], 0) + 1
        zs = [o.data.vertices[v].co.z for v in vs]
        print("RESULT  tris", len(c), "z %.2f %.2f" % (min(zs), max(zs)), sorted(b, key=b.get, reverse=True)[:4])
