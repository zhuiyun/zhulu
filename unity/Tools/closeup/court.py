"""Blender inspection of the runtime paving mesh and the production palette assets.
Pass the directory exported by world-surface.ps1 and an absolute output prefix.
"""

import bpy, sys, gzip, tempfile, struct, numpy as np
from pathlib import Path
from mathutils import Vector

folder, out = sys.argv[-2:]
folder = Path(folder)
bpy.ops.wm.read_factory_settings(use_empty=True)
s = bpy.context.scene
s.render.engine = "CYCLES"
s.cycles.samples = 12
s.cycles.use_denoising = False
s.render.resolution_x = 1540
s.render.resolution_y = 1060
s.render.resolution_percentage = 100
s.world = bpy.data.worlds.new("Light")
s.world.color = (0.43, 0.54, 0.72)
s.view_settings.view_transform = "AgX"


def aim(o, d):
    o.rotation_euler = Vector(d).to_track_quat("-Z", "Y").to_euler()


for d, e in [((0.6, 0.45, -1), 4.4), ((-0.5, -0.9, -0.5), 1.6)]:
    bpy.ops.object.light_add(type="SUN")
    o = bpy.context.object
    o.data.energy = e
    o.data.angle = 0.12
    aim(o, d)
bpy.ops.object.camera_add(location=(2.1, -4.8, 3.6))
cam = bpy.context.object
s.camera = cam
cam.data.type = "ORTHO"
cam.data.ortho_scale = 4.2
aim(cam, Vector((0, 0.12, 0.19)) - cam.location)
mat = bpy.data.materials.new("Vertex pigment")
mat.use_nodes = True
nt = mat.node_tree
rgb = nt.nodes.new("ShaderNodeVertexColor")
rgb.layer_name = "Color"
nt.links.new(rgb.outputs[0], nt.nodes["Principled BSDF"].inputs[0])


def mesh(k, p, t, c):
    m = bpy.data.meshes.new(k)
    m.from_pydata(p.tolist(), [], t.tolist())
    m.update()
    attr = m.color_attributes.new(name="Color", type="FLOAT_COLOR", domain="POINT")
    attr.data.foreach_set("color", np.array(c, "f").flatten())
    m.materials.append(mat)
    o = bpy.data.objects.new(k, m)
    s.collection.objects.link(o)
    return o


def floor():
    b = (folder / "paving.mesh").read_bytes()
    v, i = struct.unpack_from("<ii", b)
    pts = np.frombuffer(b, "<f4", v * 3, 8).reshape(-1, 3)
    c = np.frombuffer(b, "B", 3 * v, 8 + 12 * v).reshape(-1, 3) / 255.0
    idx = np.frombuffer(b, "<i4", i, 8 + 15 * v).reshape(-1, 3)
    mesh("Road and court", pts, idx[:, ::-1], np.c_[c**2.2, np.ones(v)])
    bpy.ops.mesh.primitive_plane_add(size=200, location=(0, 0, -0.006))
    soil = bpy.data.materials.new("Subgrade")
    soil.diffuse_color = (0.21, 0.133, 0.084, 1)
    bpy.context.object.data.materials.append(soil)


def render(name):
    s.render.filepath = out + name + ".png"
    bpy.ops.render.render(write_still=True)


floor()
if "--buildings-only" not in sys.argv:
    render("-Paving")
for obj in list(s.objects):
    if obj.type == "MESH":
        obj.hide_render = True
stream = Path("unity/Assets/Resources/ZhuluWorld/Stream")
b = gzip.open(stream / "Overview4.bytes").read()
with tempfile.TemporaryDirectory() as temp:
    p = Path(temp) / "palette.png"
    p.write_bytes(b[b.rfind(b"\x89PNG") :])
    im = bpy.data.images.load(str(p))
    palette = np.array(im.pixels[:]).reshape(512, 512, 4)[4::8, 4::8, :].reshape(-1, 4)


def building(k, x, y):
    b = gzip.open(stream / ("Model_" + k + ".bytes")).read()
    a = 7 + b[6]
    v, f = struct.unpack_from("<HH", b, a)
    pts = np.frombuffer(b, "<i2", 3 * v, a + 4).reshape(-1, 3) / 3600.0
    faces = np.frombuffer(b, "<u2", 4 * f, a + 4 + 6 * v).reshape(-1, 4)
    verts = pts[faces[:, :3].ravel()][:, [0, 2, 1]]
    verts = verts - ((verts.min(0) + verts.max(0)) * 0.5)
    verts *= 3.58 / max(np.ptp(verts, axis=0))
    o = mesh(
        k,
        verts,
        np.arange(3 * f).reshape(-1, 3),
        np.repeat(palette[faces[:, 3]], 3, axis=0),
    )
    o.location = Vector((x, 0, y))
    o.rotation_euler.z = -0.44


for i, k in enumerate(["Barracks", "Arsenal", "Market", "Beacon", "Pass", "Infirmary"]):
    building(k, 4.3 * (i % 3 - 1), 2.32 if i < 3 else -2.32)
cam.location = (0, -20, 10)
aim(cam, -cam.location)
cam.data.ortho_scale = 13
render("-Buildings")
