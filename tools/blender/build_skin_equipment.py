"""Rebuild cosmetic receivers and first person gauntlets in Blender background mode.
Coordinates are authored as (right, up, forward), in metres for the receivers.
Vertex RGB is albedo, alpha below .6 is the Solar Receiver shader's light channel.
"""
import math
from pathlib import Path

import bpy
from mathutils import Vector, Quaternion

OUT = Path(__file__).resolve().parents[2] / 'Assets/Game/Resources/Boundary/SolarBlaster'
STUDIO = Path.home() / 'EntropyZero-SkinStudio/Equipment'
STUDIO.mkdir(exist_ok=True, parents=True)
TAU = 2 * math.pi
ORANGE, TANGERINE, CORAL = 'ffac21', 'fb700f', 'e7351c'
CREAM, IVORY, BONE = 'ffe6ae', 'fff6df', 'c9bfa8'
RED, INK, RULE = 'e73133', '161829', '566089'
ONYX, VIOLET, TEAL, JADE = '16192f', '454173', '085966', '0eb593'
GOLD, SUN, ICE = 'f3af43', 'ffac24*', '31faff*'
DARK = '101127'


def coord(p):
    return Vector((p[0], -p[2], p[1]))


class Part:
    """One draw per rigid part. Warped rings, fans and seams stay in a single mesh."""
    def __init__(self):
        self.verts, self.faces, self.cols, self.soft = [], [], [], []

    def face(self, indices, color, soft=False):
        self.faces.append(indices)
        self.cols.append(color)
        self.soft.append(soft)

    def strip(self, sections, color, close=False, smooth=False):
        prev = first = None
        for section in sections:
            count = len(section)
            ring = list(range(len(self.verts), len(self.verts)+count))
            self.verts.extend(section)
            if first is None:
                first = ring
            if prev:
                for i in range(count):
                    j = (i+1) % count
                    self.face([prev[i],prev[j],ring[j],ring[i]],color,smooth)
            prev = ring
        if not close:
            self.face(first[::-1], color)
            self.face(prev, color)

    def ball(self, p, scale, color, rot=None, n=16):
        # Latitude caps never collapse to coincident vertices at an FBX pole.
        sections=[]
        for j in range(9):
            t=(j/8-.5)*math.pi*.99
            pts=[]
            for i in range(n):
                a=TAU*i/n
                v=Vector((scale[0]*math.cos(t)*math.cos(a),scale[1]*math.cos(t)*math.sin(a),scale[2]*math.sin(t)))
                pts.append(Vector(p)+(rot @ v if rot else v))
            sections.append(pts)
        self.strip(sections,color,smooth=True)

    def pipe(self, points, r, color, n=7):
        sections=[]
        for i,p in enumerate(points):
            z = (Vector(points[min(len(points)-1,i+1)])-Vector(points[max(i-1,0)])).normalized()
            x = z.cross(Vector((0,1,0)) if abs(z.y)<.9 else Vector((1,0,0))).normalized()
            y = z.cross(x)
            sections.append([Vector(p)+r*(x*math.cos(TAU*j/n)+y*math.sin(TAU*j/n)) for j in range(n)])
        self.strip(sections,color,smooth=True)

    def lathe(self, profile, color, origin=(0,0,0), n=28, smooth=True):
        # Profiles run rear to front. Optional third value is a y/x ratio.
        self.strip([[Vector(origin)+Vector((row[1]*math.cos(i*TAU/n),
             row[1]*(row[2] if len(row)>2 else 1)*math.sin(i*TAU/n), row[0]))
             for i in range(n)] for row in profile],color,smooth=smooth)

    def plate(self, pts, axis, color):
        # Thin closed shards are visible from either side after folding.
        self.strip([pts,[Vector(p)+Vector(axis) for p in pts]],color)

    def shell(self, sections, color):
        # Octagonal chamfers define an angular hard-surface rail.
        self.strip([[(x+w*a,y+h*b,z) for a,b in ((1,.63),(.69,1),(-.69,1),(-1,.63),
                      (-1,-.63),(-.69,-1),(.69,-1),(1,-.63))] for x,y,z,w,h in sections],color)

    def finish(self, name, pivot=(0,0,0)):
        m=bpy.data.meshes.new(name)
        m.from_pydata([coord(p)-coord(pivot) for p in self.verts],[],self.faces)
        assert not m.validate(), name
        m.update()
        obj=bpy.data.objects.new(name,m)
        bpy.context.collection.objects.link(obj)
        obj.location=coord(pivot)
        # Reorient closed islands (left and right mirrored faceted parts).
        import bmesh
        bm=bmesh.new()
        bm.from_mesh(m)
        bmesh.ops.recalc_face_normals(bm,faces=bm.faces[:])
        bm.to_mesh(m)
        bm.free()
        vs=m.color_attributes.new(name='Albedo',type='BYTE_COLOR',domain='CORNER')
        colors={}
        for poly,col,soft in zip(m.polygons,self.cols,self.soft):
            if col not in colors:
                colors[col]=(*[int(col[i:i+2],16)/255 for i in (0,2,4)],.18 if col.endswith('*') else 1)
            poly.use_smooth=soft
            for li in poly.loop_indices:
                vs.data[li].color_srgb=colors[col]
        obj.data.materials.append(bpy.data.materials['Solar finish'])
        return obj


def marker(name, p):
    obj=bpy.data.objects.new(name,None)
    bpy.context.collection.objects.link(obj)
    obj.location=coord(p)
    obj.empty_display_size=.06


def reset(receiver):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    mat=bpy.data.materials.new('Solar finish')
    mat.use_nodes=True
    nodes=mat.node_tree.nodes
    colors=nodes.new('ShaderNodeVertexColor')
    colors.layer_name='Albedo'
    mat.node_tree.links.new(colors.outputs[0],nodes.get('Principled BSDF').inputs['Base Color'])
    marker('ForwardAxis',(0,0,1))
    marker('UpAxis',(0,1,0))
    if receiver:
        marker('Cell',(0,.114,-.123))
        marker('Bore',(0,.04,.782))


def export(name):
    triangles=sum(len(p.vertices)-2 for o in bpy.context.scene.objects if o.type=='MESH' for p in o.data.polygons)
    print(name,triangles,'triangles')
    assert triangles<18000, name
    bpy.ops.wm.save_as_mainfile(filepath=str(STUDIO/(name+'.blend')),compress=True)
    bpy.ops.export_scene.fbx(filepath=str(OUT/(name+'.fbx')),object_types={'MESH','EMPTY'},
        axis_forward='-Z',axis_up='Y',use_triangles=True,colors_type='SRGB',
        apply_unit_scale=True,mesh_smooth_type='FACE',bake_anim=False,add_leaf_bones=False)


def chassis(skin):
    b=Part()
    base={'burponaut':'193249','flipshred':INK,'solmolt':ONYX}[skin]
    edge={'burponaut':TANGERINE,'flipshred':RED,'solmolt':GOLD}[skin]
    # Raised fork around the held gameplay sun, grip under the trigger.
    b.shell([(0,-.045,-.54,.083,.045),(0,-.082,-.42,.14,.098),
             (0,-.082,.19,.13,.092),(0,.016,.47,.095,.076),(0,.04,.64,.085,.073)],base)
    b.shell([(0,-.205,-.42,.067,.13),(0,-.213,-.36,.079,.174),
             (0,-.184,-.20,.075,.151),(0,-.13,-.156,.063,.069)],base)
    for i in range(3):
        b.pipe([(-.0755,-.332+.052*i,-.38),(-.079,-.294+.052*i,-.237)],.008,edge)
    for s in (-1,1):
        b.shell([(s*.105,.005,-.475,.04,.05),(s*.139,.05,-.355,.057,.12),
                 (s*.169,.023,-.139,.031,.091),(s*.154,.025,.15,.044,.098),
                 (s*.093,.038,.485,.041,.047)],base)
        b.pipe([(s*.133,.067,-.47),(s*.15,.166,-.355),(s*.177,.117,-.14),
                (s*.16,.126,.158),(s*.089,.084,.5)],.009,SUN)
    return b


def fish():
    b=chassis('burponaut')
    b.lathe([(.212,.077),(.307,.123),(.41,.127),(.53,.099),(.746,.094)],'254155',(0,.04,0))
    for z,r,c in ((.38,.143,ORANGE),(.52,.131,TANGERINE),(.62,.124,CREAM),(.697,.13,CORAL),(.735,.126,SUN),(.752,.135,ORANGE)):
        b.lathe([(z-.024,r-.022),(z-.017,r),(z+.008,r),(z+.017,r-.016)],c,(0,.04,0))
    b.lathe([(.764,.106),(.783,.095)],DARK,(0,.04,0))
    b.lathe([(.783,.063),(.786,.062)],ICE,(0,.04,0))
    b.ball((0,.014,-.435),(.16,.114,.11),ORANGE)
    b.ball((0,.048,-.517),(.101,.059,.052),'102637')
    for s in (-1,1):
        b.ball((s*.042,.057,-.565),(.014,.018,.009),ICE,n=10)
        b.ball((s*.149,.012,-.096),(.068,.091,.31),TANGERINE)
        b.ball((s*.151,.031,.114),(.067,.10,.26),ORANGE)
        b.ball((s*.143,.041,-.337),(.066,.119,.127),ORANGE)
        for i in range(4):
            b.ball((s*.207,.031,-.264+i*.116),(.014,.036,.028),CREAM if i%2==0 else 'ffc943',n=10)
        for i in range(3):
            z=.012+.108*i
            b.pipe([(s*.156,.110,z),(s*.164,.165,z-.038),(s*.164,.168,z-.038)],.017,CREAM,9)
        f=Part()
        pivot=Vector((s*.184,.038,.235))
        for i in range(6):
            length=.285-.006*(i-2.8)**2
            axis=Vector((s*(.025+.018*i),.042+i*.032,-length))
            f.ball(pivot+axis*.5,(.026,.026,axis.length*.55),
                   ['ec371b','f64c21','ff6528','ff8235','ff9e36','ffe1a0'][i],
                   Vector((0,0,1)).rotation_difference(axis.normalized()),12)
        f.finish('Port' if s<0 else 'Starboard',pivot)
    b.finish('Puffer pump')


def paper():
    b=chassis('flipshred')
    # Double folds, deckled margins and layered loose leaves.
    for s in (-1,1):
        x=s*.187
        for i in range(7):
            z=-.445+.143*i
            y=.101+.014*math.sin(2*i)
            c=IVORY if i%2==0 else 'ddd5c4'
            b.plate([(x,y,z),(x,y-.148,z+.03),(x,y-.157,z+.118),
                     (x,y+.026,z+.203)],(s*.012,0,0),c)
            b.plate([(s*.2,y+.024,z+.203),(s*.2,y-.087,z+.063),
                     (s*.22,y-.025,z+.019)],(s*.005,0,0),BONE)
            for j in range(1,3):
                b.pipe([(s*.206,y-j*.042,z+.04),(s*.206,y-j*.042,z+.119)],.0025,RULE,4)
        b.pipe([(x,.112,-.396),(x,.137,-.256),(x,.117,-.02),(x,.13,.285),(s*.158,.1,.64)],.01,RED)
        pivot=Vector((s*.193,.075,.262))
        f=Part()
        for i in range(5):
            a=Vector((s*(.20+.007*i),.09,-.12+.119*i))
            tip=a+Vector((s*(.068+.025*i),.155-i*.017,-.151))
            v=a+Vector((s*.026,.018,.195))
            fold=a+Vector((s*.054,.092,.054))
            f.plate([a,v,fold],(s*.007,0,0),'bcae9d')
            f.plate([a,fold,tip],(s*.006,0,0),IVORY if i!=2 else RED)
            f.plate([fold,v,tip],(s*.004,0,0),'e6d9bf' if i!=2 else '991627')
            f.pipe([tip,fold],.0026,INK,4)
        f.finish('Port' if s<0 else 'Starboard',pivot)
    b.shell([(0,.04,.34,.146,.09),(0,.04,.624,.135,.126),(0,.04,.76,.098,.102)],INK)
    for i,col in enumerate((RED,IVORY,INK,RED,IVORY)):
        z=.402+i*.078
        b.shell([(0,.04,z,.142-.006*i,.14),(0,.04,z+.057,.135-.007*i,.124)],col)
    b.lathe([(.765,.082),(.783,.085)],SUN,(0,.04,0),8,False)
    for i in range(4):
        b.shell([(0,.033,-.544+i*.029,.127,.067),(0,.052,-.518+i*.029,.14,.089)],
                [IVORY,RED,INK,IVORY][i])
    b.pipe([(-.126,.126,-.437),(-.083,.146,-.444),(-.039,.138,-.448)],.009,RED)
    b.finish('Margin cutter')


def moth():
    b=chassis('solmolt')
    b.lathe([(.192,.108),(.281,.134),(.654,.105),(.771,.081)],ONYX,(0,.04,0),10,False)
    for i in range(6):
        z=.252+i*.092
        b.lathe([(z-.009,.143-.006*i),(z,.151-.006*i),(z+.048,.137-.006*i)],
                [VIOLET,TEAL,ONYX][i%3],(0,.04,0),10,False)
        b.lathe([(z+.048,.136-.006*i),(z+.057,.139-.006*i)],SUN,(0,.04,0),10,False)
    for s in (-1,1):
        for i in range(6):
            z=-.404+.14*i
            p=Vector((s*.18,.016,z))
            a=p+Vector((s*.031,.144,-.157))
            b.plate([p+Vector((0,-.102,.003)),p+Vector((0,.067,.223)),a],
                    (s*.021,0,0),[TEAL,VIOLET,ONYX][i%3])
            b.pipe([p+Vector((s*.023,-.101,.003)),a+Vector((s*.021,0,0))],.0057,SUN)
            b.pipe([a+Vector((s*.019,0,0)),p+Vector((s*.025,.069,.226))],.006,JADE)
        b.pipe([(s*.132,-.036,-.513),(s*.143,.052,-.424),(s*.13,.178,-.38)],.018,GOLD)
        f=Part()
        # Satellites hover above the front coil. Their orbit is animated by StarBowView.
        pivot=Vector((s*.196,.176,.338))
        f.ball(pivot,(.086,.086,.036),DARK,n=24)
        f.lathe([(-.008,.089),(.006,.097),(.018,.093),(.021,.089)],SUN,pivot)
        for i in range(9):
            a=i*TAU/9
            pt=Vector((math.cos(a),math.sin(a),0))
            f.pipe([pivot+pt*.095,pivot+pt*(.114+.012*(i%3))],.0035,GOLD)
        f.finish('Port' if s<0 else 'Starboard',pivot)
    for i in range(3):
        b.shell([(0,.016,-.542+i*.04,.135,.065),(0,.032,-.51+i*.04,.143,.074)],
                [GOLD,TEAL,ONYX][i])
    b.finish('Eclipse scepter')


def arm(skin):
    # One-unit cuff. Parent supplies the length and cross section of each pose.
    b=Part()
    if skin=='burponaut':
        b.ball((0,0,-.13),(.50,.48,.407),ORANGE)
        for z,r,c in ((-.382,.411,TANGERINE),(-.26,.509,CREAM),(.06,.512,'293945'),(.104,.53,ICE)):
            b.lathe([(z-.043,r-.038),(z-.027,r),(z,r),(z+.021,r-.018)],c)
        b.ball((0,-.02,.277),(.584,.55,.237),TANGERINE)
        for i in range(4):
            b.ball(((i-1.5)*.242,.119,.397),(.149,.346,.125),ORANGE,n=12)
        for s in (-1,1):
            for i in range(5):
                a=Vector((s*(.26+i*.051),.06+i*.095,-.31+i*.015))
                b.ball(Vector((s*.421,.035,-.034))+a*.5,(.103,.103,a.length*.56),
                       [CORAL,'f14e20',TANGERINE,ORANGE,CREAM][i],Vector((0,0,1)).rotation_difference(a.normalized()),10)
    elif skin=='flipshred':
        b.shell([(0,0,-.5,.435,.409),(0,0,.49,.445,.431)],INK)
        for i in range(6):
            z=-.493+i*.163
            h=.478+.013*(i%2)
            b.shell([(0,0,z,h,h),(0,.015,z+.144,h-.021,h-.014)],IVORY if i!=4 else RED)
            b.plate([(-.41,h+.012,z),(.221,h+.029,z+.175),(-.309,h+.014,z+.14)],
                    (0,.01,0),BONE if i!=4 else '971627')
            b.pipe([(-.297,h+.026,z+.077),(.333,h+.026,z+.071)],.007,RULE,4)
        b.pipe([(-.229,.534,-.482),(-.229,.534,.44)],.011,RED,4)
        for s in (-1,1):
            b.pipe([(s*.477,.276,-.184),(s*.47,-.214,-.028),(s*.472,.215,.19)],.016,INK,4)
    else:
        b.lathe([(-.5,.48),(.487,.432)],ONYX,n=10,smooth=False)
        for i in range(4):
            z=-.47+i*.237
            b.lathe([(z,.536),(z+.09,.547),(z+.183,.505),(z+.213,.459)],
                    [TEAL,ONYX,VIOLET,ONYX][i],n=8,smooth=False)
            b.lathe([(z+.093,.553),(z+.115,.54)],SUN,n=8,smooth=False)
        for i in range(6):
            a=TAU*i/6
            path=[]
            for j in range(13):
                ang=a+(.105 if j%2==0 else -.056)+.097*math.sin(j*1.93)
                path.append((.549*math.cos(ang),.549*math.sin(ang),-.467+j*.077))
            b.pipe(path,.016,SUN,6)
        b.lathe([(.315,.541),(.366,.57),(.398,.553)],GOLD,n=10,smooth=False)
    b.finish('Gauntlet')


for skin,build in (('burponaut',fish),('flipshred',paper),('solmolt',moth)):
    reset(True)
    build()
    export(skin)
    reset(False)
    arm(skin)
    export(skin+'Arm')
