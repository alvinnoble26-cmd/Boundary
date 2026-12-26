"""Stage the three editable .blends from build_character_skins.py in one studio.
All objects, effects and typography are photographed in-camera with Cycles.
"""
import math
import os
from pathlib import Path
import random

import bpy
from mathutils import Vector, Euler

OUT=Path(os.environ.get('ENTROPY_STUDIO',Path.home()/'EntropyZero-SkinStudio'))
bpy.ops.wm.read_factory_settings(use_empty=True)
scene=bpy.context.scene
scene.world=bpy.data.worlds.new('Midnight')
scene.world.use_nodes=True
scene.world.node_tree.nodes.get('Background').inputs['Color'].default_value=(.014,.019,.035,1)
scene.render.engine='CYCLES'
scene.cycles.samples=int(os.environ.get('LINEUP_SAMPLES','28'))
scene.cycles.use_denoising=True
scene.cycles.max_bounces=4
scene.render.resolution_x=int(os.environ.get('LINEUP_WIDTH','2048'))
scene.render.resolution_y=scene.render.resolution_x*9//16
scene.render.resolution_percentage=100
scene.render.filepath=str(OUT/'Entropy-Zero-Blender-Lineup.png')
scene.render.image_settings.file_format='PNG'
scene.render.image_settings.color_mode='RGB'
scene.view_settings.view_transform='AgX'
scene.view_settings.look='AgX - Medium High Contrast'
scene.view_settings.exposure=-.21
scene.render.film_transparent=False
rng=random.Random(8881)


def add(name,data=None):
    ob=bpy.data.objects.new(name,data)
    bpy.context.collection.objects.link(ob)
    return ob


def emit(name,color):
    mat=bpy.data.materials.new(name)
    mat.use_nodes=True
    tree=mat.node_tree
    node=tree.nodes.new('ShaderNodeEmission')
    node.inputs[0].default_value=(*color,1)
    tree.links.new(node.outputs[0],tree.nodes.get('Material Output').inputs[0])
    return mat,node


def light(label,location,power,color,width,aim,height=None):
    lamp=bpy.data.lights.new(label,type='AREA')
    lamp.energy=power
    lamp.size=width
    lamp.color=color
    lamp.shape='DISK'
    if label=='Pool': lamp.specular_factor=0
    if height:
        lamp.shape='RECTANGLE'
        lamp.size_y=height
    ob=add(label,lamp)
    if label=='Pool': ob.visible_glossy=False
    ob.location=location
    ob.rotation_euler=(Vector(aim)-ob.location).to_track_quat('-Z','Y').to_euler()


def actor(label,x,z,yaw,roll,scale):
    rig=add(label.capitalize())
    rig.location=(x,0,z)
    rig.rotation_euler=Euler((0,roll,yaw),'XYZ')
    rig.scale=scale
    with bpy.data.libraries.load(str(OUT/(label+'.blend')),link=False) as (source,target):
        target.objects=[n for n in source.objects if n not in ('UpAxis','ForwardAxis','Model camera') and 'Softbox' not in n]
    seen=set()
    for obj in target.objects:
        if not obj or obj.type!='MESH': continue
        bpy.context.collection.objects.link(obj)
        obj.parent=rig
        if obj.name.startswith('Wing'):
            obj.scale.x=1.11
        if obj.name.startswith('Bubble'):
            obj.location.x+=.27
        if obj.name=='Scarf':
            obj.rotation_euler.z=.09
        for material in obj.data.materials:
            if material.name in seen: continue
            seen.add(material.name)
            p=material.node_tree.nodes.get('Principled BSDF')
            if material.name.startswith('Solar'):
                p.inputs['Emission Strength'].default_value=4.45
                # Warm up the core to compensate for high-exposure desaturation.
                tint=material.node_tree.nodes.new('ShaderNodeVectorMath')
                tint.operation='MULTIPLY'
                tint.inputs[1].default_value=(1,.88,.112)
                original=p.inputs['Emission Color'].links[0].from_socket
                material.node_tree.links.new(original,tint.inputs[0])
                material.node_tree.links.new(tint.outputs[0],p.inputs['Emission Color'])
                p.inputs['Metallic'].default_value=.74
            if material.name.startswith('Stellar glass'):
                material.node_tree.nodes.get('Fresnel').inputs['IOR'].default_value=1.33
            if material.name.startswith('Plasma'):
                p.inputs['Emission Strength'].default_value=.6
                p.inputs['Metallic'].default_value=.56
            if material.name.startswith('Peacock'):
                p.inputs['Roughness'].default_value=.48
            if material.name.startswith('Brushed Gold'):
                p.inputs['Emission Strength'].default_value=.38
            if material.name.startswith('Nebula'):
                p.inputs['Roughness'].default_value=.39
    return rig


actor('burponaut',-2.23,.078,.35,-.165,(1,.98,.95))
actor('flipshred',-.413,.061,-.064,-.048,(.936,1,.97))
actor('solmolt',1.91,.04,-.075,.007,(.877,.96,.943))

# Long lens stage, kept in real 3D so the rim illumination and contact pools
# change with every model. All units match the live player capsule.
width=6.68
lens=add('Lineup',bpy.data.cameras.new('Lineup'))
lens.data.type='ORTHO'
lens.data.ortho_scale=width
lens.location=(0,-12,1.16)
lens.rotation_euler=(-lens.location).to_track_quat('-Z','Y').to_euler()
scene.camera=lens
lens.data.clip_end=150

# Backlit curtains painted with per-vertex lamp falloff and shafts of light.
columns=192
rows=88
verts=[]
faces=[]
colors=[]
for j in range(rows+1):
    z=-1.14+j*3.25/rows
    for i in range(columns+1):
        x=-3.51+i*7.02/columns
        verts.append((x,1.8,z))
        base=Vector((.004,.005,.012))
        for center,slope,tone in [(-2.45,-.43,(.67,.188,.027)),(-.071,.38,(.17,.27,.43)),(2.13,.49,(.045,.36,.32))]:
            beam=x-center-z*slope
            falloff=max(0,(z+.84)*.409)
            widthAt=.69-.205*z
            halo=.18*math.exp(-1.4*beam*beam)
            stripe=.091*math.sin(beam*37+math.sin(beam*9))+.048*math.sin(131*beam)
            shaft=(.30+.52*stripe)*math.exp(-(beam/widthAt)**2)
            base+=Vector(tone)*(halo*.20+falloff**3*(shaft+halo))
        colors.append((*base,1))
        if i and j:
            k=j*(columns+1)+i
            faces.append((k-columns-2,k-columns-1,k,k-1))
mesh=bpy.data.meshes.new('Gelled shafts')
mesh.from_pydata(verts,[],faces)
att=mesh.color_attributes.new(name='Light',type='FLOAT_COLOR',domain='POINT')
att.data.foreach_set('color',[value for color in colors for value in color])
cloth=add('Back cloth',mesh)
mat,bg=emit('Gels',(1,1,1))
paints=mat.node_tree.nodes.new('ShaderNodeVertexColor')
paints.layer_name='Light'
mat.node_tree.links.new(paints.outputs[0],bg.inputs[0])
mesh.materials.append(mat)

# Textured polished charcoal floor with fine panel seams.
floor=bpy.data.materials.new('Black basalt')
floor.use_nodes=True
tree=floor.node_tree
p=tree.nodes.get('Principled BSDF')
p.inputs['Base Color'].default_value=(.024,.026,.034,1)
p.inputs['Roughness'].default_value=.49
p.inputs['Metallic'].default_value=.28
noise=tree.nodes.new('ShaderNodeTexNoise')
noise.inputs['Scale'].default_value=27
noise.inputs['Detail'].default_value=4
bump=tree.nodes.new('ShaderNodeBump')
bump.inputs['Strength'].default_value=.48
bump.inputs['Distance'].default_value=.073
tree.links.new(noise.outputs['Fac'],bump.inputs['Height'])
tree.links.new(bump.outputs[0],p.inputs['Normal'])
# A dark foreground brings the labels out of the stage reflection.
position=tree.nodes.new('ShaderNodeNewGeometry')
xyz=tree.nodes.new('ShaderNodeSeparateXYZ')
tree.links.new(position.outputs['Position'],xyz.inputs[0])
fade=tree.nodes.new('ShaderNodeMapRange')
fade.inputs['From Min'].default_value=-3.7
fade.inputs['From Max'].default_value=-.03
fade.inputs['To Min'].default_value=.036
fade.inputs['To Max'].default_value=.61
tree.links.new(xyz.outputs[1],fade.inputs['Value'])
mix=tree.nodes.new('ShaderNodeMixShader')
dark=tree.nodes.new('ShaderNodeEmission')
dark.inputs[0].default_value=(.003,.003,.009,1)
tree.links.new(fade.outputs['Result'],mix.inputs[0])
tree.links.new(dark.outputs[0],mix.inputs[1])
tree.links.new(p.outputs[0],mix.inputs[2])
tree.links.new(mix.outputs[0],tree.nodes.get('Material Output').inputs[0])
for y in range(7):
    for x in range(5):
        bpy.ops.mesh.primitive_cube_add(location=(1.8*(x-2)+.35*(y%2),.85-1.8*y,-1.165))
        tile=bpy.context.object
        tile.name='Stage'
        tile.dimensions=(1.797,1.797,.08)
        bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
        tile.data.materials.append(floor)
        bevel=tile.modifiers.new('Bevel','BEVEL')
        bevel.width=.003
        bevel.segments=2

light('Key',(-2.2,-3.1,4.6),295,(1,.88,.78),3.1,(0,0,.23))
light('Camera fill',(1.78,-4.6,1.7),92,(.80,.87,1),3,(0,0,.31))
light('Gold rim',(-3.47,.96,1.6),175,(1,.52,.12),.56,(-2.08,0,.08),2.3)
light('Paper rim',(-.04,1.45,2.02),215,(.69,.82,1),.72,(-.45,0,.34),1.65)
light('Wing rim',(3.18,.86,1.57),107,(.01,.86,1),.64,(1.86,0,.17),2.4)
light('Feather rim',(1.01,.71,1.53),99,(.68,.64,1),.64,(1.96,0,.51))
light('Citrine',(-2.12,-1.13,-.52),7,(1,.42,.012),.46,(-2.20,0,-.3))
for x,tone,energy in [(-2.23,(1,.31,.041),26),(-.4,(.88,.47,.41),14),(1.91,(.06,.93,.78),21)]:
    light('Pool',(x,.11,-.902),energy,tone,.64,(x,0,-1.125))
for x,color in [(-2.4,(3.91,.97,.09)),(-.33,(.43,.72,1.41)),(2.05,(2.76,.82,.17))]:
    mat,_=emit('Glimmers',color)
    for i in range(76):
        pos=(x+rng.uniform(-.96,.96),rng.uniform(.36,1.2),rng.uniform(-1,1.64))
        r=.0012+.0065*rng.random()**3
        bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=1,radius=r,location=pos)
        bpy.context.object.data.materials.append(mat)

font=Path('/System/Library/Fonts/Supplemental/Arial Bold.ttf')
textMat,_=emit('Letterpress',(2.25,2.32,2.57))
for x,title in [(-2.23,'BURPONAUT'),(-.39,'FLIPSHRED'),(1.905,'SOLMOLT')]:
    curve=bpy.data.curves.new(title,'FONT')
    if font.exists(): curve.font=bpy.data.fonts.load(str(font))
    curve.body=title
    curve.size=.177
    curve.space_character=1.59
    curve.align_x='CENTER'
    curve.align_y='CENTER'
    curve.materials.append(textMat)
    label=add(title,curve)
    label.parent=lens
    label.location=(x,-1.545,-1)
    label.visible_glossy=label.visible_diffuse=label.visible_shadow=False

tree=bpy.data.node_groups.new('Subtle lens diffusion','CompositorNodeTree')
tree.interface.new_socket(name='Image',in_out='OUTPUT',socket_type='NodeSocketColor')
layers=tree.nodes.new('CompositorNodeRLayers')
bloom=tree.nodes.new('CompositorNodeGlare')
bloom.inputs['Type'].default_value='Fog Glow'
bloom.inputs['Strength'].default_value=.54
bloom.inputs['Threshold'].default_value=1.58
bloom.inputs['Size'].default_value=.235
output=tree.nodes.new('NodeGroupOutput')
tree.links.new(layers.outputs['Image'],bloom.inputs['Image'])
tree.links.new(bloom.outputs['Image'],output.inputs[0])
scene.compositing_node_group=tree
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'Entropy-Zero-Lineup.blend'),compress=True)
bpy.ops.render.render(write_still=True)
