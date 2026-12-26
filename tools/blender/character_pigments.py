"""Draw the sixteen UV tiles used by the Entropy Zero character models.

This is original procedural paint. The same atlas is packed into the editable
Blender files and sampled in Unity. No source image or external art is needed.
"""
import struct
import zlib
import numpy as np

SIZE = 512
PAD = 5
v, u = np.mgrid[0:SIZE, 0:SIZE].astype('f')
u, v = (np.clip((a-PAD+.5)/(SIZE-PAD*2),0,1) for a in (u,v))
rand = np.random.default_rng(7109)
pi = np.pi


def sat(a):
    return np.clip(a,0,1)


def mix(a,b,t):
    t = np.asarray(sat(t))[...,None]
    return np.asarray(a)*(1-t)+np.asarray(b)*t


def glow(a,t):
    return np.exp(-(a/t)**2)


def noise(freq):
    x, y = u*freq,v*freq
    values = rand.normal(0,1,(freq+2,freq+2)).astype('f')
    i,j = x.astype(int),y.astype(int)
    x,y = x-i,y-j
    x,y = x*x*(3-2*x), y*y*(3-2*y)
    return ((1-y)*(values[j,i]*(1-x)+values[j,i+1]*x)
            +y*(values[j+1,i]*(1-x)+values[j+1,i+1]*x))


def points(canvas, x, y, centers, color, blur=.09):
    for px,py,r in centers:
        d = ((x-px)**2+(y-py)**2)**.5/r
        canvas = mix(canvas,color,(1-d)/blur+.5)
    return canvas


def curve(x,y,control):
    """Rasterize cubic paths in physical coordinates, clipped to tile bounds."""
    d = np.full_like(x,6)
    t = np.linspace(0,1,32)
    w = np.stack(((1-t)**3, 3*(1-t)**2*t, 3*t*t*(1-t), t**3),axis=1)
    samples = w @ np.array(control)
    for (ax,ay),(bx,by) in zip(samples, samples[1:]):
        dx,dy = bx-ax,by-ay
        along = sat(((x-ax)*dx+(y-ay)*dy)/(dx*dx+dy*dy+1e-10))
        d = np.minimum(d,(x-ax-along*dx)**2+(y-ay-along*dy)**2)
    return np.sqrt(d)


def wing(grain):
    x,y = .31+u*1.04,-.92+v*1.86
    dist=np.hypot(x-.815,y-.155)
    ang=np.arctan2(y-.155,x-.815)
    n=.37*noise(9)+.17*noise(31)+.09*noise(64)+.04*grain
    # Two lobes on each side share a single continuous, metallic membrane.
    base=mix((8,19,36),(0,161,135),.3+.31*np.sin(y*13.5+x*6)+.34*n+.38*u)
    base=mix(base,(4,17,34),.55+.49*np.cos((x-.22)*3.3+y*10)+.18*n)
    base=mix(base,(20,222,172),sat((x-.88)*1.8+.15*n)*(.24+.23*np.sin(y*11)))
    veins=[
        [( .36,.07),(.82,.25),(.66,.74),(1.19,.79)],
        [(.41,.1),(.78,.34),(.99,.62),(1.34,.40)],
        [(.47,.06),(.72,.03),(.94,.67),(1.27,.16)],
        [(.36,.11),(.66,.10),(.89,.26),(1.16,-.19)],
        [(.41,.10),(.80,.01),(.88,-.01),(1.067,-.42)],
        [(.40,.06),(.74,-.03),(.66,-.20),(.92,-.43)],
        [(.41,.06),(.61,-.06),(.58,-.32),(.72,-.36)],
        [(.45,-.17),(.72,-.15),(.94,-.34),(1.02,-.67)],
        [(.51,-.20),(.79,-.32),(.61,-.53),(.85,-.83)],
        [(.48,-.17),(.64,-.32),(.56,-.48),(.65,-.79)],
        [(.41,-.14),(.67,-.62),(.60,-.55),(.54,-.79)],
        [(.65,.46),(.89,.59),(.75,.74),(1.11,.83)]]
    # Distance field in a smaller grid keeps the brush deterministic and fast.
    d = np.minimum.reduce([curve(x[::2,::2],y[::2,::2],c) for c in veins])
    # Resample at pixel centers.
    i,j=np.mgrid[:SIZE,:SIZE]
    i,j=i//2,j//2
    t=np.minimum(i+1,d.shape[0]-1)
    k=np.minimum(j+1,d.shape[1]-1)
    h,w=(np.mgrid[:SIZE,:SIZE]%2)*.5
    d=(1-h)*((1-w)*d[i,j]+w*d[i,k])+h*((1-w)*d[t,j]+w*d[t,k])
    curveWidth=(.0025+.0018*sat((x-.48)*2))*(1+.23*n)
    base=mix(base,(248,185,78),(.65+.3*np.cos(y*10))*glow(d,curveWidth))
    r=dist-.146
    ring=r+.007*n+.003*np.sin(28*ang)
    base=mix(base,(255,104,8),.8*glow(ring,.041))
    base=mix(base,(255,188,31),glow(ring,.019))
    base=mix(base,(20,11,18),sat(-r*160))
    base=mix(base,(255,253,172),glow(r,.006))
    base=mix(base,(255,208,85),sat((grain-1.15)*.85)*glow(r-.024,.044))
    return base


def mineral(grain):
    n=.50*noise(6)+.26*noise(19)+.12*noise(52)+.08*noise(111)+.037*grain
    polish=np.sin(u*18-v*7+n*1.9)*.5+.5
    base=mix((12,11,32),(73,53,132),.19+polish*.55+.37*n)
    base=mix(base,(18,162,183),sat((n-.15)*.72)*(.6+.36*np.sin(v*12)))
    base=mix(base,(220,124,173),sat((n+.09)*.52)*polish**3)
    base+=grain[...,None]*4
    # Branching mineral fractures. A little noise breaks up straight cell edges.
    X,Y=u*7+.31*n,v*4+.056*noise(17)+.016*noise(53)
    near,other=np.full_like(u,100),np.full_like(u,100)
    for i in range(-1,9):
        for j in range(-1,6):
            cx=i+rand.uniform(.08,.96)
            cy=j+rand.uniform(.08,.96)
            d=(X-cx)**2+(Y-cy)**2
            other=np.minimum(other,np.maximum(near,d))
            near=np.minimum(near,d)
    d=np.sqrt(other)-np.sqrt(near)
    streak=sat(noise(4)+.36)
    base=mix(base,(250,100,19),.55*glow(d,.076)*streak)
    base=mix(base,(255,221,111),sat((.025-d)*58)*(.3+streak))
    return base


def write_atlas(dest):
    grain=rand.normal(0,1,u.shape).astype('f')
    fine=noise(92)
    tiles=np.empty((4*SIZE,4*SIZE,3),dtype=np.uint8)
    def put(index,pixels):
        i,j=index//4,index%4
        tiles[i*SIZE:(i+1)*SIZE,j*SIZE:(j+1)*SIZE]=np.clip(pixels,0,255).astype('B')
    # 0: citrus puffer body with darker speckles, back markings, contact shading.
    x=(u-.5)*3.38
    y=2*v-1
    base=mix((255,116,10),(255,188,37),.3+.41*v+.18*np.sin(5*x)+.04*fine)
    base=mix(base,(255,230,154),.54*sat((-y-.40)*2))
    for side in (-1,1):
        base=points(base,x*side,y,[(.65,.15,.048),(.57,-.05,.054),(.67,-.15,.043),
                    (.52,-.22,.034),(.72,.45,.038),(.58,.61,.034),(.43,.75,.035),
                    (.29,.83,.029),(.87,-.05,.058),(.87,.26,.032),(.22,.90,.026),
                    (1.36,-.12,.071),(1.1,-.24,.045),(1.48,.50,.059),(1.07,.26,.065),
                    (1.39,.04,.048),(1.18,.53,.025),(1.23,.03,.04)],(215,82,11))
    base=mix(base,(172,63,4),.64*glow(np.hypot((abs(x)-.23)*.95,y-.23)-.12,.103))
    put(0,base+grain[...,None]*1.65)
    # 1: ribbed fins, 2: cheeks, 3: black glass.
    base=mix((248,59,13),(255,155,64),u*.75+v*.34)
    put(1,base*(1-.22*sat(np.cos(v*12*pi))**4)[...,None]+grain[...,None]*1.45)
    base=mix((255,165,48),(255,226,187),sat(.9*v+.31))
    freckles=[(.55,.60,.009),(.59,.63,.010),(.61,.595,.006),(.54,.55,.004),(.64,.61,.012),(.43,.63,.006),(.39,.55,.008),(.42,.59,.012),(.37,.63,.006),(.45,.67,.009)]
    put(2,points(base,u,v,freckles,(255,154,104))+grain[...,None]*1.5)
    put(3,mix((9,8,14),(34,25,43),v**2))
    # 4: curved window into a stellar nucleus, with painterly plasma swirls.
    x,y=(u-.5)*2,(v-.5)*2
    d=np.hypot(x,y); a=np.arctan2(y,x)
    base=mix((107,42,10),(245,126,12),.7+noise(8)*.15+.05*fine)
    base=mix(base,(255,190,5),.85*glow(d,.75))
    base+=np.maximum(0,1-d**.6)[...,None]*np.array([180,155,70])
    for iy in range(5):
        dx,dy=(x*np.cos(.47)+y*np.sin(.47),y*np.cos(.47)-x*np.sin(.47))
        mod=.025*np.sin(12*a-2*iy)+.014*fine
        rad=np.hypot(dx,dy*(1.5+.6*iy))
        stripe=glow(rad+mod-.63-.079*iy,.025)*sat(np.cos(a*4+iy)*.54+.45)
        base=mix(base,(255,248,124),stripe)
    base=mix(base,(255,216,48),glow(d-.94,.024)*.92)
    put(4,mix(base,(255,255,179),sat((grain-2.34)*4)*glow(d-.62,.3)))
    put(5,mix((244,128,31),(255,242,202),v*.80+.18))
    put(6,np.array([79,253,255]))
    # 7: ruled, fibrous notebook paper. Red margin and blue rules align across folds.
    grey=1.6*noise(14)+2.1*fine+2.7*grain
    base=mix((255,229,209),(255,253,241),.20+v*.59)+grey[...,None]
    base=mix(base,(35,73,119),sat((.027-abs((v*9+.45)%1-.5))*130)*.92)
    base=mix(base,(190,23,28),sat((.0028-abs(u-.444))*480))
    put(7,base)
    put(8,mix((17,14,23),(48,40,44),.3+.13*noise(9)+.06*grain))
    put(9,mix((165,5,18),(255,45,40),.69+.09*noise(11)+.08*grain+.056*fine))
    put(10,mineral(grain))
    put(11,mix((235,114,9),(255,240,135),.27+.54*v+.14*noise(8)))
    put(12,wing(grain))
    put(13,mix((10,18,28),(59,128,155),sat((1-v)*.26+fine*.02)))
    put(14,np.array([255,239,219]))
    plume=.1*grain+.14*fine+.24*noise(34)+.36*noise(12)+.22*noise(8)
    put(15,mix((255,128,0),(255,255,112),.59+plume))
    # Write standard sRGB, top scanline first.
    def chunk(tag,data):
        return struct.pack('!I',len(data))+tag+data+struct.pack('!I',zlib.crc32(tag+data))
    header=struct.pack('!2I5B',SIZE*4,SIZE*4,8,2,0,0,0)
    with open(dest,'wb') as f:
        f.write(b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR',header))
        f.write(chunk(b'IDAT',zlib.compress(b''.join(b'\x00'+row.tobytes() for row in tiles[::-1]),7)))
        f.write(chunk(b'IEND',b''))
