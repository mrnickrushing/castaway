"""Skins a realistic pet mesh (Tripo GLB) onto the pet's Quaternius skeleton so it keeps every clip.

  blender -b -P Tools/blender/pet_rebind.py -- <quaternius.fbx> <model.glb> <out.fbx> <out_albedo.png> <check.png>

1. Import the Quaternius pet (armature, low-poly mesh, Legacy clips) and the GLB.
2. Turn the GLB so its long axis and head match the skeleton's, stand it on the ground and scale it to the old height.
3. Measure the same landmarks on both bodies (nose, front and hind legs, belly, back, top of the head, width) and warp
   the skeleton's rest pose onto the new body piece by piece, so legs sit in legs and the head bones in the head.
   The clips store rotations, so they play on the warped rest pose.
4. Decimate the GLB to a game budget, skin it (bone heat; nearest bone segments where heat fails), drop the old mesh,
   save the albedo, export with the same settings Tools/blender/free_import.py used, and render a check picture
   (rest pose and mid-gallop) from the side.
"""
import math
import os
import sys

import bpy
import bmesh
from mathutils import Vector

a = sys.argv[sys.argv.index("--") + 1:]
src, glb, out, albedo_out, check = a[:5]
FACES = 9000

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src)
arm = next(o for o in bpy.context.scene.objects if o.type == "ARMATURE")
old = [o for o in bpy.context.scene.objects if o.type == "MESH"]
deform = {g.name for o in old for g in o.vertex_groups}
for act in list(bpy.data.actions):
    if act.name.endswith(".001"):
        bpy.data.actions.remove(act)
arm.data.pose_position = "REST"
bpy.context.view_layer.update()


def world_verts(objs):
    dg = bpy.context.evaluated_depsgraph_get()
    pts = []
    for o in objs:
        e = o.evaluated_get(dg)
        m = e.to_mesh()
        pts += [o.matrix_world @ v.co for v in m.vertices]
        e.to_mesh_clear()
    return pts


oldv = world_verts(old)
bones_w = {b.name: (arm.matrix_world @ b.head_local, arm.matrix_world @ b.tail_local) for b in arm.data.bones}
head_y = bones_w["Head"][0].y
tail_y = bones_w["Tail1"][0].y
hdir = 1 if head_y > tail_y else -1          # which way along Y the head points
print("[pet] old head toward %sY, %d verts" % ("+" if hdir > 0 else "-", len(oldv)))

# --- the new mesh ----------------------------------------------------------------------------------------------
before = set(bpy.context.scene.objects)
bpy.ops.import_scene.gltf(filepath=glb)
new = [o for o in bpy.context.scene.objects if o not in before and o.type == "MESH"]
for o in bpy.context.scene.objects:
    if o not in before and o.type != "MESH":
        o.select_set(False)
bpy.ops.object.select_all(action="DESELECT")
for o in new:
    o.select_set(True)
bpy.context.view_layer.objects.active = new[0]
if len(new) > 1:
    bpy.ops.object.join()
body = bpy.context.view_layer.objects.active
bpy.ops.object.parent_clear(type="CLEAR_KEEP_TRANSFORM")
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
for o in list(bpy.context.scene.objects):
    if o not in before and o is not body:
        bpy.data.objects.remove(o, do_unlink=True)

# Long axis -> Y; head (the end holding the highest point, the ears) -> the skeleton's head side.
vs = [v.co.copy() for v in body.data.vertices]
ext = [max(v[i] for v in vs) - min(v[i] for v in vs) for i in range(3)]
if ext[0] > ext[1]:
    body.rotation_euler = (0, 0, math.pi / 2)
    bpy.ops.object.transform_apply(rotation=True)
vs = [v.co.copy() for v in body.data.vertices]
top = max(vs, key=lambda v: v.z)
mid = (min(v.y for v in vs) + max(v.y for v in vs)) / 2
if (top.y - mid) * hdir < 0:
    body.rotation_euler = (0, 0, math.pi)
    bpy.ops.object.transform_apply(rotation=True)
vs = [v.co.copy() for v in body.data.vertices]
oldH = max(v.z for v in oldv)
zmin = min(v.z for v in vs)
s = oldH / (max(v.z for v in vs) - zmin)
cx = (min(v.x for v in vs) + max(v.x for v in vs)) / 2
for v in body.data.vertices:
    v.co = Vector(((v.co.x - cx) * s, v.co.y * s, (v.co.z - zmin) * s))
body.data.update()

# Weld the scan's seam-split vertices (UVs live on the loops and survive), so skinning can't tear it at the seams.
bm = bmesh.new()
bm.from_mesh(body.data)
bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=oldH * 2e-4)
bm.to_mesh(body.data)
bm.free()
body.data.update()

# Game budget.
m = body.modifiers.new("dec", "DECIMATE")
m.ratio = min(1.0, FACES / max(1, len(body.data.polygons)))
bpy.context.view_layer.objects.active = body
bpy.ops.object.modifier_apply(modifier=m.name)
newv = [body.matrix_world @ v.co for v in body.data.vertices]
print("[pet] new mesh %d faces" % len(body.data.polygons))


def landmarks(pts):
    H = max(p.z for p in pts)
    ys = [p.y for p in pts]
    y0, y1 = min(ys), max(ys)
    nose = y1 if hdir > 0 else y0
    rear = y0 if hdir > 0 else y1
    low = [p for p in pts if p.z < 0.12 * H]
    midy = (y0 + y1) / 2
    fr = [p.y for p in low if (p.y - midy) * hdir > 0] or [nose]
    hi = [p.y for p in low if (p.y - midy) * hdir <= 0] or [rear]
    front, hind = sum(fr) / len(fr), sum(hi) / len(hi)
    between = [p for p in pts if min(front, hind) + 0.25 * abs(front - hind) < p.y < max(front, hind) - 0.25 * abs(front - hind)]
    back = max(p.z for p in between) if between else 0.7 * H
    belly = min((p.z for p in between if p.z > 0.15 * H), default=0.4 * H)
    width = max(abs(p.x) for p in between) if between else 0.2 * H
    return dict(H=H, nose=nose, front=front, hind=hind, rear=rear, back=back, belly=belly, width=width)


A, B = landmarks(oldv), landmarks(newv)
print("[pet] old", {k: round(v, 2) for k, v in A.items()})
print("[pet] new", {k: round(v, 2) for k, v in B.items()})


def pl(x, xs, ys):
    """Piecewise linear through (xs, ys), extended past the ends with the end slopes."""
    pts = sorted(zip(xs, ys))
    for (xa, ya), (xb, yb) in zip(pts, pts[1:]):
        if x <= xb or (xb, yb) == pts[-1]:
            if x < pts[0][0]:
                (xa, ya), (xb, yb) = pts[0], pts[1]
            t = (x - xa) / (xb - xa) if xb != xa else 0
            return ya + t * (yb - ya)
    return x


def warp(p):
    y = pl(p.y, [A["nose"], A["front"], A["hind"]], [B["nose"], B["front"], B["hind"]])
    z = pl(p.z, [0, A["belly"], A["back"], A["H"]], [0, B["belly"], B["back"], B["H"]])
    return Vector((p.x * B["width"] / max(1e-4, A["width"]), y, z))


# Warp the rest pose (edit bones live in armature space).
inv = arm.matrix_world.inverted()
bpy.ops.object.select_all(action="DESELECT")
arm.select_set(True)
bpy.context.view_layer.objects.active = arm
bpy.ops.object.mode_set(mode="EDIT")
for eb in arm.data.edit_bones:
    h, t = bones_w[eb.name]
    roll = eb.roll
    eb.head = inv @ warp(h)
    eb.tail = inv @ warp(t)
    eb.roll = roll
bpy.ops.object.mode_set(mode="OBJECT")
for b in arm.data.bones:
    b.use_deform = b.name in deform
arm.data.pose_position = "POSE"

# Skin it.
for o in old:
    bpy.data.objects.remove(o, do_unlink=True)
bpy.ops.object.select_all(action="DESELECT")
body.select_set(True)
arm.select_set(True)
bpy.context.view_layer.objects.active = arm
bpy.ops.object.parent_set(type="ARMATURE_AUTO")
weighted = sum(1 for v in body.data.vertices if any(g.weight > 0.01 for g in v.groups))
print("[pet] bone heat weighted %d / %d verts" % (weighted, len(body.data.vertices)))
if weighted < 0.97 * len(body.data.vertices):
    # Heat failed (open or self-touching scan meshes): skin a watertight voxel remesh instead and copy its weights over.
    for g in list(body.vertex_groups):
        body.vertex_groups.remove(g)
    proxy = body.copy()
    proxy.data = body.data.copy()
    proxy.modifiers.clear()
    bpy.context.scene.collection.objects.link(proxy)
    r = proxy.modifiers.new("vox", "REMESH")
    r.mode, r.voxel_size = "VOXEL", oldH * 0.012
    bpy.ops.object.select_all(action="DESELECT")
    proxy.select_set(True)
    bpy.context.view_layer.objects.active = proxy
    bpy.ops.object.modifier_apply(modifier=r.name)
    arm.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.parent_set(type="ARMATURE_AUTO")
    got = sum(1 for v in proxy.data.vertices if any(g.weight > 0.01 for g in v.groups))
    print("[pet] proxy heat weighted %d / %d verts" % (got, len(proxy.data.vertices)))
    for g in proxy.vertex_groups:
        body.vertex_groups.new(name=g.name)
    dt = body.modifiers.new("dt", "DATA_TRANSFER")
    dt.object, dt.use_vert_data = proxy, True
    dt.data_types_verts = {"VGROUP_WEIGHTS"}
    dt.vert_mapping = "POLYINTERP_NEAREST"
    dt.layers_vgroup_select_src, dt.layers_vgroup_select_dst = "ALL", "NAME"
    bpy.ops.object.select_all(action="DESELECT")
    body.select_set(True)
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.modifier_move_to_index(modifier="dt", index=0)
    bpy.ops.object.modifier_apply(modifier="dt")
    bpy.data.objects.remove(proxy, do_unlink=True)
    print("[pet] used remesh-proxy weights")

# Albedo out.
img = next((n.image for mat in body.data.materials if mat and mat.use_nodes for n in mat.node_tree.nodes
            if n.type == "TEX_IMAGE" and n.image), None)
if img:
    img = img.copy()
    if max(img.size) > 1024:
        img.scale(1024, 1024)
    img.filepath_raw = albedo_out
    img.file_format = "PNG"
    img.save()
    print("[pet] albedo", albedo_out, tuple(img.size))

# Export like free_import.py.
bpy.ops.object.select_all(action="DESELECT")
bpy.ops.export_scene.fbx(filepath=out, use_selection=False, apply_scale_options="FBX_SCALE_ALL", add_leaf_bones=False,
                         bake_anim=True, bake_anim_use_all_actions=True, bake_anim_use_nla_strips=False,
                         bake_anim_simplify_factor=0.5, mesh_smooth_type="FACE", object_types={"ARMATURE", "MESH"})
print("[pet] exported", out, "faces", len(body.data.polygons), "anims", [x.name for x in bpy.data.actions])

# Check picture: rest, then mid-gallop and mid-walk, from the side.
scene = bpy.context.scene
scene.render.engine = "BLENDER_WORKBENCH"
scene.display.shading.color_type = "TEXTURE"
scene.display.shading.light = "STUDIO"
scene.render.resolution_x, scene.render.resolution_y = 900, 600
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
scene.collection.objects.link(cam)
cam.data.type = "ORTHO"
L = abs(B["nose"] - B["rear"]) * 1.5
cam.data.ortho_scale = max(L, B["H"] * 1.6)
cam.location = (L * 3, (B["nose"] + B["rear"]) / 2, B["H"] / 2)
cam.rotation_euler = (math.pi / 2, 0, math.pi / 2)
scene.camera = cam
frames = []
for name, frac in (("Idle", 0.0), ("Walk", 0.5), ("Gallop", 0.5), ("Attack", 0.45)):
    act = next((x for x in bpy.data.actions if x.name.endswith("|" + name)), None)
    if act is None:
        continue
    arm.animation_data_create()
    arm.animation_data.action = act
    if getattr(act, "slots", None):
        arm.animation_data.action_slot = act.slots[0]
    f0, f1 = act.frame_range
    scene.frame_set(int(f0 + (f1 - f0) * frac))
    p = check.replace(".png", "_%s.png" % name)
    scene.render.filepath = p
    bpy.ops.render.render(write_still=True)
    frames.append(p)
print("[pet] check", frames)
