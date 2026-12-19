import gzip, json, struct, numpy as np


def read(f):
    b = gzip.open("unity/Assets/Resources/Han3D/" + f + ".han3d").read()
    n = int.from_bytes(b[12:16], "little")
    g = json.loads(b[20 : 20 + n])

    def a(i):
        v = g["accessors"][i]
        return np.frombuffer(
            b,
            {5126: "f", 5121: "B", 5123: "H", 5125: "I"}[v["componentType"]],
            v["count"] * {"VEC3": 3, "VEC4": 4, "SCALAR": 1}[v["type"]],
            28
            + n
            + g["bufferViews"][v["bufferView"]]["byteOffset"]
            + v.get("byteOffset", 0),
        ).reshape(v["count"], -1)

    return g, a


import bpy, sys, math
from mathutils import Vector

bpy.ops.wm.read_factory_settings(use_empty=True)
s = bpy.context.scene
s.render.engine = "CYCLES"
s.cycles.samples = 8
s.cycles.use_denoising = False
s.render.resolution_x = 1620
s.render.resolution_y = 1620
s.render.resolution_percentage = 100
s.world = bpy.data.worlds.new("Day")
s.world.color = (0.42, 0.48, 0.6)
s.view_settings.view_transform = "AgX"


def point(o, d):
    o.rotation_euler = Vector(d).to_track_quat("-Z", "Y").to_euler()


for d, e in [((0.6, 0.55, -1), 3.3), ((-0.4, -0.8, -0.6), 2.2)]:
    bpy.ops.object.light_add(type="SUN")
    o = bpy.context.object
    o.data.energy = e
    o.data.angle = 0.25
    point(o, d)
bpy.ops.object.camera_add(location=(0, -24, 7))
cam = bpy.context.object
point(cam, -cam.location)
cam.data.type = "ORTHO"
cam.data.ortho_scale = 9.4
s.camera = cam
mat = bpy.data.materials.new("Vertex pigment")
mat.use_nodes = True
nt = mat.node_tree
rgb = nt.nodes.new("ShaderNodeVertexColor")
rgb.layer_name = "Color"
nt.links.new(rgb.outputs[0], nt.nodes["Principled BSDF"].inputs[0])


def show(f, i):
    g, a = read(f)
    V = []
    T = []
    C = []
    N = []
    for p in g["meshes"][0]["primitives"]:
        att = p["attributes"]
        T.extend(a(p["indices"]).reshape(-1, 3).astype(int) + len(V))
        V.extend(a(att["POSITION"]))
        C.extend(a(att["COLOR_0"]) / 65535.0)
        N.extend(a(att["NORMAL"]))
    v = np.array(V)
    v -= 0.5 * (v.min(0) + v.max(0))
    v *= 2.78 / max(np.ptp(v, axis=0))
    m = bpy.data.meshes.new(f)
    m.from_pydata(v.tolist(), [], np.array(T).tolist())
    m.update()
    c = m.color_attributes.new(name="Color", type="FLOAT_COLOR", domain="POINT")
    c.data.foreach_set("color", np.array(C, "f").flatten())
    m.polygons.foreach_set("use_smooth", np.ones(len(T), bool))
    m.normals_split_custom_set_from_vertices(N)
    m.materials.append(mat)
    o = bpy.data.objects.new(f, m)
    s.collection.objects.link(o)
    o.rotation_euler = (math.pi / 2, 0, -0.42 if i < 7 else -0.85)
    o.location = ((i % 3 - 1) * 3.1, 0, (1 - i // 3) * 3.23)


for i, f in enumerate(
    "C_farmer K_guard K_pike K_bow K_scout K_medic K_cavalry K_ram K_breaker".split()
):
    show(f, i)
path = sys.argv[-1]
s.render.filepath = path + ".png"
bpy.ops.wm.save_as_mainfile(filepath=path + ".blend")
bpy.ops.render.render(write_still=True)
