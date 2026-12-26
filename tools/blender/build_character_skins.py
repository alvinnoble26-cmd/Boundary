"""Build Entropy Zero's three articulated, fully three-dimensional capsule skins.

Blender --background --factory-startup --python build_character_skins.py
Use -- followed by one or more skin IDs to rebuild a subset. Each FBX has one
UV atlas, a front and up reference, and separate rigid parts at animation pivots.
The editable .blend files and Cycles proof renders stay outside of the game.
"""
import os
import sys
import random
from math import sin, cos, sqrt, asin, pi, exp, copysign
from pathlib import Path

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

sys.dont_write_bytecode = True
sys.path.insert(0,str(Path(__file__).resolve().parent))
from character_pigments import write_atlas, SIZE, PAD

ROOT = Path(__file__).resolve().parents[2]
FOLDER = ROOT/'Assets/Game/Resources/CharacterSkins'
STUDIO = Path(os.environ.get('ENTROPY_STUDIO',Path.home()/'EntropyZero-SkinStudio'))
FOLDER.mkdir(exist_ok=True,parents=True)
STUDIO.mkdir(exist_ok=True,parents=True)
ATLAS = FOLDER/'CapsulePigments.png'
if not ATLAS.exists() or os.environ.get('ENTROPY_REPAINT'):
    write_atlas(ATLAS)

TAU = 2*pi
HALF = pi*.5
SIGNS = (-1, 1)
R = .536
PARTS = []
rng = random.Random(22)


def clamp(t):
    return max(0,min(t,1))


def pt(x,y,z):
    # Author coordinates in front elevation, with positive depth towards viewer.
    return Vector((x,-z,y))


def flat(v):
    return v.x,v.z,-v.y


def radius(y):
    return sqrt(max(.000001,R**2-max(0,abs(y)-(1-R))**2))


def body(a,y,offset=0):
    r=radius(y)+offset
    return (sin(a)*r, y, cos(a)*r)


def zface(x,y):
    return sqrt(max(.0001,radius(y)**2-x*x))


def name(label,s):
    return label+('L' if s<0 else 'R')


def interp(keys,t):
    for (ax,ay),(bx,by) in zip(keys,keys[1:]):
        if t<=bx:
            return ay+(by-ay)*clamp((t-ax)/(bx-ax))
    return keys[-1][1]


def cubic(a,b,c,d,t):
    return (Vector(a)*(1-t)**3+Vector(b)*3*t*(1-t)**2+
            Vector(c)*3*t*t*(1-t)+Vector(d)*t**3)


class Part:
    def __init__(self, label, pivot=(0,0,0)):
        self.label=label
        self.pivot=pt(*pivot)
        self.vertices=[]
        self.uvs=[]
        self.faces=[]
        self.pigments=[]
        PARTS.append(self)

    def grid(self,tile,nx,ny,point,reverse=False):
        offset=len(self.vertices)
        for j in range(ny+1):
            for i in range(nx+1):
                u,v=i/nx,j/ny
                data=point(u,v)
                self.vertices.append(pt(*data[:3])-self.pivot)
                if len(data)>3:
                    u,v=data[3:]
                w=(SIZE-2*PAD)/SIZE
                self.uvs.append(((tile%4+PAD/SIZE+w*clamp(u))*.25,
                                 (tile//4+PAD/SIZE+w*clamp(v))*.25))
                if i*j:
                    k=offset+j*(nx+1)+i
                    face=(k-nx-2,k-nx-1,k,k-1)
                    self.faces.append(face[::-1] if reverse else face)
                    self.pigments.append(tile)

    def globe(self,tile,center,scale,n=18,m=10,tilt=0):
        def globe_point(u,v):
            a,b=TAU*(u-.5),pi*(v-.5)
            x,y,z=scale[0]*sin(a)*cos(b),scale[1]*sin(b),scale[2]*cos(a)*cos(b)
            return (center[0]+x*cos(tilt)-y*sin(tilt),center[1]+y*cos(tilt)+x*sin(tilt),
                    center[2]+z)
        self.grid(tile,n,m,globe_point)

    def tube(self,tile,path,width,n=20,sides=5):
        def edge(u,v):
            p=Vector(path(v))
            tangent=(Vector(path(min(1,v+.0005)))-Vector(path(max(0,v-.0005)))).normalized()
            k=Vector((0,0,1)) if abs(tangent[2])<.98 else Vector((0,1,0))
            a=tangent.cross(k).normalized()
            b=a.cross(tangent)
            r=width(v) if callable(width) else width
            return tuple(p+(a*sin(TAU*u)+b*cos(TAU*u))*r)
        self.grid(tile,sides,n,edge,True)

    def capsule(self,style):
        def shell(u,v):
            y=sin((v-.5)*pi)
            return (*body((u-.5)*TAU,y),u,y*.5+.5)
        self.grid(style,52,30,shell)

    def build(self):
        mesh=bpy.data.meshes.new(self.label)
        mesh.from_pydata(self.vertices,[],self.faces)
        layer=mesh.uv_layers.new(name='Pigments')
        for loop in mesh.loops:
            layer.data[loop.index].uv=self.uvs[loop.vertex_index]
        for poly in mesh.polygons:
            poly.use_smooth=True
        mesh.update()
        ob=bpy.data.objects.new(self.label,mesh)
        bpy.context.collection.objects.link(ob)
        ob.location=self.pivot
        self.obj=ob


def burponaut():
    fish=Part('Puffer')
    fish.capsule(0)
    # Raised, black glass visor with a rolled perimeter wrapping past the temples.
    def glass(u,v):
        a=(2*u-1)*1.44
        top=.75-.035*a*a
        bottom=.28-.055*a*a
        flatten=clamp((abs(a)-1.10)/.34)
        rounded=.16*(1-sqrt(max(0,1-flatten**2)))
        y=bottom+rounded+v*(top-bottom-rounded*2)
        depth=.009+.024*max(0,sin(pi*v)*sin(pi*u))**.39
        return (*body(a,y,depth),u,v)
    fish.grid(3,36,10,glass)
    for s in SIGNS:
        c=(s*.079,.527,.567)
        Part(name('Eye',s),c).globe(6,c,(.041,.043,.019),16,8)
        c=(s*.231,.224,.474)
        Part(name('Cheek',s),c).globe(2,c,(.204,.207,.183),24,14,s*.16)
        # Tapered, scalloped fins cast a bellows silhouette with twelve radial folds.
        fin=Part(name('Fin',s),(s*.461,.085,-.008))
        def fans(u,v):
            a=(v-.5)*1.32
            r=.064+.367*u
            lobe=(1-cos(v*12*pi))*.5
            x=s*(.439+r*cos(a)+u*(.028*lobe-.023))
            y=.082+r*sin(a)+.018*sin(pi*u)
            z=-.024+.067*sin(pi*u)+(.036+.009*u)*lobe
            return x,y,z,u,v
        fin.grid(1,8,36,fans,s<0)
        fin.tube(1,lambda t:fans(1,t)[:3],.009,36,5)
    c=(0,.256,.548)
    mouth=Part('Mouth',c)
    mouth.globe(8,(0,.256,.571),(.043,.064,.020),18,9)
    def lip(u,v):
        a,b=TAU*u,TAU*v
        return (.053+.018*cos(b))*cos(a),.256+(.072+.02*cos(b))*sin(a),.577+.019*sin(b)
    mouth.grid(1,22,8,lip)
    # Pearly cones sit normal to the hemisphere and extend around the back.
    for a,b,h in [(0,1.49,.123),(-1.43,.97,.135),(1.43,.97,.137),
                  (-1.65,.58,.11),(1.65,.56,.103),(-2.62,1.07,.12),(2.57,1.07,.112),
                  (3.08,.60,.102),(-2.3,.36,.103),(2.3,.36,.105)]:
        axis=Vector((sin(a)*cos(b),sin(b),cos(a)*cos(b)))
        base=axis*(R-.009)+Vector((0,1-R,0))
        right=Vector((cos(a),0,-sin(a)))
        up=axis.cross(right)
        def spike(u,v):
            r=h*(.05+.52*(1-v)**.74+.14*sin(pi*sqrt(v)))
            if v==1:r=.00025
            return tuple(base+axis*h*v+(right*sin(TAU*u)+up*cos(TAU*u))*r)
        fish.grid(5,12,6,spike)
    # Golden curved recess backed by stellar plasma. A translucent shell covers
    # a separately animated, solid sun, two elliptical orbits and their sparks.
    def window(u,v,cover=False):
        a=TAU*u
        x,y=.44*v*cos(a),-.434+.467*v*sin(a)
        z=zface(x,y)+.008+(.247 if cover else .029)*(1-v*v)
        return x,y,z,.5+v*.5*cos(a),.5+v*.5*sin(a)
    fish.grid(4,44,9,window,True)
    fish.tube(11,lambda t:window(t,1)[:3],.0095,48,6)
    Part('Lens').grid(3,40,9,lambda u,v:window(u,v,True),True)
    sun=(0,-.434,.562)
    core=Part('Sun',sun)
    core.globe(15,sun,(.173,.173,.173),26,15)
    for tilt in (.45,-.71):
        def orbit(t):
            a=t*TAU
            x,y=.351*cos(a),.086*sin(a)
            return (x*cos(tilt)-y*sin(tilt),-.434+y*cos(tilt)+x*sin(tilt),
                    .503+.20*sin(a)-.099*cos(a)**2)
        fish.tube(15,orbit,lambda t:.0035+.003*sin(TAU*t+tilt),48,4)
    for i in range(17):
        a,d=rng.uniform(-pi,pi),rng.uniform(.204,.362)
        x,y=d*cos(a),-.434+d*sin(a)
        size=rng.uniform(.004,.012)
        fish.globe(15,(x,y,zface(x,y)+.059),(size,size,size),6,4)
    for i,c in enumerate([(.23,1.235,-.012),(.10,1.075,.102)]):
        r=(.098,.047)[i]
        Part('Bubble'+str(i),c).globe(3,c,(r,r,r),16,10)

def patch(part, tile, lo, hi, lower, upper, offset, *, nx=28, ny=5,
          skew=0, edge=.0, rag=0):
    # Continuous angular wrapping instead of a paper decal on the front.
    def point(u,v):
        a=lo+(hi-lo)*u
        y0,y1=interp(lower,a),interp(upper,a)
        y=y0+(y1-y0)*v
        y+=rag*(.53*sin(127*u)+.23*sin(251*u)+.33*sin(u*27))*(1-sin(v*pi))
        lift=offset+edge*(1-sin(v*pi))**2
        x,yy,z=body(a,y,lift)
        return x,yy,z,a/TAU+.5,.5+y*.5+skew*a
    part.grid(tile,nx,ny,point)
    if edge:
        # Creased edges catch light on the face and cast a thin contact line.
        for j in (0,1):
            def fold(u,v):
                x,y,z,uv,vv=point(u,j)
                k=1-v*.042
                return x*k,y+.002*v,z*k,uv,vv
            part.grid(tile,nx,1,fold,j==0)


def flipshred():
    paper=Part('Notebook')
    paper.capsule(7)
    patch(paper,7,-1.8,2.78,[(-1.8,-.52),(-.44,.025),(.32,-.45),(.57,-.808),
        (1.31,-.575),(2.78,-.71)],[(-1.8,.09),(.54,.21),(2.78,-.39)],
        .009,nx=42,skew=.058,edge=.016)
    patch(paper,7,-2.4,2.76,[(-2.4,-.16),(-.61,-.322),(.71,.107),(1.49,-.03),(2.76,-.14)],
        [(-2.4,.37),(-.28,.39),(1.83,.46),(2.76,.17)],.025,nx=48,ny=7,skew=-.005,edge=.019)
    patch(paper,7,-2.97,1.38,[(-2.97,.21),(-1.61,.543),(-.65,.411),(.99,.647),(1.38,.48)],
        [(-2.97,.6),(-1.8,.61),(-.41,.987),(1.38,.68)],.014,nx=42,ny=8,skew=-.02,edge=.021)
    patch(paper,7,-.90,2.96,[(-.90,.956),(.29,.615),(.99,.562),(2.96,.38)],
        [(-.90,.963),(.44,.968),(2.96,.74)],.027,nx=36,ny=8,skew=.081,edge=.014)
    # Rough angled black brush band, distressed with individual brush hair tips.
    ink=Part('InkMask',(0,.41,0))
    patch(ink,8,-1.61,1.58,[(-1.61,.100),(-.44,.226),(.91,.358),(1.58,.369)],
        [(-1.61,.362),(-.34,.465),(.8,.583),(1.58,.583)],.052,nx=76,rag=.009)
    for i in range(20):
        a=rng.uniform(-1.63,-.31) if i%2 else rng.uniform(.10,1.10)
        y=.339+.099*sin(a)+rng.choice((-.124,.125))+rng.uniform(-.011,.028)
        length=rng.uniform(.142,.71)
        ink.tube(8,lambda t:body(a+length*t,y+.077*length*t,.054),lambda t:.004*(1-t)+.0003,9,3)
    for sign in SIGNS:
        def glare(u,v):
            x=sign*(.078+.303*u)
            y=(.329+.036*sign)+(.108+.062*sign)*u
            bottom=.071*sin(u*pi)**.8*(.73+u*.59)
            return x,y-(1-v)*bottom,sqrt(.598**2-x*x)+.004
        ink.grid(14,12,2,glare,sign<0)
    # Layered scarlet tear across the brow.
    for i in range(2):
        patch(paper,9,-.52+i*.15,1.30,[(-.52,.706-i*.083),(.14,.783-i*.047),(.85,.841-i*.062),(1.3,.753-i*.066)],
            [(-.52,.714-i*.067),(.33,.870-i*.07),(1,.924-i*.08),(1.3,.787-i*.053)],
            .053+i*.003,nx=38,ny=5,rag=.014)
    scarf=Part('Scarf',(.28,.206,-.216))
    # Two free ribbon tails. UV.x is also the flutter mask in CapsuleSurface.
    for index in (0,1):
        top=[(.31,.245,-.192),(.672,.07,-.261),(.871,.74,-.391),(1.19,.237,-.398)]
        low=[(.34,.127,-.208),(.524,-.086,-.289),(1.13,-.078,-.313),(1.114,-.459,-.403)]
        def tail(u,v):
            base=cubic(*(top if not index else low),u)
            width=.225*(.77+.32*sin(pi*u))*(1-u**6*.92)
            x,y,z=base
            y+=width*(v-.5)+(.008*sin(u*122)+.007*sin(u*79))*(1-sin(pi*v))
            x+=u**3*(.038*sin(v*23)+.053*sin(v*8))*(1-u**8)
            return x,y,z+.042*sin(3.1*u+10*v)*(.3+u*.68),u,v
        scarf.grid(9,36,7,tail)
        for end in (0,1):
            scarf.tube(14,lambda t:tail(t,end)[:3],.0026,40,3)
    # Rough ink crescent and torn leaves follow the sketch's hand-drawn rhythm.
    brush=Part('InkArc')
    for i in range(5):
        start=1.12+i*.075;end=3.73+.06*(i%3)
        def hair(u,v):
            a=start+(end-start)*u
            r=.999+.019*i+.012*sin(4*a)+.003*sin(72*a)
            r+=v*(.032 if i==0 else .004)*sin(u*pi)**.5
            return .87*r*cos(a),.11+.98*r*sin(a),-.406
        brush.grid(8,48,1,hair,True)
    for i,c in enumerate([(-.765,-.618,.089),(.797,.911,-.074)]):
        leaf=Part('Scrap'+str(i),c)
        def sheet(u,v):
            x,y,z=c
            return x+.291*(u-.5)-.061*(v-.5),y+.142*(v-.5)+(.202 if i else -.283)*(u-.5)+.037*sin(u*TAU),z+.082*cos(u*pi),.12+.091*u,.42+.109*v
        leaf.grid(7,12,3,sheet)


def wing_panel(part,s,top):
    if top:
        path=[(.344,.03),(.44,.563),(.93,.852),(1.27,.816),
              (1.41,.805),(1.234,.639),(1.192,.407),
              (1.136,.141),(1.162,-.137),(.93,-.278),
              (.78,-.41),(.542,-.17),(.344,.03)]
        origin=(.795,.195)
    else:
        path=[(.36,-.070),(.55,-.107),(.83,-.189),(.964,-.424),
              (1.034,-.561),(.861,-.812),(.59,-.924),
              (.523,-.925),(.441,-.54),(.421,-.346),
              (.38,-.204),(.38,-.142),(.36,-.070)]
        origin=(.649,-.432)
    def fan(u,v):
        t=min(u*4,3.999999)
        j=int(t)*3
        edge=cubic(*path[j:j+4],t-int(t))
        x,y=Vector(origin).lerp(edge,v)
        z=-.247-.157*(x-.34)+.19*max(0,1-v*v)*.29-.051*(not top)
        return x*s,y,z,(x-.31)/1.04,(y+.92)/1.86
    part.grid(12,48,7,fan,s<0)
    part.tube(11,lambda t:fan(t,1)[:3],lambda t:.006+.0026*sin(16*t),56,5)
    if top:
        # Incandescent, raised iris trims add real parallax at grazing angles.
        part.tube(15,lambda t:(s*(.815+.147*cos(TAU*t)),.155+.147*sin(TAU*t),
                               -.252-.157*.147*cos(TAU*t)),.004,36,5)


def antenna(s):
    part=Part(name('Antenna',s),(s*.101,.929,0))
    def quill(t):
        return cubic((s*.101,.922,.000),(s*.127,1.145,-.021),
                     (s*.408,1.303,-.028),(s*.511,1.464,-.084),t)
    part.tube(11,quill,lambda t:.0135-.009*t,14,6)
    for i in range(9):
        p=.13+i*.084
        for d in SIGNS:
            start=quill(p)
            end=quill(p+.171)+Vector((s*d*.075,-d*.057,.004))*sin(pi*p)**.7
            def plume(u,v):
                a=Vector((s*d*.055,-d*.043,.027))*sin(pi*u)**.71
                b=start.lerp(end,u)+a*(v-.42)+Vector((-.015*s*d,.016*d,.0))*sin(u*pi)
                return *b,u,.21+.63*v
            part.grid(11,6,3,plume,s*d<0)


def solmolt():
    armor=Part('Carapace')
    armor.capsule(10)
    # Lobes create a folded, armored cocoon in the dormant phase.
    patch(armor,10,-2.891,2.842,[(-2.891,-.54),(-1,-.33),(0,-.795),(.96,-.32),(2.842,-.50)],
        [(-2.891,.44),(-.22,.41),(.39,.604),(2.842,.32)],.009,nx=56,ny=10,skew=.032,edge=.009)
    for s in SIGNS:
        def plate(u,v):
            a=s*(u*2.36+.029)
            y0=interp([(0,.067),(.44,-.119),(.84,-.221),(1.73,-.423),(2.36,-.458)],abs(a))
            y=y0+v*(.52-y0)
            return (*body(a,y,.025+.018*(1-v)**5),.5+a/TAU,.51+y*.5-.025*s)
        armor.grid(10,21,7,plate,s<0)
        armor.tube(11,lambda t:plate(t,0)[:3],.004,24,4)
    # Uneven ridge down its front; a luminous split divides the shell.
    crest=[(-.987,.03),(-.74,-.070),(-.596,-.019),(-.327,-.059),
           (-.102,-.317),(.027,-.057),(.157,.118),(.247,.064),(.444,.31)]
    def fracture(t):
        y=-.965+1.339*t
        return body(interp(crest,y),y,.021+.029*clamp((y+.14)*17))
    armor.tube(15,fracture,lambda t:.004+.009*sin(pi*clamp(t*1.09))**6,52,6)
    # Visor and blade-shaped eyes.
    patch(armor,3,-1.63,1.63,[(-1.63,.277),(-.233,.353),(.677,.385),(1.63,.348)],
        [(-1.63,.49),(-.71,.582),(.813,.605),(1.63,.574)],.033,nx=40,ny=5,edge=.003)
    for s in SIGNS:
        def eye(u,v):
            x=s*(.071+u*.268)
            y=.441+.089*u+.013*s
            return x,y-(1-v)*.047*sin(pi*u)**.81,sqrt((radius(y)+.046)**2-x*x),u,.77
        armor.grid(15,15,2,eye,s<0)
        # Two halves of the chest star.
        def glint(u,v):
            x=.056*(1-abs(v*2-1))**2*u*s
            y=-.303+.211*v
            return x,y,zface(x,y)+.036
        armor.grid(15,2,12,glint,s<0)
        wing=Part(name('Wing',s),(s*.36,.028,-.241))
        wing_panel(wing,s,False)
        wing_panel(wing,s,True)
        antenna(s)


def bake_contacts():
    # Integrate a cosine-weighted hemisphere at each vertex of the main shell.
    # Vertex alpha avoids any dependence on imported colour-space conversions.
    geometry=[]
    faces=[]
    for part in PARTS:
        if part.label in ('Lens','Bubble0','Bubble1','Scrap0','Scrap1'): continue
        offset=len(geometry)
        geometry.extend(p+part.pivot for p in part.vertices)
        faces.extend(tuple(i+offset for i in f) for f in part.faces)
    tree=BVHTree.FromPolygons(geometry,faces)
    rays=[]
    for i in range(32):
        r=sqrt((i+.5)/32)
        rays.append(Vector((cos(2.39996*i)*r,sin(2.39996*i)*r,sqrt(1-r*r))))
    for part in PARTS:
        mesh=part.obj.data
        channel=mesh.color_attributes.new(name='Contact',type='BYTE_COLOR',domain='CORNER')
        values=[1.0]*len(mesh.vertices)
        if part.label in ('Notebook','Carapace','Puffer','CheekL','CheekR'):
            for i,vert in enumerate(mesh.vertices):
                p=vert.co+part.pivot
                n=vert.normal.normalized()
                if n.length<.8: continue
                if n.dot(p)<0: n=-n
                q=n.to_track_quat('Z','Y')
                origin=p+n*.0025
                lighting=0.
                for ray in rays:
                    hit=tree.ray_cast(origin,q@ray,.128)[3]
                    if hit is not None: lighting+=1-hit/.128
                values[i]=max(.29,1-1.05*lighting/len(rays))
        for loop in mesh.loops:
            channel.data[loop.index].color_srgb=(1 if part.label=='Scarf' else 0,1,1,values[loop.vertex_index])


def proof_materials():
    image=bpy.data.images.load(str(ATLAS))
    image.pack()
    names=('Tangerine','Coral','Apricot','Black glass','Plasma','Ivory','Aquamarine','Parchment',
           'Ink','Scarlet','Nebula','Brushed Gold','Peacock','Deep','Bone','Solar')
    materials=[]
    for index,label in enumerate(names):
        mat=bpy.data.materials.new(label)
        mat.use_nodes=True
        nodes=mat.node_tree.nodes
        links=mat.node_tree.links
        surface=nodes.get('Principled BSDF')
        tex=nodes.new('ShaderNodeTexImage')
        tex.image=image
        tex.location=(-520,300)
        links.new(tex.outputs['Color'],surface.inputs['Base Color'])
        surface.inputs['Metallic'].default_value={3:.58,10:.69,11:.72,12:.47}.get(index,.01)
        surface.inputs['Roughness'].default_value={3:.19,0:.27,2:.33,10:.30,11:.30,12:.35,7:.82}.get(index,.47)
        intensity={4:.59,6:2.51,10:.26,11:.63,12:.47,14:.27,15:3.1}.get(index,.052)
        surface.inputs['Emission Strength'].default_value=intensity
        links.new(tex.outputs['Color'],surface.inputs['Emission Color'])
        materials.append(mat)
    glass=bpy.data.materials.new('Stellar glass')
    glass.use_nodes=True
    nodes=glass.node_tree.nodes
    surface=nodes.get('Principled BSDF')
    transparent=nodes.new('ShaderNodeBsdfTransparent')
    surface.inputs['Base Color'].default_value=(.90,.96,1,1)
    surface.inputs['Metallic'].default_value=.96
    surface.inputs['Roughness'].default_value=.10
    mix=nodes.new('ShaderNodeMixShader')
    fresnel=nodes.new('ShaderNodeFresnel')
    fresnel.inputs['IOR'].default_value=1.65
    links=glass.node_tree.links
    links.new(fresnel.outputs[0],mix.inputs[0])
    links.new(transparent.outputs[0],mix.inputs[1])
    links.new(surface.outputs[0],mix.inputs[2])
    links.new(mix.outputs[0],nodes.get('Material Output').inputs['Surface'])
    for p in PARTS:
        mesh=p.obj.data
        if p.label.startswith(('Lens','Bubble')):
            mesh.materials.append(glass)
            continue
        indices=sorted(set(p.pigments))
        for index in indices: mesh.materials.append(materials[index])
        for poly,material in zip(mesh.polygons,p.pigments):
            poly.material_index=indices.index(material)


def render_set(label):
    scene=bpy.context.scene
    scene.render.engine='CYCLES'
    scene.cycles.samples=int(os.environ.get('ENTROPY_SAMPLES','8'))
    scene.cycles.use_denoising=True
    scene.cycles.max_bounces=3
    scene.render.resolution_x=scene.render.resolution_y=int(os.environ.get('ENTROPY_PIXELS','768'))
    scene.render.resolution_percentage=100
    scene.render.filepath=str(STUDIO/(label+'.png'))
    scene.render.image_settings.file_format='PNG'
    scene.view_settings.view_transform='AgX'
    scene.view_settings.look='AgX - Medium High Contrast'
    scene.world=bpy.data.worlds.new('Night')
    scene.world.color=(.016,.022,.047)
    def pose(ob,p,at):
        ob.location=pt(*p)
        ob.rotation_euler=(pt(*at)-ob.location).to_track_quat('-Z','Y').to_euler()
    focus=(0,.15,0)
    camdata=bpy.data.cameras.new('Model camera')
    camdata.type='ORTHO'
    camdata.ortho_scale=3.02 if label=='solmolt' else 2.73
    camera=bpy.data.objects.new(camdata.name,camdata)
    bpy.context.collection.objects.link(camera)
    pose(camera,(-1.57 if label=='burponaut' else -.56,.47,7),focus)
    scene.camera=camera
    for pos,energy,size,color in [
        ((-2.12,3.37,2.18),207,2.1,(1,.86,.73)),
        ((2,1.38,2.18),95,2,(.76,.83,1)),
        ((-1.03,1.95,-1.56),400,1.20,(1,.66,.35) if label!='solmolt' else (.65,.49,1)),
        ((1.81,.85,-1.67),276,1.49,(.21,.81,1)),
        ((-.6,-2.2,1.45),25,.99,(1,.43,.19))]:
        light=bpy.data.lights.new('Softbox',type='AREA')
        light.energy=energy
        light.color=color
        light.shape='DISK'
        light.size=size
        ob=bpy.data.objects.new(light.name,light)
        bpy.context.collection.objects.link(ob)
        pose(ob,pos,focus)
    scene.render.use_file_extension=True
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(STUDIO/(label+'.blend')),compress=True)
    if not os.environ.get('ENTROPY_SKIP_RENDER'):
        bpy.ops.render.render(write_still=True)


def build(fn):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    label=fn.__name__
    PARTS.clear()
    rng.seed(22)
    fn()
    for part in PARTS:
        part.build()
    for key,pos in [('UpAxis',(0,1,0)),('ForwardAxis',(0,0,1))]:
        node=bpy.data.objects.new(key,None)
        node.empty_display_size=.01
        node.location=pt(*pos)
        bpy.context.collection.objects.link(node)
    bake_contacts()
    tris=sum(len(p.faces)*2 for p in PARTS)
    print('CHARACTER',label,'TRIS',tris,'PARTS',len(PARTS),flush=True)
    assert tris<19000
    bpy.ops.export_scene.fbx(filepath=str(FOLDER/(label+'.fbx')), object_types={'MESH','EMPTY'},colors_type='SRGB',
        axis_forward='-Z',axis_up='Y',apply_unit_scale=True,use_triangles=True,
        mesh_smooth_type='FACE',bake_anim=False,add_leaf_bones=False)
    proof_materials()
    render_set(label)


targets=sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
for shape in [burponaut,flipshred,solmolt]:
    if not targets or shape.__name__ in targets: build(shape)
