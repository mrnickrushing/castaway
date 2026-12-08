"""Writes a light distant version of a game model: same UVs and textures, fewer triangles.

  blender -b -P Tools/blender/lod.py -- <game.fbx> <out_far.fbx> <triangles>
  blender -b -P Tools/blender/lod.py -- <game.fbx> <out_far.fbx> <triangles> --cards <material part> <keep> <grow>

Used for parked yard wagons, which are seen from 100+ m away. Round-trips the FBX with the same
export settings as rebake.py, so orientation and anchors are unchanged.

--cards is for trees whose leaves are flat alpha cards (island_tree_02): a collapse decimation melts cards away
and keeps the branches, so the far tree stood bare. Instead whole cards of the material whose name contains
<material part> are kept at random (fraction <keep>, fixed seed) and each kept card is grown by <grow> about its
centre to keep the crown's cover; only the rest of the mesh is decimated to fit <triangles>. Material order (and
so the submesh order the game's JSON slots follow) is kept.
"""
import random
import sys

import bmesh
import bpy

a = sys.argv[sys.argv.index("--") + 1:]
src, dst, target = a[0], a[1], int(a[2])
cards = None
if "--cards" in a:
    i = a.index("--cards")
    cards = (a[i + 1], float(a[i + 2]), float(a[i + 3]))


def tri_count(o):
    return sum(len(p.vertices) - 2 for p in o.data.polygons)


def thin_cards(o, part, keep, grow):
    """Keeps a random share of the leaf cards whole (connected islands of the card material), grown about
    their centres. Returns the triangles left in cards."""
    leaf = {i for i, m in enumerate(o.data.materials) if m is not None and part in m.name}
    bm = bmesh.new()
    bm.from_mesh(o.data)
    faces = [f for f in bm.faces if f.material_index in leaf]
    seen, islands = set(), []
    for f in faces:
        if f.index in seen:
            continue
        stack, isl = [f], []
        seen.add(f.index)
        while stack:
            g = stack.pop()
            isl.append(g)
            for v in g.verts:
                for h in v.link_faces:
                    if h.material_index in leaf and h.index not in seen:
                        seen.add(h.index)
                        stack.append(h)
        islands.append(isl)
    rng = random.Random(7)
    doomed, kept = [], 0
    for isl in islands:
        if rng.random() < keep:
            vs = {v for f in isl for v in f.verts}
            c = sum((v.co for v in vs), vs.__iter__().__next__().co * 0) / len(vs)
            for v in vs:
                v.co = c + (v.co - c) * grow
            kept += sum(len(f.verts) - 2 for f in isl)
        else:
            doomed.extend(isl)
    bmesh.ops.delete(bm, geom=doomed, context="FACES_ONLY")
    loose = [v for v in bm.verts if not v.link_faces]
    bmesh.ops.delete(bm, geom=loose, context="VERTS")
    bm.to_mesh(o.data)
    bm.free()
    print("[lod] cards", len(islands), "kept", kept, "tris")
    return kept


bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src)
objs = list(bpy.context.scene.objects)
for o in objs:
    if o.type != "MESH":
        continue
    tris = tri_count(o)
    if cards:
        names = [m.name if m else None for m in o.data.materials]
        # One object per material: cards thinned whole, the rest decimated each to its share of what's left.
        bpy.ops.object.select_all(action="DESELECT")
        o.select_set(True)
        bpy.context.view_layer.objects.active = o
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.mesh.separate(type="MATERIAL")
        bpy.ops.object.mode_set(mode="OBJECT")
        parts = [x for x in bpy.context.scene.objects if x.type == "MESH" and (x is o or x not in objs)]
        def used(x):
            ms = {x.data.materials[p.material_index].name for p in x.data.polygons if x.data.materials[p.material_index]}
            return any(cards[0] in n for n in ms)
        leafy = [x for x in parts if used(x)]
        solid = [x for x in parts if not used(x)]
        in_cards = sum(thin_cards(x, *cards) for x in leafy)
        rest = sum(tri_count(x) for x in solid)
        budget = max(300 * len(solid), target - in_cards)
        for x in solid:
            t = tri_count(x)
            want = max(300, int(t * budget / max(1, rest)))
            if t > want:
                bpy.ops.object.select_all(action="DESELECT")
                x.select_set(True)
                bpy.context.view_layer.objects.active = x
                m = x.modifiers.new("lod", "DECIMATE")
                m.decimate_type = "COLLAPSE"
                m.ratio = want / t
                m.use_collapse_triangulate = True
                bpy.ops.object.modifier_apply(modifier=m.name)
        bpy.ops.object.select_all(action="DESELECT")
        for x in parts:
            x.select_set(True)
        bpy.context.view_layer.objects.active = o
        bpy.ops.object.join()
        # Joining can reorder or duplicate slots: put them back as they were, by name.
        cur = [mm.name if mm else None for mm in o.data.materials]
        lookup = {n: bpy.data.materials.get(n) for n in names if n}
        remap = [names.index(n) if n in names else 0 for n in cur]
        idx = [p.material_index for p in o.data.polygons]
        o.data.materials.clear()
        for n in names:
            o.data.materials.append(lookup.get(n))
        for p, k in zip(o.data.polygons, idx):
            p.material_index = remap[k]
        stem = dst.replace("\\", "/").split("/")[-1].rsplit(".", 1)[0]
        o.name = o.data.name = stem
    elif tris > target:
        m = o.modifiers.new("lod", "DECIMATE")
        m.decimate_type = "COLLAPSE"
        m.ratio = target / tris
        m.use_collapse_triangulate = True
        bpy.context.view_layer.objects.active = o
        bpy.ops.object.modifier_apply(modifier=m.name)
    print("[lod]", o.name, tris, "->", tri_count(o))
bpy.ops.object.select_all(action="DESELECT")
for o in bpy.context.scene.objects:
    o.select_set(True)
bpy.ops.export_scene.fbx(filepath=dst, use_selection=True, apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS",
                         axis_forward="Y", axis_up="Z", object_types={"MESH", "EMPTY"}, mesh_smooth_type="OFF",
                         add_leaf_bones=False, path_mode="STRIP", embed_textures=False)
