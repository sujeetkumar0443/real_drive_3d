# Shared helpers (run inside headless Blender). Blender co = the raw Unity mesh data (Z up in these FBX meshes), same winding.
import bpy, bmesh, struct, os
from mathutils import Vector
PROJECT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))

def load(slot):
    with open(os.path.join(PROJECT, "Tools/CrowdMeshes/src/%02d.bin" % slot), "rb") as f:
        def rd(fmt): return struct.unpack("<" + fmt, f.read(struct.calcsize("<" + fmt)))
        def rstr():
            n = 0; s = 0
            while True:
                b = f.read(1)[0]; n |= (b & 127) << s; s += 7
                if b < 128: break
            return f.read(n).decode()
        tex = rstr(); bones = [rstr() for _ in range(rd("i")[0])]
        verts = []
        for _ in range(rd("i")[0]):
            x, y, z, u, v = rd("5f"); w = rd("ifififif")
            verts.append(((x, y, z), (u, v), [(w[i], w[i + 1]) for i in range(0, 8, 2) if w[i + 1] > 0]))
        n = rd("i")[0]; idx = rd("%di" % n)
    tris = [(idx[i], idx[i + 1], idx[i + 2]) for i in range(0, n, 3)]
    return tex, bones, verts, tris

def material(tex):
    img = bpy.data.images.load(os.path.join(PROJECT, tex), check_existing=True)
    m = bpy.data.materials.new("m"); m.use_nodes = True
    nt = m.node_tree; n = nt.nodes.new("ShaderNodeTexImage"); n.image = img; nt.nodes.active = n
    return m

def make_object(name, verts, tris, bones, mat):
    """verts: (co, uv, weights). Welds by position; UVs stay per corner."""
    key = {}; vid = []; cos = []; ws = []
    for co, uv, w in verts:
        k = tuple(round(c * 20000) for c in co)
        if k not in key: key[k] = len(cos); cos.append(co); ws.append(w)
        vid.append(key[k])
    faces = []; fuv = []; seen = set()
    for t in tris:
        f = tuple(vid[i] for i in t)
        if len(set(f)) < 3 or frozenset(f) in seen: continue
        seen.add(frozenset(f)); faces.append(f); fuv.append([verts[i][1] for i in t])
    me = bpy.data.meshes.new(name); me.from_pydata(cos, [], faces)
    uvl = me.uv_layers.new(name="uv")
    for p, uvs in zip(me.polygons, fuv):
        for li, uv in zip(p.loop_indices, uvs): uvl.data[li].uv = uv
    me.materials.append(mat)
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o)
    groups = [o.vertex_groups.new(name=b) for b in bones]
    for i, w in enumerate(ws):
        for b, val in w: groups[b].add([i], val, "REPLACE")
    return o

def render(objs_at, path, res=(1800, 900), height=2.0, views=1):
    sc = bpy.context.scene
    cam = bpy.data.cameras.new("c"); cam.type = "ORTHO"; cam.ortho_scale = objs_at
    co = bpy.data.objects.new("c", cam); sc.collection.objects.link(co); sc.camera = co
    co.location = (0, 10, 0.9); co.rotation_euler = (1.5707963, 0, 3.14159265)
    sc.render.engine = "BLENDER_WORKBENCH"; sh = sc.display.shading
    sh.light = "STUDIO"; sh.color_type = "TEXTURE"; sh.show_backface_culling = True
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.world = bpy.data.worlds.new("w"); sc.world.color = (0.6, 0.65, 0.7)
    sc.view_settings.view_transform = "Standard"
    sc.render.film_transparent = False
    sc.render.filepath = path; bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(co)

def components(me):
    """list of lists of polygon indices, connected through shared vertices."""
    parent = list(range(len(me.vertices)))
    def find(a):
        while parent[a] != a: parent[a] = parent[parent[a]]; a = parent[a]
        return a
    for p in me.polygons:
        r = find(p.vertices[0])
        for v in p.vertices[1:]: parent[find(v)] = r
    out = {}
    for p in me.polygons: out.setdefault(find(p.vertices[0]), []).append(p.index)
    return sorted(out.values(), key=len, reverse=True)
