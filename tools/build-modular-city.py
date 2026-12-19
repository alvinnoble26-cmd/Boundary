"""Run with Blender --background --factory-startup --python tools/build-modular-city.py."""
import math
from pathlib import Path
from random import Random

import bpy
import bmesh
from mathutils import Vector

OUT = Path(__file__).resolve().parents[1] / "Assets/Art/ModularCity"
OUT.mkdir(parents=True, exist_ok=True)
bpy.ops.object.select_all(action="SELECT")
bpy.ops.object.delete()

# One four-swatch atlas. Quarter-width UV islands reserve a gutter on every face.
colors = [(0.28, 0.35, 0.49), (0.12, 0.57, 0.72), (0.79, 0.64, 0.36), (0.42, 0.79, 0.91)]
atlas = bpy.data.images.new("CityAtlas", width=64, height=16)
atlas.pixels[:] = [channel for y in range(16) for x in range(64)
                   for channel in (*colors[x // 16], 1)]
atlas.filepath_raw = str(OUT / "CityAtlas.png")
atlas.file_format = "PNG"
atlas.save()
material = bpy.data.materials.new("CityAtlas")
material.use_nodes = True
tex = material.node_tree.nodes.new("ShaderNodeTexImage")
tex.image = atlas
material.node_tree.links.new(tex.outputs["Color"],
                             material.node_tree.nodes.get("Principled BSDF").inputs["Base Color"])


def make_piece(name, dims, curved, swatch, seeds, index):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1)
    for v in bm.verts:
        v.co = Vector([a * b for a, b in zip(v.co, dims)])
    if seeds:
        for other in seeds:
            direction = other - seeds[index]
            if direction.length < 1e-6:
                continue
            cut = bmesh.ops.bisect_plane(
                bm, geom=list(bm.verts) + list(bm.edges) + list(bm.faces),
                plane_co=(other + seeds[index]) / 2, plane_no=direction.normalized(),
                dist=1e-6, clear_outer=True)
            edges = [e for e in cut["geom_cut"] if isinstance(e, bmesh.types.BMEdge)
                     and e.is_valid and e.is_boundary]
            if edges:
                bmesh.ops.holes_fill(bm, edges=edges)
    # Piecewise linear ring sections preserve coincident intact and cut surfaces.
    if curved:
        for x in (-1, 0, 1):
            bmesh.ops.bisect_plane(bm, geom=list(bm.verts) + list(bm.edges) + list(bm.faces),
                                   plane_co=(x, 0, 0), plane_no=(1, 0, 0), dist=1e-6)
        for v in bm.verts:
            x = v.co.x
            left = math.floor(x)
            sag = lambda t: 12 * (1 - math.cos(t / 12))
            v.co.y += sag(left) + (x - left) * (sag(left + 1) - sag(left))
    assert bm.faces and all(e.is_manifold for e in bm.edges), name
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    volume = bm.calc_volume()
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    mesh.materials.append(material)
    uv = mesh.uv_layers.new(name="CityAtlas")
    for poly in mesh.polygons:
        axes = sorted(range(3), key=lambda a: abs(poly.normal[a]))[:2]
        for i in poly.loop_indices:
            p = mesh.vertices[mesh.loops[i].vertex_index].co
            u, v = [min(1, max(0, p[a] / dims[a] + 0.5)) for a in axes]
            uv.data[i].uv = ((swatch + 0.1 + 0.8 * u) / 4, 0.1 + 0.8 * v)
    bevel = obj.modifiers.new("Edge bevel", "BEVEL")
    bevel.width = 0.012
    bevel.segments = 1
    obj.select_set(True)
    return volume


kit = [
    ("FloorSlab", (4, 4, 0.36), 0), ("AtriumGlass", (4, 0.18, 3), 3),
    ("WallPanel", (4, 0.45, 3), 0), ("Pillar", (0.9, 0.9, 4), 1),
    ("RingBridge", (4, 2.6, 0.42), 0), ("TrimLedge", (4, 0.75, 0.35), 2),
]
for tile, (name, dims, swatch) in enumerate(kit):
    rng = Random(419 + tile)
    order = sorted(range(3), key=lambda a: dims[a], reverse=True)
    seeds = []
    for i in range(8):
        fractions = [0.0] * 3
        fractions[order[0]] = ((i % 4 + 0.5) / 4 - 0.5)
        fractions[order[1]] = ((i // 4 + 0.5) / 2 - 0.5)
        seeds.append(Vector([(f + rng.uniform(-0.04, 0.04)) * d for f, d in zip(fractions, dims)]))
    for mode, count in (("Intact", 1), ("Fractured", 8)):
        total = sum(make_piece(f"{name}_{i:02}", dims, name == "RingBridge", swatch,
                               seeds if count > 1 else [], i) for i in range(count))
        assert math.isclose(total, math.prod(dims), rel_tol=1e-4), (name, total)
        bpy.ops.export_scene.fbx(filepath=str(OUT / f"{name}_{mode}.fbx"),
                                 use_selection=True, object_types={"MESH"}, bake_anim=False,
                                 axis_forward="-Z", axis_up="Y", apply_scale_options="FBX_SCALE_UNITS",
                                 bake_space_transform=True, path_mode="RELATIVE")
        bpy.ops.object.delete()
