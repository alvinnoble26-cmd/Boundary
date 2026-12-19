"""Blender background asset build. Coordinates are metres, bow is local -Y."""
import math
import struct
import zlib
from pathlib import Path

import bpy
import bmesh
import numpy as np
from mathutils import Vector

OUT = Path(__file__).resolve().parents[1] / "Assets/Models/Environment/VoidFlagship"
OUT.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
# Atlas bands: basalt armor, edge facets, brushed gold, plasma, interior ribs.
PALETTE = [(13, 15, 20), (38, 43, 55), (212, 175, 55), (157, 0, 255), (58, 45, 68)]
meshes = []
core_tris = 0
module_budget = 0


def png(name, pixels):
    def block(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data))
    data = b"".join(b"\0" + row.tobytes() for row in pixels[::-1])
    header = struct.pack(">IIBBBBB", 2048, 2048, 8, 6, 0, 0, 0)
    (OUT / (name + ".png")).write_bytes(b"\x89PNG\r\n\x1a\n" + block(b"IHDR", header)
                                         + block(b"IDAT", zlib.compress(data, 9)) + block(b"IEND", b""))


def bake():
    y, x = np.indices((2048, 2048))
    band = np.minimum(y * 5 // 2048, 4)
    # Staggered engraved armor plates, inset fasteners and anisotropic brush marks.
    xx = (x + 29 * (y // 48 % 2)) % 84
    yy = y % 48
    gap = (xx < 2) | (yy < 2)
    rivet = ((xx - 6)**2 + (yy - 6)**2 < 5)
    brush = np.sin(y * 2.1 + np.sin(x / 39)) * .025
    grain = 1 + brush + .06 * np.sin(x // 84 * 17 + y // 48 * 9) - .33 * gap + .18 * rivet
    image = np.full((2048, 2048, 4), 255, np.uint8)
    image[:, :, :3] = np.clip(np.array(PALETTE)[band] * grain[:, :, None], 0, 255)
    png("Albedo", image)
    image[:, :, :3] = 0
    image[:, :, 0] = np.choose(band, [217, 217, 242, 32, 200])
    image[:, :, 3] = np.clip(np.choose(band, [184, 184, 199, 210, 140]) + brush * 120 - gap * 40, 0, 255)
    png("MetallicSmoothness", image)
    gy, gx = np.gradient(-.45 * gap + .13 * rivet + brush * .18)
    image[:, :, 0] = 127.5 - gx * 110
    image[:, :, 1] = 127.5 - gy * 110
    image[:, :, 2:] = 255
    png("Normal", image)
    hot = (.5 + .5 * np.sin(x / 9 + 2 * np.sin(y / 11))) ** 6
    for channel, low, high in [(0, 157, 213), (1, 0, 128), (2, 255, 255)]:
        image[:, :, channel] = np.where(band == 3, low + (high-low)*hot, 0)
    png("Emission", image)


class Hull:
    def __init__(self):
        self.verts, self.faces, self.colors = [], [], []

    def sweep(self, section, steps, colors, start=0, end=1, cap=1, close_start=True, close_end=True):
        base = len(self.verts)
        for i in range(steps + 1):
            self.verts.extend(section(start + (end-start)*i/steps))
        n = len(colors)
        for i in range(steps):
            for j, color in enumerate(colors):
                a = base + i*n + j
                b = base + i*n + (j+1) % n
                self.faces.append((a, b, b+n, a+n))
                self.colors.append(color)
        for i, close in ((0, close_start), (steps, close_end)):
            if not close or cap is None:
                continue
            self.faces.append(tuple(base + i*n+j for j in range(n)))
            self.colors.append(cap)

    def finish(self, name):
        mesh = bpy.data.meshes.new(name)
        center = sum((Vector(v) for v in self.verts), Vector()) / len(self.verts)
        mesh.from_pydata([Vector(v)-center for v in self.verts], [], self.faces)
        for face, color in zip(mesh.polygons, self.colors):
            face.material_index = color
        # Consistent outward normals on mirrored hulls and all capped chunks.
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=.00001)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.to_mesh(mesh)
        bm.free()
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        obj.location = center
        meshes.append(mesh)
        return sum(len(p.vertices)-2 for p in mesh.polygons)


# Bevel, fascia, gold piping and a narrow energy slit are actual geometry.
profile = [(-.72, 1), (.72, 1), (.96, .62), (1, .46), (1, .29), (.94, .18),
           (.90, -.10), (.98, -.19), (.95, -.42), (.46, -1), (-.46, -1),
           (-.95, -.42), (-.98, -.19), (-.90, -.10), (-.94, .18), (-1, .29),
           (-1, .46), (-.96, .62)]
skin = [0, 1, 0, 2, 1, 0, 3, 0, 1, 0, 1, 0, 3, 0, 1, 2, 0, 1]


def sections(stations):
    """Linearly loft authored x,y,z,radius,height stations."""
    def ring(t):
        p = min(t, 1) * (len(stations)-1)
        i = min(int(p), len(stations)-2)
        x, y, z, w, h = (a + (b-a)*(p-i) for a, b in zip(stations[i], stations[i+1]))
        return [(x + u*w, y, z + v*h) for u, v in profile]
    return ring


def core(name, stations, colors=skin):
    global core_tris
    hull = Hull()
    hull.sweep(sections(stations), len(stations)-1, colors)
    core_tris += hull.finish("Core_Indestructible_" + name)


def module(name, ring, colors=skin):
    """Five transverse cuts. Lip bevels and inset emissive ribs open with damage."""
    global module_budget
    counts = []
    for tier in range(3):
        hull = Hull()
        gap = [.002, .006, .016][tier]
        for i in range(5):
            a, b = i/5 + gap, (i+1)/5 - gap
            # Chamfer both cut lips, exposing narrow inset structural ribs.
            def plated(t):
                verts = [Vector(v) for v in ring(t)]
                pivot = sum(verts, Vector()) / len(verts)
                bevel = min(1, (t-a)/.008, (b-t)/.008)
                return [pivot + (v-pivot)*(.91+.09*max(0,bevel)) for v in verts]
            hull.sweep(plated, 1, colors, a, a+.008, 4, close_end=False)
            hull.sweep(ring, 2, colors, a+.008, b-.008, None)
            hull.sweep(plated, 1, colors, b-.008, b, 4, close_start=False)
            if i < 4:
                def rib(t):
                    verts = [Vector(v) for v in ring(t)]
                    pivot = sum(verts, Vector()) / len(verts)
                    return [pivot + (v-pivot)*.89 for v in verts]
                hull.sweep(rib, 1, [3 if tier else 4]*len(colors), b, b+2*gap)
        counts.append(hull.finish(f"Destructible_{name}_T{tier}"))
    debris_count = 0
    for i in range(5):
        hull = Hull()
        hull.sweep(ring, 3, colors, i/5+.0015, (i+1)/5-.0015, 4)
        debris_count += hull.finish(f"Destructible_{name}_Debris_{i}")
    module_budget += max(*counts, debris_count)


core("Keel", [(0,-56,-.4,.9,.55),(0,-37,0,5.4,1.6),(0,-13,0,10.8,3.1),
              (0,4,0,12,3.8),(0,30,.1,8.8,2.8),(0,47,0,4.3,1.5)])
core("FlightDeck", [(0,-44,1.1,1.1,.5),(0,-24,2.3,5.5,.8),(0,-8,3,8,1),
                    (0,10,3.7,9.5,1),(0,36,2.4,5,.6),(0,45,1.5,2,.4)])
core("Citadel", [(0,-5,5.1,2,.7),(0,0,5.4,6,1.4),(0,9,5.4,5.4,1.4),(0,15,4.5,2.6,.7)])
core("BridgeCrown", [(0,-1,6.8,2,.5),(0,2,7.1,4.4,.8),(0,9,7,3.7,.8),(0,12,6.6,2,.4)])
core("Tether", [(0,-12,-2,2,1),(0,-5,-3.5,6,2),(0,5,-3.5,6,2),(0,12,-2,2,1)])
# A faceted plasma lens sits beneath the lip of an octagonal, gold-lined socket.
reactor = Hull()
def lens_section(t):
    rings = [(0.01, 4.90), (.42, 4.83), (.86, 4.5), (1,4.12), (1.12,4.96),
             (1.18,5.08), (1.29,4.96), (1.42,4.35), (1.47,4.10)]
    q = t*(len(rings)-1)
    j = min(int(q),len(rings)-2)
    radius, height = [a+(b-a)*(q-j) for a,b in zip(rings[j],rings[j+1])]
    return [(math.cos(k*math.tau/12)*radius*3.2, -10.2+math.sin(k*math.tau/12)*radius*4.5,
             height) for k in range(12)]
for j, color in enumerate([3,3,3,4,2,1,0,1]):
    reactor.sweep(lens_section,1,[color]*12,j/8,(j+1)/8,None)
core_tris += reactor.finish("Core_Indestructible_Reactor")
for sign, side in ((-1, "Port"), (1, "Starboard")):
    def mirror(stations):
        return [(x*sign,y,z,w,h) for x,y,z,w,h in stations]
    core(side+"ReactorRail", mirror([(1.1,-31,2.7,.4,.35),(3.7,-14,4.3,1,.7),
                                     (5.4,-7,5.1,1.7,1),(4.3,6,5.2,1.3,.85)]))
    # Four swept vanes per flank, growing out of the central cruciform shoulder.
    for i in range(4):
        module(side+str(i+1), sections(mirror([
            (3.5+3*i,-30+5.8*i,1-i*.45,.6,.5),
            (7+4.4*i,-13+3*i,1.5-i*.45,3.2-i*.4,1.45),
            (8+5*i,4+2.1*i,1.9-i*.45,4.2-i*.44,2),
            (6.8+5*i,22-i*1.6,1.1-i*.45,3.5-i*.5,1.45),
            (4.3+5*i,42-5*i,.8-i*.45,1.1,.72)])))
    module(side+"Prow", sections(mirror([(1.2,-57,0,.72,.7),(2,-45,.9,1.2,1.1),
            (3,-32,1.6,1.7,1.3),(4.3,-20,2.1,1.65,1.1),(4.8,-14,2.7,.8,.7)])))
    module(side+"Spire", sections(mirror([(2.5,3,7.4,.65,.5),(2.8,5.5,8.7,1.1,2.2),
                                           (3,9.5,11,.45,1.8),(3.2,12.5,14,.12,.16)])))
    for i in range(3):
        # Stepped ventral buttresses converge on the underslung tether in the front view.
        core(side+"VentralRib"+str(i), mirror([
            (3.1,-15+i*9,-3.9,.6,.65),(6+i,-12+i*9,-3.1,1.1,.9),
            (9+i*2,-8+i*9,-1.8,1.5,.65),(13+i*2,-7+i*9,-1.1,.48,.3)]),
            [0,2,1,2,0,1,3,0,1,2,1,0,3,0,1,2,0,1])
        core(side+"Vent"+str(i), mirror([(5.2+i,12+i,4.3-i*.4,.24,.2),
             (4.1+i,24+i,3.4-i*.4,.38,.3),(3+i,32+i,2.9-i*.4,.13,.15)]), [3,1,0,2]+[0]*14)

# A broad chamfered frame with a recessed plasma channel on its inner circumference.
frame = [(-.7,1),(.7,1),(1,.75),(1,.57),(.84,.45),(.84,-.45),(1,-.57),
         (1,-.75),(.7,-1),(-.7,-1),(-1,-.65),(-1,.65)]
ring_colors = [0,2,0,1,3,1,0,2,0,2,0,2]
for index, (label,radius,offset,slope) in enumerate([
        ("ForeOrbit",18,-22,.18),("AftOrbit",20,24,-.19),
        ("UpperContainment",21,-9,0),("LowerContainment",15,-16,0)]):
    for segment in range(3):
        def arc(t):
            a = math.radians(segment*120 + 2 + 116*t + 15*index)
            verts = []
            for u,v in frame:
                r = radius - u * (.95 if index<2 else .74)
                w = v * (1.35 if index<2 else .66)
                if index < 2:
                    verts.append((r*math.cos(a), offset+w+slope*r*math.sin(a), r*math.sin(a)))
                else:
                    verts.append((r*math.cos(a), r*math.sin(a), offset+w))
            return verts
        module(label+str(segment+1), arc, ring_colors)


def pack_uvs():
    # Atlas UVs use disjoint, padded convex islands grouped by finish.
    counts = [0]*5
    for mesh in meshes:
        for p in mesh.polygons:
            counts[p.material_index] += 1
    grids = [math.ceil(math.sqrt(n*5)) for n in counts]
    cursor = [0]*5
    for mesh in meshes:
        uv = mesh.uv_layers.new(name="Atlas")
        light = mesh.uv_layers.new(name="Lightmap")
        light_grid = math.ceil(math.sqrt(len(mesh.polygons)))
        for p in mesh.polygons:
            c = p.material_index
            index = cursor[c]
            cursor[c] += 1
            g = grids[c]
            rows = math.ceil(counts[c]/g)
            for j, loop in enumerate(p.loop_indices):
                angle = (j+.5)*2*math.pi/len(p.loop_indices)
                u,v = .5+.39*math.cos(angle), .5+.39*math.sin(angle)
                uv.data[loop].uv = ((index%g+u)/g, (c+(index//g+v)/rows)/5)
                light.data[loop].uv = ((p.index%light_grid+u)/light_grid,(p.index//light_grid+v)/light_grid)
            p.material_index = 0
        mesh.uv_layers.active_index = 0


pack_uvs()
bake()
assert core_tris + module_budget < 32000, (core_tris, module_budget)
bpy.ops.export_scene.fbx(filepath=str(OUT/"VoidFlagship.fbx"), object_types={'MESH'},
                         bake_anim=False, axis_forward='-Z', axis_up='Y', apply_unit_scale=True,
                         use_triangles=True, use_mesh_modifiers=False)
print(f"Exported {len(meshes)} meshes. Worst concurrent flagship triangles: {core_tris+module_budget}")
