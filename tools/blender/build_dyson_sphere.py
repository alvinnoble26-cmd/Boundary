"""Build the Coliseum Dyson Lotus. Run with blender --background --python."""
from math import cos, pi, sin
from pathlib import Path

import bpy
from mathutils import Euler, Vector

ROOT = Path(__file__).resolve().parents[2]
OUTPUT = ROOT / "Assets/Game/Models/DysonSphere/AlienDysonLotus.fbx"
bpy.ops.wm.read_factory_settings(use_empty=True)

NAMES = ("ObsidianArmor", "BrushedGoldTrim", "SolarCore", "OrbitalViolet")
COLORS = ((.024, .035, .063), (.76, .39, .12), (1, .46, .08), (.52, .10, 1))
MATERIALS = []
for name, color in zip(NAMES, COLORS):
    material = bpy.data.materials.new(name)
    material.diffuse_color = (*color, 1)
    MATERIALS.append(material)


class Surface:
    def __init__(self):
        self.vertices, self.faces, self.slots = [], [], []

    def ring(self, points):
        start = len(self.vertices)
        self.vertices.extend(points)
        return list(range(start, len(self.vertices)))

    def face(self, indices, slot):
        self.faces.append(indices)
        self.slots.append(slot)

    def bridge(self, inner, outer, slot):
        for i in range(len(inner)):
            j = (i + 1) % len(inner)
            self.face((inner[i], inner[j], outer[j], outer[i]), slot)

    def lathe(self, profile, axis=None, segments=64):
        basis = axis or Euler((0, 0, 0)).to_matrix()
        last = None
        for radius, z, slot in profile:
            ring = self.ring(tuple(basis @ Vector((radius*cos(i*2*pi/segments),
                radius*sin(i*2*pi/segments), z))) for i in range(segments))
            if last is not None:
                self.bridge(last, ring, slot)
            last = ring

    def make(self, name):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(self.vertices, [], self.faces)
        mesh.update()
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        used = sorted(set(self.slots))
        for slot in used:
            mesh.materials.append(MATERIALS[slot])
        for polygon, slot in zip(mesh.polygons, self.slots):
            polygon.material_index = used.index(slot)
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.select_all(action='DESELECT')
        obj.select_set(True)
        bpy.ops.object.mode_set(mode='EDIT')
        bpy.ops.mesh.select_all(action='SELECT')
        bpy.ops.mesh.normals_make_consistent(inside=False)
        bpy.ops.uv.smart_project(island_margin=.018)
        bpy.ops.object.mode_set(mode='OBJECT')
        # Preserve the broad planar facets and weight the narrow rim faces.
        normals = obj.modifiers.new("Area-weighted bevel normals", 'WEIGHTED_NORMAL')
        normals.keep_sharp = True
        bpy.ops.object.modifier_apply(modifier=normals.name)
        return obj


def petals(name, phase, scale, back):
    surface = Surface()
    outline = [(0,1.33),(-.55,1.57),(-.96,2.26),(-1.03,2.91),(-.71,3.56),
               (0,4.55),(.71,3.56),(1.03,2.91),(.96,2.26),(.55,1.57)]
    for i in range(4):
        angle = phase + i*pi/2
        edges = []
        for sign in (-1, 1):
            rings = []
            for width, radial, depth in ((1,.99,.19),(.91,.99,.31),(.81,.98,.36),(.61,.95,.53)):
                rings.append(surface.ring(
                    ((x*width*cos(angle)+r*radial*sin(angle))*scale,
                     sign*(depth + .15*(r-1.33)) + back,
                     (-x*width*sin(angle)+r*radial*cos(angle))*scale)
                    for x,r in outline))
            for j, slot in enumerate((0,1,0)):
                surface.bridge(rings[j], rings[j+1], slot)
            edges.append(rings[0])
            ridge = surface.ring([(2.73*scale*sin(angle), sign*.91+back, 2.73*scale*cos(angle))])[0]
            for j in range(len(outline)):
                surface.face((rings[-1][j],rings[-1][(j+1)%len(outline)],ridge),0)
        surface.bridge(edges[0], edges[1], 0)
    surface.make(name)


petals("Lotus_Petals_Primary", 0, 1, 0)
petals("Lotus_Petals_Secondary", pi/4, .91, .19)

iris = Surface()
iris.lathe([(1.10,-.52,1),(1.13,-.66,1),(1.26,-.73,1),(1.43,-.73,0),
            (1.49,-.55,1),(1.49,.55,0),(1.43,.73,1),(1.26,.73,0),
            (1.13,.66,1),(1.10,.52,1),(1.10,-.52,0)],
           Euler((pi/2,0,0)).to_matrix(), 48)
iris.make("Core_Aperture_Ring")


def sphere(name, radius, slot, longitude, latitude):
    surface = Surface()
    last = None
    for lat in range(1, latitude):
        angle = pi * lat / latitude
        ring = surface.ring((radius*sin(angle)*cos(i*2*pi/longitude),
                             radius*sin(angle)*sin(i*2*pi/longitude), radius*cos(angle))
                            for i in range(longitude))
        if last is None:
            north = surface.ring([(0,0,radius)])[0]
            for i in range(longitude):
                surface.face((north,ring[i],ring[(i+1)%longitude]),slot)
        else:
            surface.bridge(last,ring,slot)
        last = ring
    south = surface.ring([(0,0,-radius)])[0]
    for i in range(longitude):
        surface.face((last[i],south,last[(i+1)%longitude]),slot)
    surface.make(name)


sphere("Solar_Core_Inner", .66, 2, 24, 12)
sphere("Solar_Core_Corona", .99, 2, 24, 12)

for index, name in enumerate(("Gyro_Ring_Equatorial", "Gyro_Ring_DiagA", "Gyro_Ring_DiagB")):
    gyro = Surface()
    radius = 4.12 + .14 * index
    gyro.lathe([(radius-.034,-.023,3),(radius-.034,.023,3),(radius+.034,.023,3),
                (radius+.034,-.023,3),(radius-.034,-.023,3)])
    for j in range(8):
        angle = j*pi/4
        point = (radius*cos(angle),radius*sin(angle),0)
        x,y,z = point
        nodes = gyro.ring([(x+.10,y,z),(x,y+.10,z),(x-.10,y,z),(x,y-.10,z),
                           (x,y,z+.10),(x,y,z-.10)])
        for i in range(4):
            gyro.face((nodes[i],nodes[(i+1)%4],nodes[4]),1)
            gyro.face((nodes[(i+1)%4],nodes[i],nodes[5]),1)
    ring = gyro.make(name)
    if index:
        ring.rotation_euler = Euler((58*pi/180, 0, (42 if index == 1 else -42)*pi/180))

pedestal = Surface()
pedestal.lathe([(.45,-5.16,1),(2.8,-5.16,0),(3.60,-5.04,0),(3.88,-4.93,1),
                (3.95,-4.76,0),(3.80,-4.66,1),(3.22,-4.66,0),(3.18,-4.62,3),
                (2.88,-4.62,0),(2.85,-4.58,1),(.48,-4.58,0),(.45,-5.16,0)])
pedestal.make("Base_Emitter_Pedestal")

triangles = sum(len(face.vertices)-2 for obj in bpy.context.scene.objects
                if obj.type == 'MESH' for face in obj.data.polygons)
assert triangles <= 8000, triangles
OUTPUT.parent.mkdir(parents=True, exist_ok=True)
bpy.ops.export_scene.fbx(filepath=str(OUTPUT), object_types={'MESH'}, axis_forward='-Z',
                         axis_up='Y', apply_unit_scale=True, use_triangles=True,
                         mesh_smooth_type='FACE', bake_anim=False, add_leaf_bones=False)
print(f"DYSON_TRIANGLES={triangles}")
