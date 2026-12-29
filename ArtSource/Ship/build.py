"""Build with Blender 4.5 -b -t 4 -P ArtSource/Ship/build.py. Dimensions in deck metres."""
import bpy, bmesh, random, os
import numpy as np
from contextlib import contextmanager
from mathutils.bvhtree import BVHTree
from mathutils import Vector, Matrix
from math import sin, cos, pi, sqrt, atan2
from pathlib import Path

base = Path(__file__).resolve().parent
assets = base.parent.parent / "Assets" / "Resources"
bpy.ops.wm.read_factory_settings(use_empty=True)
random.seed(32)
cream, white, orange, teal, dark, sea, floor = 0xffe8d0,0xfff4df,0xff6016,0x135966,0x102030,0x278896,0x50959f
steel, brass, metal, purple, pink, red, wine = 0x2385361,0x2ffb11d,0x2afbac2,0x46c3358,0x4c33768,0xe3302a,0x4902841
wood, navy, green, lime, blue = 0x583472c,0x19354a,0x4c9a4e,0xaaca42,0x4473c9
sun, led, neon, juice = 0x1ffb53f,0x160efff,0x1ff7297,0x1bdff45
# High byte selects the finish in HabitatPaint. Dimensions and positions are in Unity axes.
rubber, copper, bronze, leather, shell = 0x19232b,0x2df702e,0x2854d32,0x4ed5a14,0x2927665
glass, window, ice, carpet, deck = 0x30a1a29,0x7072753,0x9cdefff,0x471335b,0x850959f
gem, amber, bone, basalt, stitch = 0xb9a44ce,0x1ff7724,0xebbf86,0x34313c,0x4ffc068
soil = 0xc855136
draft=bool(os.getenv("HABITAT_DRAFT"))
V=Vector
tau=2*pi
pieces=[]
def mesh(vs,fs,c,smooth=False):
    pieces.append((vs,fs,c,smooth))

def strip(rows,c,smooth=True,loop=False,caps=True):
    n=len(rows[0])
    v=[p for row in rows for p in row]
    f=[]
    for k in range(len(rows) if loop else len(rows)-1):
        a=k*n
        b=(a+n)%len(v)
        f.extend([(a+j,a+(j+1)%n,b+(j+1)%n,b+j) for j in range(n)])
    if caps and not loop:
        f.extend([tuple(reversed(range(n))),tuple(range(len(v)-n,len(v)))])
    mesh(v,f,c,smooth)

def rect(w,d,r,n=3):
    r=max(.0001,min(r,w*.499,d*.499))
    return [(sx*(w/2-r)+cos(a)*r,sz*(d/2-r)+sin(a)*r)
        for k,(sx,sz) in enumerate(((1,1),(-1,1),(-1,-1),(1,-1)))
        for a in [(k+i/n)*pi/2 for i in range(n+1)]]

def box(c,x,y,z,w,h,d,r=0,front=False):
    if not r:
        rows=[[(x+a*w/2,y+t*h/2,z+b*d/2) for a,b in ((1,1),(-1,1),(-1,-1),(1,-1))] for t in (-1,1)]
        strip(rows,c,False)
        return
    if front: h,d=d,h
    b=min(r*.61,h*.31,.095)
    rings=[]
    for t,p in ((-h/2,b),(-h/2+b*.31,b*.28),(-h/2+b,0),(h/2-b,0),(h/2-b*.31,b*.28),(h/2,b)):
        rings.append([(x+a,y+(u if front else t),z+(t if front else u)) for a,u in rect(w-p*2,d-p*2,r-p)])
    strip(rings,c)

def panel(c,x,y,z,w,h,d=.14,r=.12): box(c,x,y,z,w,h,d,r,True)

def tube(c,a,b,r,s=None,n=12):
    if s is None: s=r
    axis=(V(b)-V(a)).normalized()
    u=axis.orthogonal().normalized()
    v=axis.cross(u)
    circle=[u*cos(t*tau/n)+v*sin(t*tau/n) for t in range(n)]
    strip([[V(p)+d*size for d in circle] for p,size in [(a,r),(b,s)]],c)

def disc(c,x,y,z,r,h=.08,s=None,n=32):
    tube(c,(x,y-h/2,z),(x,y+h/2,z),r,s,n)

def dot(c,x,y,z,r,d=.08,n=24):
    tube(c,(x,y,z+d/2),(x,y,z-d/2),r,r,n)

def oval(c,x,y,z,w,h,d,lean=0,n=14):
    a=cos(lean); b=sin(lean)
    rows=[]
    for j in range(9):
        lat=(j/8-.5)*3.139
        row=[]
        for i in range(n):
            dx=w*.5*cos(lat)*cos(tau*i/n)
            dy=h*.5*sin(lat)
            row.append((x+a*dx-b*dy,y+b*dx+a*dy,z+d*.5*cos(lat)*sin(tau*i/n)))
        rows.append(row)
    strip(rows,c)

def wire(c,pts,r,n=8):
    for a,b in zip(pts,pts[1:]): tube(c,a,b,r,n=n)

def hoop(c,x,y,z,r,t=.018,face=False,n=64,aspect=1):
    rows=[]
    for j in range(n):
        a=tau*j/n
        row=[]
        for i in range(8):
            u=tau*i/8
            q=r+t*cos(u)
            v=t*sin(u)
            row.append((x+q*cos(a), y+(q*sin(a)*aspect if face else v), z+(v if face else q*sin(a)*aspect)))
        rows.append(row)
    strip(rows,c,True,True)

def seq(a,b,n):
    return [a+(b-a)*j/n for j in range(n+1)]
def lerp(a,b,f):return a+(b-a)*f
def power(x,k):return (-1 if x<0 else 1)*abs(x)**k
@contextmanager
def orient(x,y,z,a=0,scale=1):
    # Rotate a local workplane about its vertical axis.
    start=len(pieces)
    yield
    s=sin(a); c=cos(a)
    for i in range(start,len(pieces)):
        verts,f,m,g=pieces[i]
        pieces[i]=([(x+scale*(c*u+s*w),y+scale*v,z+scale*(-s*u+c*w)) for u,v,w in verts],f,m,g)
def pipe(c,pts,r=.024,n=8,loop=False):
    p=list(map(V,pts))
    rows=[]
    for i,q in enumerate(p):
        t=(p[(i+1)%len(p) if loop else min(i+1,len(p)-1)]-p[i-1 if loop or i else 0]).normalized()
        u=t.orthogonal().normalized() if not i else (u-t*t.dot(u)).normalized()
        v=t.cross(u)
        radius=r[i] if isinstance(r,list) else r
        rows.append([q+radius*(u*cos(k*tau/n)+v*sin(k*tau/n)) for k in range(n)])
    strip(rows,c,True,loop)
def bez(points,n=12):
    def point(t):
        a=list(map(V,points))
        while len(a)>1:a=[p.lerp(q,t) for p,q in zip(a,a[1:])]
        return a[0]
    return [point(t) for t in seq(0,1,n)]
def outline(c,x,y,z,w,h,r,d=.018,flat=False):
    pipe(c,[(x+u,y if flat else y+v,z+v if flat else z) for u,v in rect(w,h,r,7)],d,8,True)
def lathe(c,x,y,z,profile,n=24,front=False,aspect=1):
    strip([[(x+r*cos(a),y+(r*sin(a)*aspect if front else t),z+(-t if front else r*sin(a)*aspect)) for a in seq(0,tau,n)[:-1]] for t,r in profile],c)
def bolt(x,y,z,r=.028):
    dot(rubber,x,y,z,r*1.25,.016,10)
    dot(metal,x,y,z-.009,r,.018,8)
    dot(steel,x,y,z-.019,r*.46,.005,6)
def bar(x,y,z,w,h=.12,col=sun):
    r=h*.5
    panel(rubber,x,y,z,w+.11,h+.099,.075,r+.045)
    panel(copper if col==sun else steel,x,y,z-.036,w+.04,h+.04,.057,r+.02)
    panel(col,x,y,z-.063,w,h,.031,r)
def vent(x,y,z,w,h,n=4):
    panel(steel,x,y,z,w+.06,h+.06,.06,min(h*.4,.115))
    panel(dark,x,y,z-.03,w,h,.035,min(h*.35,.085))
    for j in range(n): box(teal,x,y+h*((j+.5)/n-.5),z-.066,w-.083,h*.34/n,.066,.012)
def group(name):
    verts=[]; faces=[]; paint=[]; smoothing=[]
    for vs,fs,c,smooth in pieces:
        idx=len(verts)
        verts.extend((-x,-z,y) for x,y,z in vs)
        faces.extend(tuple(i+idx for i in f) for f in fs)
        paint.extend([c]*len(vs))
        smoothing.extend([smooth and len(f)==4 for f in fs])
    pieces.clear()
    data=bpy.data.meshes.new(name)
    data.from_pydata(verts,[],faces)
    bm=bmesh.new()
    bm.from_mesh(data)
    bmesh.ops.recalc_face_normals(bm,faces=bm.faces[:])
    if name=="Sole":
        bm.normal_update()
        for f in bm.faces:
            if f.normal.z<0:f.normal_flip()
    bm.to_mesh(data)
    bm.free()
    data.polygons.foreach_set('use_smooth',np.asarray(smoothing,dtype=np.bool_))
    attr=data.color_attributes.new(name='Paint',type='BYTE_COLOR',domain='POINT')
    codes=np.array(paint,dtype=np.int64)
    rgb=((codes[:,None]>>np.array([16,8,0]))&255)/255
    rgba=np.c_[rgb,(codes>>24)==1].astype('f')
    attr.data.foreach_set('color_srgb',rgba.ravel())
    ids=np.empty(len(data.loops),dtype='i')
    data.loops.foreach_get("vertex_index",ids)
    attrs=np.c_[(codes>>24)/16,np.ones(len(codes))].astype('f')
    data.uv_layers.new(name='Finish').data.foreach_set('uv',attrs[ids].ravel())
    data.update()
    obj=bpy.data.objects.new(name,data)
    bpy.context.collection.objects.link(obj)
    data.materials.append(mat)
    print(name,len(verts),flush=True)
    return obj

def occlusion(objects):
    # Bake local light loss in the secondary component of the finish channel.
    # The gridded floor samples walls, feet and furniture in the same acceleration structure.
    if draft:return
    vs=[];fs=[]
    for obj in objects:
        if obj.name=='Glasshouse':continue
        m=obj.data; start=len(vs)
        vs.extend(v.co[:] for v in m.vertices)
        fs.extend(tuple(start+i for i in f.vertices) for f in m.polygons)
    bvh=BVHTree.FromPolygons(vs,fs)
    del vs,fs
    for obj in objects:
        m=obj.data
        if obj.name in ('Glasshouse','Canopy'):continue
        values=np.empty(len(m.vertices),dtype='f')
        ground=obj.name=='Sole'
        distance=1.83 if ground else .74
        count=26 if ground else 10
        kernel=[V((cos(i*2.39996)*sqrt((i+.5)/count),sin(i*2.39996)*sqrt((i+.5)/count),sqrt(1-(i+.5)/count))) for i in range(count)]
        for j,v in enumerate(m.vertices):
            n=v.normal.copy().normalized()
            p=v.co+n*(.033 if ground else .009)
            u=n.orthogonal().normalized()
            w=n.cross(u)
            total=0
            for a,b,c in kernel:
                t=bvh.ray_cast(p,u*a+w*b+n*c,distance)[3]
                if t!=None:total+=1-sqrt(t/distance)
            values[j]=max(.17,1-total*(1.53 if ground else 1.17)/count)
        ids=np.empty(len(m.loops),dtype='i')
        m.loops.foreach_get('vertex_index',ids)
        uv=m.uv_layers[0].data
        arr=np.empty(len(ids)*2,dtype='f')
        uv.foreach_get('uv',arr)
        arr[1::2]=values[ids]
        uv.foreach_set('uv',arr)
        print('Baked',obj.name,flush=True)

mat=bpy.data.materials.new("Orbital enamel")
mat.use_nodes=True
nodes=mat.node_tree.nodes
colors=nodes.new("ShaderNodeVertexColor")
colors.layer_name='Paint'
shader=next(node for node in nodes if node.type=='BSDF_PRINCIPLED')
mat.node_tree.links.new(colors.outputs[0],shader.inputs['Base Color'])
mat.node_tree.links.new(colors.outputs[0],shader.inputs['Emission Color'])
mat.node_tree.links.new(colors.outputs[1],shader.inputs['Emission Strength'])
shader.inputs['Roughness'].default_value=.38

def leaf(x,y,z,a,L,reach,width,col,droop=0):
    # A midrib and folded blade rather than a rotated ellipsoid.
    rows=[];line=[]
    for t in seq(0,1,14 if L>.82 else 8):
        d=reach*(t**1.34)
        w=width*(.015+sin(t*pi)**.67)*(.78+.43*t)
        v=y+L*t-droop*t**3
        p=V((x+d*cos(a),v,z+d*sin(a)))
        line.append(p)
        rows.append([(p.x-u*w*sin(a),p.y+h*w,p.z+u*w*cos(a)) for u,h in
                      [(-1,.26),(-.48,.22),(0,0),(.52,.19),(1,.3),(0,-.14)]])
    strip(rows,col)
    if L>.82:pipe(lime if col not in (pink,wine,red) else 0xff965c,line,[width*.062*(1.08-i/len(line)) for i in range(len(line))],5)
def foliage(x,y,z,s,hot=False):
    palette=[0x559120,0x81bf23,0x208550,0x3a951e,0xb0d336,0x146f4b] if not hot else [pink,0xfa4b59,0xff7965,wine,0xe82b67]
    for i in range(12):
        t=i/12
        a=2.4*i+x+z
        leaf(x,y,z,a,(.48+t*.49)*s,(.62-.49*t)*s,(.133+.068*sin(i*2)**2)*s,palette[i%len(palette)],(.38-.32*t)*s)
def vine(x,y,z,L=1,phase=0):
    shade=(0x4d991b,0x79ac21,0x277d33,0xa5c52a)
    points=[]
    for i,t in enumerate(seq(0,L,round(9*L))):
        u=x+.045*min(1,t*8)*cos(t*6+phase)
        points.append((u,y-t,z+.024*sin(4*t)))
        side=1 if i%2 else -1
        leaf(u,y-t,points[-1][2],phase+side*1.24,-.04,.16,.069,shade[i%4],.145)
    pipe(0x627621,points,.013,6)
def plant(x,y,z,s=1,hot=False):
    # Turn the lip back down inside the pot. The closing cap sits below the soil.
    profile=[(0,.22),(.04,.26),(.42,.33),(.51,.35),(.54,.31),
             (.54,.292),(.532,.282),(.445,.27),(.425,.266)]
    lathe(cream,x,y,z,[(h*s,r*s) for h,r in profile])
    disc(teal,x,y+.046*s,z,.273*s,.068*s)
    disc(orange,x,y+.382*s,z,.335*s,.072*s)
    hoop(metal,x,y+.518*s,z,.334*s,.015*s,n=24)
    lathe(soil,x,y,z,[(h*s,r*s) for h,r in
          [(.436,.28),(.454,.28),(.465,.214),(.474,.123),(.478,.05)]])
    # Scatter a few half-buried clods without changing the ship's random sequence.
    for i in range(13):
        a=x+z+2.4*i
        r=.083+.153*((i*7)%13)/12
        size=(.009+.007*sin(3*a)**2)*s
        lathe((0xc583626,0xca5724c,soil)[i%3],x+r*s*cos(a),y+(.484-.092*r)*s,z+r*s*sin(a),
              [(-size,size),(.17*size,size),(.58*size,.52*size)],6,aspect=.77)
    root=y+.462*s
    foliage(x,root,z,s,hot)
    return root
def lamp(x,y,z,s=1):
    # The ceiling roses are clamped to the middle galley rib at z=9.04.
    crown=4.42+2.34*sqrt(1-((x+12.9)/7.09)**2)
    disc(steel,x,crown-.171,z,.139,.228)
    disc(copper,x,crown-.291,z,.115,.058)
    tube(dark,(x,y+.18*s,z),(x,crown-.3,z),.022)
    for h in (y+.326*s,crown-.344):disc(brass,x,h,z,.047,.116,n=12)
    for h,r,c in [(.27,.065,metal),(.204,.118,bronze),(-.091,.362,brass)]:
        disc(c,x,y+h*s,z,r*s,.063*s)
    lathe(orange,x,y,z,[(v*s,r*s) for v,r in [(-.11,.37),(-.065,.371),(.015,.35),(.117,.277),(.188,.16),(.21,.095)]])
    disc(sun,x,y-.126*s,z,.35*s,.038*s)
    oval(sun,x,y-.135*s,z,.43*s,.182*s,.43*s)
def bell(x,y,z,a,s):
    p=V((x+s*.84*cos(a),y+s*2.09,z+s*.84*sin(a)))
    stem=bez([(x,y,z),(x,y+2*s,z),p+V((0,.92*s,0)),p],24)
    oval(green,*p,.21*s,.143*s,.21*s)
    pipe(green,stem,[s*(.061-.026*i/24) for i in range(25)],10)
    for k in range(5):
        leaf(*stem[k+1],a+k*2.27,1.15*s,.67*s,.182*s,green if k%2 else lime,.61*s)
    for i in range(9):
        a0=i*tau/9
        rows=[]
        for t in seq(0,1,9):
            r=(.076+.35*t**1.4+.159*t**6)*s
            row=[]
            for u,h in [(-1,0),(-.59,.08),(0,.11),(.59,.08),(1,0),(.51,.03),(0,.071),(-.51,.03)]:
                q=a0+u*.41+t*.26
                row.append((p.x+r*cos(q),p.y-s*.71*t+r*(h+.195*u*u),p.z+r*sin(q)))
            rows.append(row)
        strip(rows,0xf33e8e if i%3 else 0xff6754)
        pipe(0xff9983,rows[-1][:5],.008*s,5)
        st=(p.x+.153*s*cos(a0),p.y-s*(.71+.14*sin(i*17)**2),p.z+.153*s*sin(a0))
        tube(brass,p,st,.009*s,n=5);oval(sun,*st,.042*s,.084*s,.042*s,n=7)
    oval(sun,p.x,p.y-.596*s,p.z,.296*s,.24*s,.297*s)
def conservatory():
    glazing(13.033,3.862,13.954,12.534,3.734)
    # Keep the rear edge, six plants and six emitters per bed. Shorter beds
    # preserve the cross-aisle inside when the front windows move aft.
    for j,x in enumerate((8.3,11.3,14.3,17.3)):
        for y,w,h,col in [(1.18,1.4,.2,dark),(1.49,1.45,.59,cream),(1.53,1.473,.177,orange),(1.78,1.49,.115,metal),(1.84,1.35,.063,wood)]:
            box(col,x,y,11.235,w,h,4.54,.32)
        bar(x,1.46,8.945,.62,.088)
        for s in (-1,1):
            xx=x+s*.724
            with orient(xx,0,11.235,-s*pi/2):
                for u in (-1.4,0,1.4):
                    bar(u,1.49,-.025,.67,.081)
                    for i in (-1,1):bolt(u+i*.54,1.49,-.013,.027)
        # A recessed drip line above each long edge feeds six individual outlets.
        for side in (-1,1):
            u=x+side*.63
            feed=[(u,1.905,9.44)] if j in (0,3) else [(u,1.805,9.294),(u,1.905,9.294)]
            pipe(copper,feed+[(u,1.905,13.12),(u,1.805,13.12)],.031,10)
            for end in (feed[0][2],13.12):disc(steel,u,1.862,end,.057,.065,n=10)
            for i in range(6):
                z=9.44+.704*i
                disc(steel,u,1.86,z,.05,.144,n=10)
                tube(metal,(u,1.912,z),(u-side*.122,1.912,z),.023,n=8)
        for i in range(6):
            xx=x+.11*(-1)**i; z=9.54+i*.654
            if not (i==0 and j in (0,3)):
                foliage(xx,1.86,z,.82+.228*((i+j)%3),(i+j)%4==0)
            if (i+2*j)%3==0:
                angle=(.8,pi+.83,-.8,pi+.86)[j]
                bell(x,1.85,z+.51*(i==0),angle,1.27+.1*(i%3))
        for k in (-1,0,1):
            dot(metal,x+.14*k,1.693,8.962,.035,.024,10)
            dot((juice,led,sun)[k+1],x+.14*k,1.693,8.946,.019,.016,10)
    for x in (8.3,17.3):
        panel(teal,x,2.495,9.31,1.26,1.64,.38,.162)
        outline(cream,x,2.495,9.115,1.175,1.55,.157,.048)
        # Cylinders seat in a common header and feed the reservoir below.
        for h in (2.181,2.947):box(steel,x,h,9.066,1.095,.096,.213,.044)
        for k in (-1,0,1):
            xx=x+k*.322
            disc(juice,xx,2.561,9.001,.112,.767)
            for h in (2.21,2.922):
                disc(steel,xx,h,9,.134,.093)
                hoop(metal,xx,h,9,.127,.018,n=16)
            tube(copper,(xx,1.773,9.013),(xx,2.177,9.013),.029,n=9)
            dot(brass,xx,1.983,8.989,.088,.064)
            dot(cream,xx,1.983,8.944,.049,.039)
            box(steel,xx+.015,2.012,8.918,.014,.052,.024)
        panel(steel,x,3.156,9.109,.763,.164,.067,.037)
        for i in range(8):box(juice if i<6 else teal,x-.308+.088*i,3.156,9.068,.065,.092,.023)
        for s in (-1,1):
            u=x+s*.63
            pipe(copper,[(x+s*.463,2.947,9.019),(u,2.947,9.019),(u,1.905,9.019),(u,1.905,9.44)],.031)
            dot(metal,u,2.293,9.131,.065,.228,n=10)
    group('Orchard')

def glazing(x,y,z,w,h):
    panel(steel,x,y,z,w+.25,h+.24,.219,.59)
    panel(cream,x,y,z-.11,w+.124,h+.124,.13,.52)
    panel(teal,x,y,z-.18,w,h,.098,.47)
    panel(window,x,y,z-.226,w-.144,h-.156,.084,.394)
    outline(metal,x,y,z-.26,w-.123,h-.134,.43,.04)
    count=round(w/2.16)
    for i in range(1,count):box(cream,x+w*(i/count-.5),y,z-.266,.086,h-.026,.126,.042)
    panel(steel,x,y-h*.5-.152,z-.056,min(w*.45,1.9)+.177,.226,.24,.066)
    bar(x,y-h*.5-.16,z-.17,min(w*.45,1.9),.066)
def vault(x,z0,z1,width,base,height,count):
    # Barrel-vault glazing. The view direction in the glass shader supplies the sky.
    def arc(a,z,k=0):
        return (x+(width*.5+k)*sin(a),base+(height+k)*cos(a),z)
    ang=seq(-pi*.5,pi*.5,42)
    strip([[arc(a,z0,.16),arc(a,z0,.2),arc(a,z1,.2),arc(a,z1,.16)] for a in ang],window,False)
    for s in (-1,1):
        # A single continuous sill joins adjacent vaults; do not butt two tubes together.
        edge=x+s*(width*.5-.026)
        if abs(edge)>18:box(cream,edge,base-.011,(z0+z1)/2,.437,.379,z1-z0+.186,.094)
    for i,z in enumerate(seq(z0,z1,count)):
        for offset,m,r,w in [(0,cream,.134,.15),(-.125,teal,.034,.148),(-.161,orange,.02,.036)]:
            strip([[(p[0],p[1],p[2]) for p in [arc(a,z-w,offset-r),arc(a,z+w,offset-r),arc(a,z+w,offset+r),arc(a,z-w,offset+r)]] for a in ang],m,False)
        for s in (-1,1):
            pipe(sun,[arc(a*s,z,-.188) for a in seq(.86,1.18,8)],.045,9)
    # Keep glazing bars fully inside the thickness of the ribs, also on the
    # steepest part of the ellipse. A flared ferrule hides each cut end.
    ribs=seq(z0,z1,count)
    for a in seq(-1.36,1.36,12 if width>20 else 6):
        tube(teal,arc(a,z0+.041,.018),arc(a,z1-.041,.018),.068,n=10)
        for z in ribs:
            # At an end wall the sleeve projects only into its own bay.
            tube(steel,arc(a,max(z-.211,z0+.058),.018),
                 arc(a,min(z+.211,z1-.058),.018),.093,n=10)
    for side in (-1,1):
        edge=x+side*(width*.5-.026)
        if abs(edge)<18:continue
        # The outboard bearings terminate above the porthole trim.
        for z in ribs[1:-1]:
            box(cream,edge-side*.127,base+.101,z,.443,.456,.462,.071)
            box(teal,edge-side*.179,base+.024,z,.366,.072,.473,.034)
def portal(x,z,width,h,base=0,r=.68,pocket=False):
    start=len(pieces)
    for s in (-1,1):
        xc=x+s*(width*.5-r)
        strip([[(xc+s*u,base+v,z+d) for v,d in ((h-r+height,-.18),(h-r+height,.18),(h+.59,.18),(h+.59,-.18))]
               for u,height in [(r*sin(a),r*cos(a)) for a in seq(0,pi/2,16)]],cream,False)
        for radius,thick,col,off in [(r+.11,.24,teal,.03),(r+.37,.32,cream,.055),(r+.229,.041,orange,.298),(r+.05,.025,metal,.269)]:
            rows=[]
            for a in seq(0,pi*.5,18):
                rows.append([(xc+s*(radius+dr)*cos(a),base+h-r+(radius+dr)*sin(a),z+b*.23-off)
                         for dr,b in ((-thick/2,-1),(thick/2,-1),(thick/2,1),(-thick/2,1))])
            strip(rows,col,False)
            box(col,xc+s*radius,base+(h-r)/2,z-off,thick,h-r,.46)
        u=x+s*(width/2+.364)
        panel(steel,u,base+1.45,z-.31,.195,1.48,.094,.085)
        panel(sun,u,base+1.45,z-.37,.095,1.29,.059,.046)
        for y in (.41,2.28):
            box(orange,u,base+y,z-.06,.338,.087,.48,.023)
            bolt(u,base+y,z-.296)
    for d,y,c,depth in ((.59,.29,cream,.55),(.23,.1,teal,.599),(.038,.235,orange,.065)):
        box(c,x,base+h+y,z-(.49 if c==orange else 0),width-2*r,d,depth)
    bar(x,base+h+.12,z-.328,min(2,width*.44),.076)
    if pocket:
        # A shallow front casting leaves both sliding tracks inside the bulkhead.
        for i in range(start,len(pieces)):
            vs,fs,c,s=pieces[i]
            pieces[i]=([(u,v,z-.288+.47*(d-z)) for u,v,d in vs],fs,c,s)
# Gameplay anchors in metres. Match StationView's hatch, stair and terminal.
stair=-2.65
span=4.80
pad_x,pad_z=4.25,-.35
kiosk_x,kiosk_z,kiosk_scale,kiosk_yaw=.83,-3.08,.72,145*pi/180

def promenade():
    # Pale inlays mark a continuous path from the arrival area to the single stair.
    for side in (-1,1):
        edge=stair+side*(span/2-.16)
        box(cream,edge,.004,-4.13,.082,.006,11.18)
        box(orange,edge+side*.093,.004,-4.13,.038,.006,11.18)
        for z in (-8.04,-5.12,-2.16,.82):
            box(steel,edge,.009,z,.14,.006,.566,.028)
            box(sun,edge,.014,z,.066,.006,.41,.015)
    for x,z in [(stair,-6.72),(stair,-6.29),(stair,-.46),(stair,-.03),(-8.74,-6.52),(-8.74,-7.02)]:
        for j in (-1,1):
            with orient(x+.191*j,.005,z,.52*j):
                box(brass,0,0,0,.457,.004,.114,.015)
    # Flush brass and orange service lines connect the console to the launch circle.
    for i,c in enumerate((orange,cream)):
        path=[(kiosk_x+.43,.006,kiosk_z+.14+i*.12),(2.17,.006,kiosk_z+.14+i*.12),(2.51,.006,-2.27+i*.12)]
        pipe(c,path,.041 if i==0 else .017,8)
    for x in (2.32,2.93,3.54,4.15,4.76,5.37,5.98,6.59,7.2,7.81,8.42,9.03):
        box(cream,x,.004,-4.12,.28,.006,.082)
    for i in (-1,1):
        with orient(9.39,.005,-4.12+.15*i,pi/2-.52*i):
            box(brass,0,0,0,.378,.004,.105,.013)
    # Inlaid corner marks around the drone bench.
    for u in (-1,1):
        for v in (-1,1):
            x,z=14+u*1.88,-3.62+v*1.32
            box(orange,x-u*.31,.005,z,.7,.008,.082)
            box(orange,x,.005,z-v*.29,.08,.008,.58)

def stairway():
    # Six low risers, with twin inset lights and continuous handrails.
    half=span*.5
    for i in range(6):
        y=.18*(i+1);z=1.8+i*.4
        box(cream,stair,y/2,z,span,y,.404,.032)
        box(steel,stair,y-.024,z,span-.03,.046,.401,.018)
        box(rubber,stair,y-.009,z,span-.274,.02,.29,.009)
        for j in (-1,1):
            bar(stair+j*span*.219,y-.105,z-.213,1.19,.041)
            bolt(stair+j*(half-.396),y-.111,z-.207)
            box(brass,stair+j*(half-.194),y+.002,z,.068,.004,.373)
        vent(stair,y-.105,z-.212,.397,.079,2)
    for s in (-1,1):
        x=stair+s*half
        disc(steel,x,.072,1.6,.091,.144)
        box(steel,x-s*.035,.422,2.8,.242,.235,.248,.042)
        for height in (.52,.97):
            oval(brass,x,height,1.506,.096 if height>.6 else .059,.096 if height>.6 else .059,.061)
            pipe(brass,[(x,height,1.506),(x,height,1.622),(x,height+1.045,3.945),(x,2.025 if height>.6 else 1.56,4.05)],.047 if height>.6 else .029,12)
        # The landing and the inclined rail share a single socket at each corner.
        for z,y,top in [(1.6,.144,.97),(2.8,.54,1.5),(4.05,1.08,2.025)]:
            tube(brass,(x,y,z),(x,top,z),.047)
            disc(steel,x,y+.058,z,.091,.159)
            disc(brass,x,y+.126,z,.098,.027)
            oval(brass,x,top,z,.121,.123,.127)
    # The gallery has only one break. Close the old opening all the way to the lab.
    for a,b in ((-6.68,stair-half),(stair+half,6.92)):
        x=(a+b)/2
        box(teal,x,.52,3.99,b-a,1.04,.22)
        box(cream,x,.98,3.8875,b-a,.2,.225)
        box(orange,x,.742,3.871,b-a,.089,.042)
        for u in seq(a,b,max(1,round((b-a)/1.2))):
            if abs(abs(u-stair)-half)<.01:continue
            tube(brass,(u,1.08,4.05),(u,2.025,4.05),.034)
            disc(steel,u,1.157,4.05,.069,.158)
        for h in (1.56,2.025):tube(brass,(a,h,4.05),(b,h,4.05),.044)
        for u in seq(a+.73,b-.73,max(1,round((b-a)/2.48))) if b-a>2 else [x]:
            bar(u,.475,3.862,.839,.071)
    plant(-5.85,0,3.18,1.23,True)
    plant(.53,0,3.18,1.23,True)

def hangar_height(x):
    return 4.04+3.01*sqrt(1-((x-6.615)/13.365)**2)

def decks():
    for lo,hi,y in [(-10,4,0),(4,14,1.08)]:
        pts=[[(x,y,z) for x in seq(-20,20,290)] for z in seq(lo,hi,round((hi-lo)*7.25))]
        width=len(pts[0])
        mesh([p for row in pts for p in row],[(i,i+width,i+width+1,i+1) for j in range(len(pts)-1) for i in range(j*width,(j+1)*width-1)],deck)
    group("Sole")
    box(steel,0,-.154,-3,40,.28,14)
    box(steel,0,.911,9,40,.31,10)
    for x,a,b,y in [(x,-9.8,3.5,.002) for x in (-18.73,18.73)]+[(x,4.1,11.62 if x==-6.35 else 13.76,1.082) for x in (-18,18,6.35,-6.35)]:
        box(cream,x,y,(a+b)/2,.096,.004,b-a)
        box(orange,x+.082,y,(a+b)/2,.042,.004,b-a)
    promenade()
    group('Inlay')
    vault(6.615,-10,4.04,26.73,4.04,3.01,6)
    vault(-13.38,-10,4,13.19,4.04,2.63,5)
    for s in (-1,1):
        vault(12.9*s,4.08,14,14.18,4.42,2.34,4)
        box(cream,5.791*s,4.405,9.02,.619,.419,9.96,.081)
        box(teal,5.791*s,4.199,9.02,.577,.088,9.925,.034)
    vault(0,4.04,14,11.52,4.43,2.19,4)
    group('Glasshouse')

def stern():
    # Interrupted pressure wall: real line of sight to the orbital globe and the departure tunnel.
    for a,b in [(-20,-4.48),(.32,1.05),(7.45,20)]:
        box(teal,(a+b)/2,3.71,-10.17,b-a,7.48,.40)
        box(cream,(a+b)/2,.17,-9.91,b-a,.34,.20)
    for x,y,w,h in [(-2.08,.22,4.8,.44),(-2.08,6.08,4.8,2.64),(pad_x,6.963,6.4,1.122)]:
        box(teal,x,y,-10.17,w,h,.4)
    for x,w in [(-15.18,6.042),(11.23,4.841),(16.75,4.841)]:
        with orient(x,0,-9.925,pi):glazing(0,2.87,0,w,3.37)
    with orient(-2.08,2.6,-9.89,pi):
        for m,r,d,z in [(steel,.71,.165,.10),(cream,.655,.131,-.08),(orange,.621,.027,-.211),(metal,.54,.053,-.146)]:
            outline(m,0,0,z,4.73,4.25,r,d)
        for i in (-1,1):
            box(teal,i*2.389,0,.17,.146,4.188,.524)
            box(teal,0,i*2.151,.17,4.741,.125,.526)
            for j in (-1,1):
                strip([[(i*(1.675+a),j*(1.45+b),t) for a,b,t in
                    ((.70*cos(u),.70*sin(u),-.02),(.70*cos(u),.70*sin(u),.49),(.73,.73,.49),(.73,.73,-.02))]
                    for u in seq(0,pi/2,16)],teal,False)
            for j in range(-4,5):
                box(led if j%2==0 else metal,i*2.358,j*.27,-.235,.065 if j%2==0 else .037,.019,.019)
        box(cream,0,-2.088,-.18,4.31,.14,.679,.069)
        box(steel,0,-2.039,-.234,4.04,.084,.48,.04)
        bar(0,-2.101,-.519,2.137,.043,led)
        bar(0,2.109,-.228,1.71,.065)
    # An apron, pressure seals, rollers, and guide lights built around the 6.4 m opening.
    with orient(pad_x,0,-10,pi):
        box(steel,0,-.13,1.824,6.71,.26,3.792)
        # The nested doors stow between two lintels; the tunnel starts behind their tracks.
        box(teal,0,5.24,2.29,6.92,.402,2.86)
        box(teal,0,5.743,-.162,6.56,1.309,.17)
        box(teal,0,5.713,.956,6.56,1.299,.201)
        box(steel,0,6.461,.375,6.767,.239,1.311,.071)
        # Removable inspection covers on the shutter drive housing.
        for s in (-1,1):
            panel(steel,s*1.591,5.882,-.258,2.978,.731,.061,.126)
            vent(s*1.591,5.882,-.295,2.177,.424,4)
            for i in (-1,1):
                for j in (-1,1):bolt(s*1.591+1.303*i,5.882+j*.187,-.291,.045)
        panel(orange,0,5.89,-.257,.128,.589,.055,.057)
        for s in (-1,1):
            box(teal,s*3.41,2.5,1.86,.415,5.04,3.72)
            # The outside skin of the throat is visible through the observation window.
            box(steel,s*3.634,2.412,2.021,.067,4.911,3.371,.032)
            for d in (.613,1.554,2.496,3.534):
                box(cream,s*3.668,2.461,d,.163,4.971,.175,.057)
                for y in (.416,4.498):
                    box(orange,s*3.711,y,d,.131,.243,.204,.039)
            for y in (1.067,3.649):
                box(teal,s*3.734,y,2.094,.077,.186,3.214,.038)
                box(sun,s*3.777,y,2.094,.024,.052,3.129,.012)
            box(steel,s*3.271,3.179,.404,.19,6.384,.954,.049)
            for d in (1.077,2.324,3.594):
                box(steel,s*3.14,2.5,d,.187,4.98,.241,.073)
                bar(s*3.15,2.46,d-.126,.138,3.85,led)
                if s==1:
                    box(steel,0,4.96,d,6.43,.171,.237,.073)
                    box(led,0,4.871,d,4.92,.026,.07)
            for w,c,z in ((.576,steel,-.216),(.48,cream,-.27),(.274,orange,-.325)):
                box(c,s*3.31,2.507,z,w,5.12,.284,.087)
            for h in (.29,1.46,3.47,4.74):
                panel(steel,s*3.305,h,-.442,.365,.411,.117,.049)
                bolt(s*3.3,h,-.499,.063)
            panel(teal,s*3.299,2.469,-.444,.291,1.51,.123,.111)
            panel(led,s*3.299,2.469,-.515,.089,1.25,.057,.037)
            box(orange,s*2.643,.003,-1.317,.079,.008,9.843)
            for z in seq(-6.13,3.39,9):
                box(steel,s*2.499,.009,z,.155,.023,.517,.045)
                box(led,s*2.499,.024,z,.066,.008,.417,.024)
        box(cream,0,5.15,-.229,7.136,.596,.318,.106)
        panel(teal,0,5.159,-.379,6.804,.474,.16,.15)
        for s in (-1,1):bar(s*2.593,5.15,-.451,1.132,.084,led)
        for j in range(3):
            for s in (-1,1):
                with orient(s*.21,.003,-3.1+j*.53,-s*.57):
                    box(brass,0,0,0,.543,.007,.117)
    group('PressureWall')
    # Four tracks at different depths nest behind the arch lintel.
    for k in range(4):
        with orient(pad_x,.628+1.25*k,-10.175-.20*k,pi):
            box(steel,0,0,0,6.324,1.274,.108)
            panel(teal,0,0,-.049,6.223,1.177,.028,.105)
            for s in (-1,1):
                panel(cream,s*1.338,0,-.064,2.514,1.012,.024,.128)
                panel(orange,s*2.813,0,-.068,.241,1.052,.026,.064)
                for j in (-1,1):bolt(s*2.425,j*.327,-.084)
                for j in range(2):
                    pipe(orange,[(s*(1.887+i*.237),-.167+.26*j+.148*(1-abs(i)),-.086) for i in (-1,0,1)],.042,8)
            panel(steel,0,0,-.073,1.589,.321,.031,.116)
            panel(led,0,0,-.092,1.276,.063,.018,.026)
        group('Seal'+str(k))

garden_z=7.34
def garden_window(a,b,z):
    # Open sightline to the real plants, like the windows in the games room.
    u=(a+b)*.5
    w=b-a
    lo,hi=1.913,4.48
    mid=(lo+hi)*.5
    h=hi-lo
    clear=w-1.39
    box(teal,u,(lo+.975)/2,z,w,lo-.975,.26)
    box(teal,u,(hi+6.985)/2,z,w,6.985-hi,.26)
    for s in (-1,1):
        box(teal,u+s*(w+clear)/4,mid,z,(w-clear)/2,h,.26)
        # Round the inner corners all the way through the bulkhead.
        for t in (-1,1):
            r=.41
            cx=u+s*(clear/2-r); cy=mid+t*(h/2-r)
            strip([[(cx+s*x,cy+t*y,z+d) for x,y,d in
                    ((r*cos(v),r*sin(v),-.13),(r*cos(v),r*sin(v),.13),
                     (r,r,.13),(r,r,-.13))] for v in seq(0,pi/2,14)],teal,False)
        outline(cream,u,mid,z+s*.138,clear+.043,h+.043,.432,.087)
        outline(bronze,u,mid,z+s*.151,clear-.117,h-.117,.354,.023)
        vent(u+s*.94,1.478,z-.164,1.31,.259)
    box(cream,u,lo,z,clear+.43,.135,.47,.062)
    box(orange,u,4.862,z-.113,w,.18,.078)
    bar(u,hi+.182,z-.132,clear*.59,.054)

def garden_walk():
    # Two inlaid stripes turn into the doorway. Flat to avoid catching boots.
    for r,c,w in ((1.16,cream,.092),(1.04,orange,.046)):
        def stripe(x,z,a):
            return [(x+d*sin(a),h,z-d*cos(a)) for d,h in
                    ((-w/2,1.081),(w/2,1.081),(w/2,1.087),(-w/2,1.087))]
        strip([stripe(3.62,6.68-r,0)]+[stripe(11.69+r*sin(a),6.68-r*cos(a),a)
              for a in seq(0,pi/2,25)]+[stripe(11.69+r,7.39,pi/2)],c,False)
    for x in (4.22,4.63,8.83,9.24):
        for s in (-1,1):
            with orient(x,1.087,5.24+s*.103,.66*s):
                box(brass,0,0,0,.308,.011,.081,.014)
    # A projecting, double-sided enamel sign is readable from the stairs.
    with orient(10.73,3.96,6.196,pi/2):
        panel(cream,0,0,0,1.994,.644,.136,.161)
        for s in (-1,1):
            panel(teal,0,0,s*.071,1.90,.563,.049,.124)
            box(steel,s*.724,.367,0,.071,.128,.079,.018)
        box(bronze,.026,.467,0,2.12,.095,.098,.037)
        panel(steel,-1.019,.255,0,.116,.652,.177,.043)
        box(sun,0,-.315,0,1.622,.034,.094,.016)
    # Frame a flowering pot against the stars at the blind end of the gallery.
    with orient(19.848,0,5.746,pi/2):
        glazing(0,2.844,0,2.21,2.3)
    root=plant(18.812,1.08,5.658,1.369)
    bell(18.812,root,5.658,pi+.19,.87)
    bell(18.91,root,5.765,pi-.824,.583)

def access_doors():
    for title,x,y,z,w,h in [('Archive',-8.74,0,-2.47,2.65,3.08),('Garden',12.85,1.08,garden_z,3.2,3.08)]:
        if title=='Garden':
            garden_walk()
            for a,b in ((5.815,11.25),(14.45,19.96)):
                garden_window(a,b,z)
            box(teal,x,5.896,z-.211,w,2.878,.113)
            portal(x,z,w,h,y,pocket=True)
        # Cassette behind the room name conceals both leaves when open.
        box(teal,x,y+h+.967,z+.454,w+.399,2.048,.09)
        box(steel,x,y+h+1.924,z+.121,w+.399,.146,.737,.056)
        for s in (-1,1):
            box(teal,x+s*(w*.5+.126),y+(h+1.975)*.5,z+.128,.174,h+1.975,.688)
            box(cream,x+s*(w*.5+.109),y+h*.5,z+.461,.225,h,.083,.052)
            box(metal,x+s*(w*.5+.093),y+h*.5,z+.229,.118,h,.319,.04)
        box(cream,x,y+h+1.035,z-.281,w+.008,1.854,.21,.103)
        panel(teal,x,y+h+1.131,z-.399,w-.217,1.107,.115,.176)
        for j in (-1,1):
            bolt(x+j*(w*.5-.137),y+h+.384,z-.384)
        group(title+'Frame')
        for k in range(2):
            with orient(x,y+h*(.25+.50*k),z+.094+.24*k):
                box(steel,0,0,.007,w-.011,h*.5+.04,.121)
                panel(cream,0,0,-.055,w-.071,h*.5-.086,.041,.092)
                panel(sea,0,0,-.088,w-.246,h*.5-.236,.036,.161)
                if k==1:
                    panel(steel,0,-.12,-.104,w-.516,.623,.046,.21)
                    panel(glass,0,-.12,-.137,w-.652,.488,.035,.182)
                    for j in (-1,1):bolt(j*(w*.5-.287),.393,-.106)
                else:
                    vent(0,-.134,-.11,1.289,.35,3)
                    panel(orange,0,-.504,-.113,w-.457,.146,.029,.061)
                box(metal,0,.724,-.061,w-.159,.055,.061)
            group(title+'Leaf'+str(k))

def gallery_wall(side):
    # Recessed enamel friezes. Face the return trip from the tables and greenhouse.
    # Only the shallow bezel projects into the narrow cross-passage.
    garden=side>0
    with orient(side*13.22,2.72,4.27,pi):
        panel(steel,0,-1.46,0,12.38,.316,.086,.065)
        panel(cream,0,-1.352,-.038,12.32,.058,.028,.025)
        for s in (-1,1):
            panel(orange,s*4.462,0,0,3.32,.114,.042,.056)
            panel(cream,s*4.374,-.108,0,3.138,.042,.04,.021)
        panel(steel,0,0,0,5.64,1.982,.052,.395)
        panel(cream,0,0,-.021,5.562,1.904,.032,.363)
        panel(0x123a44 if garden else 0x542335,0,0,-.036,5.425,1.761,.02,.314)
        # Orbital paths and a small satellite on each side of the station emblem.
        for s in (-1,1):
            for i in range(2):
                line=[(s*(.76+t*1.778),(.39-.73*t+.14*sin(t*pi))*s+i*.099,-.047)
                    for t in seq(0,1,28)]
                pipe(copper if i else cream,line,.007 if i else .012,6)
            u=s*(1.52 if s<0 else 1.935)
            dot(orange if s<0 else sea,u,s*.109,-.051,.236 if s<0 else .345,.019,40)
            for dx,h,r in ((.61,.43,.072),(.89,-.49,.032),(-.27,-.542,.052)):
                dot(sun,u+s*dx*.82,s*h,-.047,r,.009,12)
            for h in (-.663,.663):bolt(2.513*s,h,-.047,.022)
        if garden:
            # A sprout emerging from the arc of the planet.
            pipe(cream,[(t,-.318-.473*t*t,-.051) for t in seq(-.827,.827,28)],.034)
            pipe(lime,[(0,-.299,-.052),(0,.121,-.052)],.034)
            for s in (-1,1):
                contour=[(.008,.042),(.144,.317),(.402,.505),(.661,.504),
                         (.591,.286),(.389,.081),(.209,.041)]
                strip([[(s*u,h+(.058 if s>0 else -.11),z) for u,h in contour]
                       for z in (-.045,-.07)],lime if s>0 else 0x5dbc76,False)
        else:
            # Coffee cup, saucer and steam, legible across the galley.
            hoop(cream,.421,-.156,-.052,.201,.039,True,n=28)
            panel(cream,-.067,-.182,-.052,.9,.657,.023,.27)
            panel(cream,-.067,.049,-.052,.9,.195,.025,.035)
            panel(orange,-.067,-.585,-.054,1.279,.091,.023,.045)
            for i in (-1,0,1):
                pipe(brass,[(i*.18-.067+.039*sin(t*tau),.251+t*.371,-.052)
                            for t in seq(0,1,14)],.021)

def room():
    decks()
    stern()
    access_doors()
    box(teal,0,3.59,14.2,40,7.2,.4)
    box(dark,0,.49,4.12,40,1.16,.24)
    for s in (-1,1):
        box(teal,s*20,3.35,2,.32,6.89,24)
        box(teal,s*13.48,3.73,4.12,13.2,7.46,.3)
        gallery_wall(s)
        with orient(s*19.848,0,0,s*pi/2):
            upper=(10.415,5.25) if s>0 else (9.07,7.751)  # clear the greenhouse partition
            for z,w in ((-6.37,5.536),(.35,6.136),upper):
                glazing(-z*s,2.389 if z<2 else 2.824,0,w,2.81)
        for z in (-9.59,-3.15,3.86,13.57):
            height=4.176 if z<4 else 4.528
            box(cream,s*19.62,height*.5,z,.42,height,.38,.09)
        box(teal,s*6.351,5.748,4.067,1.169,3.337,.216)
        box(cream,s*6.324,4.128,3.969,1.351,.326,.431,.065)
        box(cream,s*5.783,4.32,4.092,.624,.587,.534,.082)
    # Close the junction between the broad hangar glazing and the narrower upper deck.
    lip=[(5.86*sin(a),4.15+2.13*cos(a)) for a in seq(-pi/2,pi/2,56)]
    strip([[(x,h,z) for h,z in ((y,3.94),(y,4.14),(7.42,4.14),(7.42,3.94))] for x,y in lip],teal,False)
    pipe(cream,[(x,y,3.936) for x,y in lip],.116,12)
    pipe(orange,[(x,y+.042,3.827) for x,y in lip],.025,8)
    box(cream,6.87,2.08,3.927,.391,4.17,.54,.132)
    box(orange,6.87,2.97,3.927,.405,.224,.56,.07)
    # The museum retains its vestibule. The opposite side is open to the pad.
    box(teal,-10.6,3.208,-6.26,.4,6.456,7.52)
    box(teal,-6.85,2.118,.75,.38,4.276,6.5)
    # The museum wall steps across the barrel vault at the airlock. Carry
    # the cut ribs on a high ledger and fit the transom to the glass profile.
    box(cream,-10.773,6.222,-6.253,.618,.472,7.533,.086)
    box(teal,-10.809,6.008,-6.253,.51,.101,7.517,.038)
    for z in seq(-10,4,5)[1:3]:
        box(cream,-10.88,6.124,z,.553,.782,.502,.089)
        box(steel,-10.917,5.885,z,.509,.117,.522,.047)
    for u,h in ((-10.517,6.421),(-6.974,4.527)):
        box(cream,u,h*.5,-2.409,.383,h,.493,.065)
        box(orange,u,2.959,-2.409,.393,.145,.502,.028)
    top=[(u,4.04+2.808*sqrt(1-((u+13.38)/6.773)**2)) for u in seq(-10.745,-6.656,36)]
    strip([[(u,3.36,-2.737),(u,v,-2.737),(u,v,-2.624),(u,3.36,-2.624)] for u,v in top],cream,False)
    pipe(steel,[(u,v-.098,-2.606) for u,v in top],.098,10)
    portal(-8.74,-2.47,2.65,3.08,pocket=True)
    for z in (-2.02,.91,3.64):
        box(cream,-6.56,2.088,z,.34,4.176,.4,.081)
        box(orange,-6.54,2.97,z,.38,.224,.437,.07)
    with orient(-6.61,0,0,-pi/2):
        for u in (-.55,2.28):
            panel(steel,u,2.19,0,2.258,3.08,.166,.32)
            panel(sea,u,2.19,-.081,2.15,2.91,.116,.292)
            vent(u,1.224,-.158,1.64,.52)
            bar(u,3.176,-.158,1.393,.084)
            for j in (-1,1):
                for k in (-1,1):bolt(u+.983*j,2.15+1.17*k,-.145)
        for yy in (.35,.54,3.822):
            box(orange if yy==.54 else cream,.81,yy,-.064,6.02,.13,.26,.046)
    for j in range(2):
        with orient(-10.354,0,-4.445-3.431*j,-pi/2):
            panel(steel,0,2.21,0,2.55,2.94,.24,.35)
            panel(sea,0,2.21,-.105,2.38,2.79,.144,.31)
            # Fossil relief and a light bracket guide the visitor round the corner.
            for i,c in enumerate((steel,brass,teal)):
                dot(c,0,2.401,-.184-.03*i,.773-.051*i)
            wire(brass,[(cos(i*.29)*(.59-i*.011),2.401+sin(i*.29)*(.59-i*.011),-.298) for i in range(48)],.055)
            bar(0,1.292,-.191,1.3,.064)
    plant(-5.81,0,-1.69,1.45)
    box(cream,-6.812,4.176,-3,.743,.517,14.031,.106)
    for z in seq(-10,4,5)[3:-1]:
        box(cream,-7.042,4.423,z,.49,.811,.51,.078)
        box(steel,-7.082,4.253,z,.47,.114,.528,.045)
    # Suspended planters leave the cross aisle below clear.
    for x in (-4.965,17.33):
        for u in seq(-10,4.04,6)[2:6:2]:
            box(teal,x,4.921,u,1.464,.254,.487,.108)
            box(cream,x,4.851,u,1.49,.101,.515,.053)
            box(wood,x,5.043,u,1.339,.034,.411,.024)
            foliage(x,5.052,u,.335)
            for k in range(6):
                t=x+.208*k-.62
                vine(t,4.878,u-.149,.65+.792*sin(u+1.516*k+x)**4,k)
            for t in (-.48,.48):
                h=hangar_height(x+t)
                tube(brass,(x+t,4.98,u),(x+t,h-.124,u),.032)
                disc(metal,x+t,h-.109,u,.109,.174)
                disc(steel,x+t,h-.208,u,.064,.075)
                disc(steel,x+t,5.06,u,.103,.116)
    box(steel,-6.81,4.1,-2.97,1.241,.236,.572,.081)
    for i in range(4):vine(-6.44-i*.19,4.08,-3.18,.51+i*.17,-i)
    stairway()
    group("Promenade")
    with orient(pad_x,0,pad_z+.15):
        for w,h,c in [(3.16,.006,steel),(3.12,.011,brass),(3.043,.015,teal),(2.89,.02,white),(2.68,.024,teal),(2.415,.029,brass),(2.355,.033,sea)]:
            disc(c,0,h,-.15,w,.005,n=112)
        for i in range(56):
            a=tau*i/56
            with orient(2.78*sin(a),.024,-.15+2.78*cos(a),a):
                box(orange if i%7==0 else steel,0,0,0,.142 if i%7==0 else .019,.004,.148 if i%7==0 else .065)
                if i%7==0:box(sun,0,-.001,.186,.41,.014,.052,.009)
        for a in seq(0,tau,20)[:-1]:
            box(dark,1.89*sin(a),.038,-.15+1.89*cos(a),.058,.006,.058)
        hoist()
    group("Launch")
    # The two dynamic canvases sit just in front of their recessed glass.
    for x,y,z,w,h,angle,scale in [(-7.58,2.044,-9.403,5.04,3.024,pi,1),(kiosk_x,1.625,kiosk_z,2.1,1.275,kiosk_yaw,kiosk_scale)]:
        with orient(x,y*scale,z,angle,scale):
            panel(steel,0,0,.297,w+.482,h+.471,.445,.22)
            panel(orange,0,0,.176,w+.452,h+.445,.273,.213)
            panel(cream,0,0,.085,w+.427,h+.426,.195,.202)
            panel(teal,0,0,.015,w+.132,h+.132,.065,.06)
            panel(glass,0,0,.003,w+.036,h+.033,.05,.042)
            if x==kiosk_x:
                with orient(0,0,.52,pi):
                    panel(teal,0,0,-.025,2.274,1.425,.078,.18)
                    panel(steel,0,.011,-.064,1.998,1.112,.041,.114)
                    vent(0,.16,-.099,1.457,.47,6)
                    panel(orange,0,-.311,-.095,1.498,.089,.035,.039)
                    for i in (-1,1):
                        for j in (-1,1):bolt(i*.898,j*.419,-.082,.036)
                    pipe(rubber,[(0,-.513,-.081),(0,-.754,-.082),(0,-.973,.087)],.058,10)
            for side in (-1,1):
                bar(0,side*(h*.5+.126),-.031,w*.325,.049,led if side>0 else sun)
                for j in (-1,1):bolt(side*(w*.5+.136),j*h*.428,-.013,.034)
            d=h*.5+.211
            box(teal,0,-(d+y)/2,.226,w*.7,y-d,.491,.112)
            box(steel,0,-y+.093,.133,w*.83,.184,.881,.09)
            box(orange,0,-y+.225,.139,w*.756,.097,.63,.042)
            vent(0,-y+.379,-.022,w*.474,.187,3)
            box(cream,0,-d-.006,-.178,w*.69,.126,.461,.062)
            for i in range(5):
                disc(steel,w*(i-2)*.097,-d+.059,-.22,.074,.042)
                disc([red,brass,sea,led,juice][i],w*(i-2)*.097,-d+.089,-.22,.051,.026)
    # A low protective plinth faces the arrival lane beside the hatch.
    with orient(kiosk_x,0,kiosk_z,kiosk_yaw,scale=kiosk_scale):
        box(steel,0,.053,.113,2.67,.105,1.177,.219)
        outline(brass,0,.107,.113,2.535,1.082,.177,.018,True)
        bar(0,.054,-.493,.757,.031,led)
        for s in (-1,1):
            tube(steel,(s*.711,.527,.345),(s*.791,.513,.331),.092)
            pipe(copper,[(s*.69,.527,.345),(s*1.097,.457,.273),(s*1.126,.148,.182)],.058,9)
            disc(steel,s*1.126,.137,.182,.131,.097)
            disc(brass,s*1.126,.213,.182,.094,.066)
            for j in range(3):
                box(brass,s*(.621+.21*j),.117,-.279,.107,.019,.154,.021)
    group('Consoles')
def hoist():
    # The crane trolley and its crossrail hang from two bridge beams. All four
    # shoes sit under actual transverse ribs, never in the middle of the glass.
    za,zb=seq(-10,4.04,6)[4:6]
    za-=pad_z+.15
    zb-=pad_z+.15
    for s in (-1,1):
        x=s*4.04
        top=hangar_height(pad_x+x)
        for z in (za,zb):
            box(steel,x,top-.135,z,.588,.175,.383,.06)
            box(brass,x,top-.225,z,.472,.071,.325,.03)
            disc(steel,x,(top+5.61)/2,z,.097,top-6.005,n=16)
            disc(orange,x,top-.315,z,.157,.117,n=20)
            disc(brass,x,5.953,z,.151,.118,n=20)
            panel(steel,x,5.794,z,.417,.349,.398,.085)
            bolt(x,5.796,z-.206,.073)
        box(steel,x,5.808,(za+zb)/2,.21,.225,zb-za,.037)
        box(brass,x,5.681,(za+zb)/2,.273,.074,zb-za,.035)
        path=[(s*(2.62+1.42*cos(a)),1.42-1.42*sin(a)) for a in seq(0,pi/2,20)]+[(0,0)]
        for c,y,r in [(steel,5.784,.145),(brass,5.646,.098)]:
            pipe(c,[(a,y,b) for a,b in path],r,12)
        panel(brass,s*1.786,5.675,-.02,2.014,.331,.426,.078)
        for j in range(5):bolt(s*(1+j*.385),5.675,-.237,.034)
        for x in (s*.443,s*.804):
            dot(steel,x,5.876,0,.172,.506)
            dot(metal,x,5.876,-.256,.123,.026)
            bolt(x,5.876,-.264,.051)
    panel(rubber,0,5.694,0,1.345,.661,.821,.141)
    panel(brass,0,5.74,0,1.22,.627,.848,.129)
    for back in (0,pi):
        with orient(0,0,0,back):
            panel(orange,0,5.736,-.446,.948,.421,.099,.079)
            bar(0,5.738,-.507,.587,.089)
            for s in (-1,1):
                for k in (-1,1):bolt(.51*s,5.735+.173*k,-.422,.035)
    for h,c,r,d in [(5.41,steel,.395,.178),(5.297,metal,.174,.199),(5.169,brass,.32,.151),(5.068,dark,.18,.098)]:
        disc(c,0,h,0,r,d)
    # Jaws held open with clearance for the cabin to rise before flying out.
    for s in (-1,1):
        points=[(.158,5.161),(.491,4.934),(.487,4.708),(.364,4.571)]
        for j,((a,b),(u,v)) in enumerate(zip(points,points[1:])):
            m=.079/((u-a)**2+(v-b)**2)**.5
            strip([[(s*(x+t*(b-v)),y-t*(a-u),z) for t,z in ((-m,-.083),(m,-.083),(m,.083),(-m,.083))] for x,y in ((a,b),(u,v))],brass,False)
            if j==0:
                for f in (.29,.52):tube(rubber,(s*lerp(a,u,f),lerp(b,v,f),0),(s*lerp(a,u,f+.119),lerp(b,v,f+.119),0),.11,n=8)
        for x,y in points:
            dot(brass,x*s,y,0,.103,.2)
            for k in (-1,1):dot(steel,x*s,y,.109*k,.061,.028)
            bolt(x*s,y,-.126,.032)
        box(rubber,s*.304,4.597,0,.062,.168,.17,.023)
        # Recessed ceramic plates under the lift jets and a guide ring per foot.
        for end in (-1,1):
            x,z=s*1.28,end*1.49-.15
            hoop(brass,x,.043,z,.417,.012,n=40)
            x,z=s*.66,end*.84-.15
            disc(steel,x,.039,z,.342,.014)
            hoop(metal,x,.047,z,.304,.009,n=32)
            for k in range(-2,3):
                box(rubber,x,.048,z+k*.088,.498-.027*k*k,.008,.046)

def puffin():
    # Local +Z is forward. One hull mesh on both the ice and the station.
    # The second UV channel stores the movement of each landing-gear part.
    stow=[]
    @contextmanager
    def retract(inward,up):
        first=len(pieces)
        yield
        stow.append((first,len(pieces),inward,up))

    def shape(c,rows,k=.67):
        strip([[(w*power(cos(t),k),h,z+d*power(sin(t),k)) for t in seq(0,tau,72)[:-1]] for h,w,d,z in rows],c)
    shape(teal,[(.47,.852,1.246,0),(.598,1.266,1.66,.022),(.74,1.412,1.875,0)])
    shape(steel,[(.628,1.351,1.773,.01),(.658,1.396,1.833,.011),(.684,1.407,1.86,.013)])
    shape(orange,[(.66,1.37,1.824,.022),(.77,1.489,1.951,0),(.988,1.579,2.04,0),(1.558,1.614,2.123,0),(1.748,1.566,2.088,0),(2.27,1.479,1.91,0),(2.64,1.304,1.624,-.04),(2.831,1.101,1.358,-.073),(2.908,.872,1.19,-.093),(2.94,.58,.912,-.093)])
    belt=[(1,1.585,2.057,0),(1.038,1.611,2.094,0),(1.472,1.637,2.146,0),(1.54,1.62,2.129,0)]
    shape(cream,belt)
    for y,r,d in [(1.016,1.607,2.093),(1.508,1.635,2.145),(.816,1.519,1.989)]:
        pipe(shell,[(r*power(cos(t),.67),y,d*power(sin(t),.67)) for t in seq(0,tau,86)[:-1]],.012,6,True)
    # Continuous double-curved smoked windshield and inset gasket.
    def screen(t,f,o=0):
        a=t*(1.154-.18*f)
        y=1.632+1.063*f-.052*t*t
        w=1.674-.084*f-.19*f**4
        d=2.221-.181*f-.315*f**3
        return ((w+o)*power(sin(a),.709),y,(d+o)*power(cos(a),.64))
    def rounded(t,f):return t*(1-.103*abs(2*f-1)**6)
    strip([[screen(rounded(t,f),f,o) for t in seq(-1,1,56)] for o in (.008,-.115) for f in (seq(0,1,24) if o>0 else seq(1,0,24))],glass,True,True)
    for o,r,c in [(-.024,.064,cream),(.018,.048,rubber),(.057,.014,metal)]:
        pts=[(t,0) for t in seq(-1,1,48)[:-1]]+[(1,t) for t in seq(0,1,20)[:-1]]+[(t,1) for t in seq(1,-1,48)[:-1]]+[(-1,t) for t in seq(1,0,20)[:-1]]
        pipe(c,[screen(rounded(t,f),f,o) for t,f in pts],r,10,True)

    # Swept paintwork follows the curvature of the ceramic nose band.
    for l,r,c in [(-.294,.21,orange),(.245,.296,orange),(-.374,-.328,sea)]:
        rows=[]
        for h,w,d,_ in belt:
            edge=l+(h-1.27)*.38
            sides=seq(edge,edge+r-l,10)
            rows.append([(x,h,d*(1-(abs(x)/w)**(2/.67))**(.67/2)+t)
                         for xs,t in [(sides,.011),(sides[::-1],-.022)] for x in xs])
        strip(rows,c,False)
    with orient(0,0,0,pi):
        # The two-leaf insignia matches the crew backpack.
        for c,z,r in [(metal,-2.155,.17),(teal,-2.177,.146)]:dot(c,0,1.259,z,r,.035,32)
        for s in (-1,1):
            oval(cream,s*.046,1.276,-2.197,.122,.061,.018,s*.676)
        tube(cream,(0,1.175,-2.198),(0,1.25,-2.198),.011,n=8)
        vent(0,.86,-2.012,.774,.159,2)
        for s in (-1,1):
            with orient(s*.985,1.275,-1.962,-s*.486):
                for w,h,z,c in ((.718,.429,0,bronze),(.643,.39,-.037,metal),(.59,.349,-.08,dark),(.511,.274,-.118,brass)):
                    panel(c,0,0,z,w,h,.13,h*.48)
                for j in range(3):panel(sun,.135*(j-1),0,-.19,.092,.19,.067,.043)
                for j in (-1,1):bolt(.305*j,0,-.094,.022)
                panel(steel,0,-.4,.119,.395,.112,.233,.05)
                bar(0,-.4,.014,.194,.044,led)

    # Roof air intake and recessed ring sized to the overhead recovery jaws.
    box(cream,0,2.852,-.21,1.923,.264,1.817,.374)
    box(orange,0,2.972,-.24,1.597,.25,1.683,.346)
    with orient(0,0,0,pi):
        vent(0,2.979,-.606,.818,.143,2)
        for s in (-1,1):bolt(.556*s,2.98,-.599,.038)
    disc(rubber,0,3.1,-.15,.368,.039)
    disc(metal,0,3.126,-.15,.318,.053)
    disc(steel,0,3.191,-.15,.157,.117)
    disc(brass,0,3.248,-.15,.235,.071)
    disc(dark,0,3.283,-.15,.185,.013)
    hoop(led,0,3.289,-.15,.13,.012,n=32)

    for s in (-1,1):
        # Pressure-door coaming meets the curved shell at the lintel too.
        with orient(s*1.611,0,-.09,-s*pi/2):
            for w,h,z,d,c in [(1.507,1.906,.232,.42,orange),(1.445,1.864,.105,.195,cream),(1.313,1.731,.006,.164,rubber),(1.228,1.653,-.035,.161,metal),(1.162,1.578,-.081,.161,cream)]:
                panel(c,0,1.694,z,w,h,d,min(.278,w/4))
            outline(bronze,0,1.694,-.168,1.069,1.471,.217,.014)
            for w,h,z,c in [(.751,.561,-.154,steel),(.679,.498,-.196,glass)]:
                panel(c,0,2.073,z,w,h,.079,.112)
            outline(metal,0,2.073,-.205,.692,.513,.112,.016)
            # Folded orange safety handle, pressure telltale and two barrel hinges.
            pipe(orange,bez([(-.384,1.226,-.157),(-.384,1.021,-.354),(-.384,1.764,-.351),(-.384,1.571,-.156)]),.037,10)
            for y in (1.226,1.571):dot(steel,-.384,y,-.179,.067,.045,12)
            for y in (1.181,2.122):
                panel(steel,-.564,y,-.145,.175,.188,.065,.035)
                disc(metal,-.55,y,-.179,.054,.232,n=12)
                disc(orange,-.55,y,-.179,.059,.069,n=12)
            for c,z,r in [(steel,-.17,.207),(metal,-.226,.159),(teal,-.269,.115)]:
                dot(c,.226,1.321,z,r,.079 if c==steel else .065)
            bar(.226,1.321,-.302,.093,.033,led)
            for j in (-1,1):
                bolt(.355*j,1.074,-.162,.022)
                bolt(.355*j,2.32,-.162,.022)
            # Twin open treads on cantilever struts, no floating steps.
            for j in range(2):
                y=.301+.268*j
                z=-.335+.219*j
                with retract(.922-.219*j,.566-.18*j):
                    box(steel,0,y,z,.878,.096,.312,.048)
                    box(brass,0,y+.051,z,.8,.022,.263,.019)
                    for k in (-1,0,1):box(rubber,0,y+.064,z+k*.066,.672,.009,.031)
                    for k in (-1,1):
                        tube(metal,(k*.349,y-.014,z-.033),(k*.349,y+.313,z+.21),.049,n=10)
                        dot(brass,k*.349,y-.002,z-.157,.032,.026,10)
            panel(steel,0,.792,.055,1.014,.139,.221,.058)
            bar(0,.792,-.04,.527,.038,led)
        # Gear geometry shares the ice probes at ±1.28 by ±1.49.
        for t in (-1,1):
            a=V((s*1.032,.803,t*1.236));b=V((s*1.28,.17,t*1.49))
            tube(steel,a,a.lerp(b,.335),.247,.196,n=20)
            tube(orange,a.lerp(b,.222),a.lerp(b,.374),.22,.202,n=20)
            with retract(.176,.426):
                tube(metal,a.lerp(b,.278),a.lerp(b,.85),.137,n=20)
                tube(rubber,a.lerp(b,.393),a.lerp(b,.493),.154,n=20)
            with retract(.338,.764):
                tube(steel,a.lerp(b,.731),b,.221,.247,n=20)
                for y,c,r,h in [(.069,rubber,.341,.12),(.147,brass,.32,.135),(.23,metal,.246,.063)]:
                    disc(c,b.x,y,b.z,r,h,r*.922)
                for k in range(10):
                    u=k*tau/10
                    with orient(b.x+.314*sin(u),.134,b.z+.314*cos(u),u):box(steel,0,0,0,.05,.087,.02)
            # Lift-jet centre (±0.66, 0.355, ±0.84), axis down.
            x,z=s*.66,t*.84
            lathe(steel,x,0,z,[(.337,.237),(.351,.262),(.54,.323),(.684,.278)])
            disc(teal,x,.334,z,.21,.024)
            hoop(led,x,.323,z,.169,.015,n=24)
        # Compact swept nacelles bookend the cabin and carry marker lights.
        x=s*1.05
        rows=[(1.02,-1.431,.87,1.01),(1.223,-1.548,1.031,1.156),(2.233,-1.597,1.047,1.129),(2.52,-1.623,.942,1.015),(2.677,-1.649,.744,.756),(2.702,-1.649,.635,.624)]
        strip([[(x+u,y,z+v) for u,v in rect(w,d,.24,6)] for y,z,w,d in rows],cream)
        with orient(s*1.557,1.82,-1.441,-s*pi/2):
            panel(orange,0,0,-.016,.562,.886,.111,.16)
            vent(0,-.062,-.08,.361,.422,4)
            bar(0,.269,-.076,.215,.066,0x1ff4242 if s<0 else 0x14effaf)
        # Four axial engines. The old vertical cylinders covered their own exits.
        for y in (1.27,2.2):
            lathe(orange,x,y,-2, [(-.48,.385),(-.21,.448),(.141,.446),(.19,.421),(.212,.384)],36,True)
            lathe(steel,x,y,-2,[(.171,.395),(.215,.409),(.331,.369),(.424,.331),(.483,.344),(.493,.321),(.481,.274),(.317,.212)],36,True)
            hoop(metal,x,y,-2.238,.394,.021,True,36)
            hoop(brass,x,y,-2.417,.334,.017,True,36)
            dot(dark,x,y,-2.327,.216,.051,32)
            hoop(led,x,y,-2.381,.221,.025,True,36)
            dot(led,x,y,-2.359,.155,.017,28)
            for k in range(8):
                a=tau*k/8
                bolt(x+.415*cos(a),y+.415*sin(a),-2.181,.022)
    panel(steel,0,1.554,-2.128,1.093,.952,.14,.219)
    panel(cream,0,1.554,-2.204,1.018,.868,.075,.187)
    vent(0,1.61,-2.249,.761,.368)
    for s in (-1,1):bar(s*.254,1.292,-2.253,.227,.05,0x1ff4428)

    offsets=np.cumsum([0]+[len(vs) for vs,_,_,_ in pieces])
    obj=group('Tender')
    data=obj.data
    travel=np.zeros((len(data.vertices),2),dtype='f')
    for start,end,dx,dy in stow:
        travel[offsets[start]:offsets[end]]=(dx,dy)
    ids=np.empty(len(data.loops),dtype='i')
    data.loops.foreach_get('vertex_index',ids)
    data.uv_layers.new(name='Retract').data.foreach_set('uv',travel[ids].ravel())
    return obj

def cushion(c,x,y,z,w,h,d,r):
    # Weld the six rounded faces so both crown and corners have continuous normals.
    size=(w/2,h/2,d/2)
    def samples(a):
        return [f*(a-r)+t*r for f,t in [(-1,-1),(-1,-.66),(-1,-.31),(-1,0),
                (-.5,0),(0,0),(.5,0),(1,0),(1,.31),(1,.66),(1,1)]]
    axes=[samples(a) for a in size]
    last=len(axes[0])-1
    ids={};vs=[];fs=[]
    def point(key):
        if key not in ids:
            p=V(tuple(axis[k] for axis,k in zip(axes,key)))
            q=V(tuple(max(r-a,min(a-r,v)) for a,v in zip(size,p)))
            u=q+(p-q).normalized()*r
            ids[key]=len(vs)
            vs.append((x+u.x,y+u.y,z+u.z))
        return ids[key]
    for side in range(3):
        for k in (0,last):
            for i in range(last):
                for j in range(last):
                    face=[]
                    for a,b in [(i,j),(i+1,j),(i+1,j+1),(i,j+1)]:
                        key=(k,a,b)
                        face.append(point(key[side:]+key[:side]))
                    fs.append(face)
    mesh(vs,fs,0xd000000|(c&0xffffff),True)

def sofa(x,y,z,w,c):
    # A single upholstered shell with a recessed base and an inset bench cushion.
    shade=0xb84513 if c==leather else 0x902551
    box(steel,x,y+.066,z,w-.12,.132,.878,.11)
    box(dark,x,y+.181,z,w+.026,.238,1.024,.117)
    box(bronze,x,y+.222,z,w+.034,.041,1.036,.119)
    cushion(shade,x,y+.299,z,w+.094,.141,1.072,.065)
    cushion(c,x,y+.399,z-.155,w-.273,.202,.806,.096)
    cushion(c,x,y+.688,z+.371,w+.107,.834,.458,.192)
    for side in (-1,1):
        cushion(c,x+side*(w/2-.038),y+.512,z-.074,.265,.516,.977,.123)
def lounge():
    y=1.08
    # Two real openings into the neighbouring rooms. The left one stops before the WC.
    for s in (-1,1):
        x=s*5.75
        z0=7.238 if s<0 else garden_z+.31;z1=11.37 if s<0 else 13.27
        box(teal,x,1.716,10.25,.32,1.298,7.5)
        box(teal,x,4.369,10.25,.32,.388,7.5)
        for a,b in ((6.5,z0),(z1,14)):
            box(teal,x,3.27,(a+b)*.5,.322,1.839,b-a)
        with orient(x,0,(z0+z1)/2,s*pi/2):
            w=z1-z0
            for h in (2.367,4.186):
                box(cream,0,h,0,w+.19,.119,.441,.047)
                box(bronze,0,h-.079,0,w+.139,.056,.406,.022)
            for u in (-w*.5,w*.5):
                box(cream,u,3.26,0,.124,1.864,.41,.05)
            for i in range(1,round(w/2)):
                box(steel,-w*.5+i*w/round(w/2),3.26,0,.079,1.787,.269,.034)
            for i in (-1,1):vent(i*w*.252,1.744,-.159,w*.383,.386)
        plant(x*.88,y,6.94)
    portal(0,6.46,10.68,4.347,y,1.274)
    box(cream,0,6.375,6.49,11.36,.753,.56,.245,True)
    panel(steel,0,6.202,6.192,3.937,.68,.184,.246)
    panel(teal,0,6.202,6.091,3.816,.593,.052,.225)
    for s in (-1,1):dot(sun,1.669*s,6.201,6.054,.062)
    for u in (-4.183,4.183):
        box(teal,u,5.64,6.042,1.361,.254,.591,.081)
        box(cream,u,5.598,6.042,1.372,.046,.601,.019)
        for i in (-1,1):foliage(u+.301*i,5.754,5.981,.52)
        for j in range(4):vine(u+.322*j-.48,5.713,5.768,.496+.218*(j%3),j)
    box(navy,0,3.77,14.003,11.55,5.42,.24)
    for i in range(-3,4):
        panel(0x293b44,i*1.65,3.72,13.85,1.626,5.23,.13,.09)
        panel(0x182d34,i*1.65,1.737,13.76,1.621,1.27,.062,.064)
        for s in (-1,1):bolt(i*1.65+.693*s,2.231,13.731)
    glazing(3.8,3.934,13.701,3.181,2.303)
    for xx in (-4.55,-1.856):
        panel(steel,xx,3.29,13.715,.257,2.867,.177,.12)
        panel(sun,xx,3.292,13.588,.094,1.152,.083,.042)
    for xx in (-4.88,4.97):plant(xx,1.08,11.48,1.42)
    for x in (-3.657,3.657):
        box(cream,x,5.411,13.451,2.026,.257,.768,.103)
        box(teal,x,5.417,13.44,2.037,.052,.784,.022)
        for k in (-1,1):
            box(steel,x+k*.656,5.363,13.736,.13,.48,.326,.047)
        for k in range(4):
            u=x+(k-1.5)*.412
            vine(u,5.446,13.072,.53+.341*sin(u*3)**2,u)
    sofa(3.45,y,12.511,3.045,leather)
    sofa(-4.45,y,9.74,1.418,pink)
    panel(navy,.157,3.314,13.764,3.41,1.819,.317,.18)
    panel(steel,.157,3.314,13.612,3.59,1.961,.21,.235)
    panel(0x151c28,.157,3.314,13.513,3.463,1.823,.156,.168)
    for j in range(2):
        h=2.507+j*.809
        box(wood,.16,h,13.267,3.29,.079,.513,.031)
        box(steel,.16,h+.746,13.45,3.109,.133,.218,.034)
        bar(.16,h+.746,13.37,2.94,.04)
        for k in range(5):
            u=-1.12+k*.623
            if (k+j)%3==0:
                for i in range(3):
                    w=.143+.036*i;ht=.366+.076*i+.037*j
                    xx=u+(i-1)*.201
                    panel((orange,blue,wine,brass,teal)[(k+i)%5],xx,h+.04+ht/2,13.247,w,ht,.31,.023)
                    panel(stitch,xx,h+.15,13.094,w-.025,.027,.011,.005)
                    panel(cream,xx,h+.222,13.094,w-.064,.061,.012,.005)
            elif k==4:
                for i in range(3):panel((brass,sea,orange)[(i+j)%3],u,h+.107+.136*i,13.274,.524,.136,.34,.022)
            else:
                panel((blue,orange,purple,wine)[(k+j)%4],u,h+.302,13.228,.569,.526,.311,.034)
                outline(brass,u,h+.311,13.065,.503,.465,.036,.01)
                for i in range(3):
                    dot((cream,brass,red)[i],u+(i-1)*.124,h+.307+.092*(i%2),13.064,.073,.022,6 if (k+j)%2 else 18)
    disc(steel,1.31,1.126,12.54,.272,.092)
    disc(wood,1.31,1.754,12.54,.41)
    disc(steel,1.31,1.427,12.54,.081,.65)
    disc(brass,1.31,1.819,12.54,.154)
    tube(brass,(1.31,1.783,12.54),(1.31,2.41,12.54),.034)
    lathe(sun,1.31,2.361,12.54,[(.4*sin(t),.408*cos(t)) for t in seq(0,1.56,12)])
    hoop(brass,1.31,2.361,12.54,.411,.021)
    z=9.35
    lathe(carpet,0,y,z,[(0,2.433),(.016,2.44),(.027,2.415)],84,aspect=1.274)
    for k in (2.301,2.375):hoop(0x4cb7552,0,1.107,z,k,.008,aspect=1.274,n=96)
    for s in (-1,1):
        for a in (-1,1):
            u=s*.697;v=z+a*1.396
            tube(teal,(u,1.113,v),(u*.77,1.874,z+a*1.155),.163,.224,n=20)
            disc(dark,u,1.165,v,.184,.11)
            disc(metal,u,1.216,v,.175,.026)
            tube(sun,(u*1.21,1.246,v),(u*1.122,1.608,z+a*1.265),.034)
    for yy,w,h,d,c in [(1.717,2.031,.18,3.54,teal),(1.782,2.127,.097,3.601,bronze),(1.879,2.152,.219,3.634,cream),(1.989,2,.022,3.461,ice)]:
        box(c,0,yy,z,w,h,d,.221)
    for s in (-1,1):
        box(cream,s*1.026,2.036,z,.127,.105,3.49,.06)
        box(led,s*.965,2.081,z,.031,.026,3.43,.014)
        for i in (-1,1):
            box(cream,i*.668,2.036,z+s*1.75,.755,.106,.122,.055)
            box(led,i*.668,2.083,z+s*1.695,.7,.025,.035,.012)
        panel(dark,0,1.883,z+s*1.814,.61,.126,.04,.05)
        hoop(red,0,2.003,z+s*1.31,.296,.009)
        with orient(0,1.88,z+s*1.816,pi if s>0 else 0):
            for u in (-.64,.64):vent(u,0,0,.372,.092,2)
        with orient(s*1.081,1.862,z,-s*pi/2):
            for k in (-1,1):vent(k*1.196,0,0,.49,.106,2)
            panel(orange,0,-.009,0,1.668,.148,.015,.071)
            bar(0,0,-.024,.825,.022,led)
        for j in range(7):
            disc(steel,1.035*s,2.089,z-1.368+j*.456,.014,.006,n=8)
    box(red,0,2.003,z,1.92,.006,.018)
    hoop(red,0,2.003,z,.295,.009)
    hoop(copper,0,4.618,z,1.348,.089,n=96)
    hoop(neon,0,4.589,z,1.35,.081,n=96)
    hoop(0x1ffdbdf,0,4.558,z,1.292,.026,n=96)
    # Two triangular bridles, each attached to a collar on an opaque roof rib.
    for s in (-1,1):
        u=s*1.108
        v=(4.04+14)*.5
        foot=(u,6.331,v)
        disc(steel,u,6.441,v,.096,.259)
        disc(brass,u,6.322,v,.113,.051)
        for side in (-1,1):
            socket=(u,4.691,z+side*.768)
            tube(steel,socket,foot,.015)
            disc(copper,*socket,.075,.108,n=16)
    # Checkers
    x,z=3.85,9
    for i in (-1,1):
        # Recess the legs so the players' boots can pass them from the aisle.
        for j in (-1,1): box(dark,x+.47*i,1.466,z+.248*j,.11,.772,.11,.03)
        box(dark,x,1.14,z+i*1.10,.713,.12,.446,.096)
        box(steel,x,1.286,z+i*1.10,.817,.25,.537,.126)
        cushion(leather,x,1.449,z+i*1.10,.92,.212,.602,.104)
    box(wood,x,1.862,z,1.33,.12,1.33,.1)
    box(brass,x,1.922,z,1.188,.016,1.188,.02)
    for i in range(8):
        for j in range(8): box(cream if (i+j)%2 else teal,x+(i-3.5)*.145,1.936,z+(j-3.5)*.145,.145,.012,.145)
    outline(bronze,x,1.936,z,1.224,1.224,.044,.015,True)
    # Numbered double / triple board, normalized radius .48
    x,y,z=-3,2.78,13.635
    panel(0x4323c4b,x,y,z+.139,1.624,1.638,.129,.217)
    outline(bronze,x,y,z+.062,1.513,1.523,.181,.014)
    dot(brass,x,y,z+.072,.639,.132,64)
    dot(dark,x,y,z+.018,.617,.038,64)
    for i in range(20):
        t=pi*.1*i
        for a,b,c in [(.05,.273,cream if i%2 else navy),(.273,.296,red if not i%2 else green),(.296,.453,cream if i%2 else navy),(.453,.48,red if not i%2 else green)]:
            for j in range(4):
                u=t+(j-2)*pi/40
                v=u+pi/40
                strip([[(x+sin(q)*r,y+cos(q)*r,z+h) for r,q in [(a,u),(a,v),(b,v),(b,u)]] for h in [0,-.01]],c,False)
    dot(green,x,y,z-.009,.05,.02)
    dot(red,x,y,z-.021,.02,.013)
    hoop(copper,x,y,z+.013,.625,.029,True)
    for i in range(20):
        a=(i+.5)*pi/10
        tube(bronze,(x+.05*sin(a),y+.05*cos(a),z-.011),(x+.484*sin(a),y+.484*cos(a),z-.011),.0026,n=5)
    # The practice rack sits below the target and out of the throwing arc.
    box(wood,x,1.832,13.644,1.403,.096,.381,.041)
    for s in (-1,1):
        for k in range(3):
            u=x+s*(.177+.162*k)
            disc(metal,u,1.887,13.554,.043,.022,n=12)
            disc(bronze,u,1.962,13.554,.015,.153,n=10)
            with orient(u,2.045,13.554,.29*k):
                for a in (0,pi/2):
                    with orient(0,0,0,a):
                        box(orange if s>0 else sea,0,0,0,.072,.097,.009,.007)
    box(brass,x,1.087,10.68,1.52,.012,.046)
    group("Club")

def cup(x,y,z,c=orange):
    lathe(c,x,y,z,[(0,.079),(.021,.092),(.184,.099),(.193,.096),(.194,.081),(.057,.076)],18)
    disc(0x40231d,x,y+.16,z,.083,.007,n=16)
    pipe(c,bez([(x+.062,y+.18,z),(x+.224,y+.184,z),(x+.211,y+.017,z),(x+.076,y+.039,z)],12),.014)
    hoop(cream,x,y+.19,z,.093,.006,n=20)

def kitchen():
    glazing(-13.178,4.491,13.959,9.582,1.637)
    # Metal pocket shutter slides into the housing above the opening.
    for x in (-7.86,-5.89):box(cream,x,3.25,12.87,.18,4.43,2.37)
    panel(cream,-6.87,4.626,11.622,2.121,2.512,.138,.152)
    panel(steel,-6.87,4.622,12.052,2.058,2.471,.139,.117)
    box(teal,-6.87,5.862,11.814,2.059,.093,.563,.052)
    box(cream,-6.87,4.087,12.992,1.803,.172,1.802,.091)
    disc(sun,-6.87,3.993,12.913,.244,.044)
    for x in (-7.74,-6):
        panel(teal,x,2.25,11.81,.35,2.42,.31,.079)
        panel(metal,x,2.25,11.621,.101,2.4,.07,.044)
        for h in (1.29,3.18):bolt(x,h,11.586)
    panel(cream,-6.87,2.724,13.87,1.973,3.29,.16,.27)
    outline(steel,-6.87,2.731,13.779,1.774,3.13,.245,.029)
    bar(-6.87,3.401,13.754,1.22)
    lathe(white,-6.87,1.08,13.267,[(0,.251),(.117,.195),(.226,.201),(.409,.331),(.478,.34),(.502,.297),(.365,.201),(.289,.154)],28,aspect=1.195)
    disc(floor,-6.87,1.409,13.267,.171,.052)
    hoop(white,-6.87,1.591,13.206,.311,.044,aspect=1.16)
    panel(white,-6.87,1.76,13.66,.6,.79,.29)
    panel(steel,-6.87,2.127,13.507,.271,.098,.037,.043)
    with orient(-7.751,1.08,12.523,-pi/2):
        box(steel,0,.628,-.057,.546,.493,.199,.07)
        lathe(white,0,.818,-.196,[(0,.131),(.105,.242),(.143,.258),(.154,.209),(.053,.126)],28,aspect=.78)
        pipe(metal,[(0,.858,-.019),(0,1.148,-.019),(0,1.148,-.188),(0,1.101,-.188)],.022)
        panel(cream,0,1.611,-.023,.487,.734,.118,.095)
        panel(metal,0,1.611,-.086,.403,.621,.042,.082)
    panel(steel,-6.13,2.26,11.992,.216,.372,.122,.046)
    panel(steel,-6.073,2.26,11.537,.202,.466,.132,.048)
    dot(juice,-6.073,2.26,11.461,.071,.042)
    dot(amber,-6.13,2.26,12.071,.081,.061)
    bar(-6.87,3.573,11.548,1.212,.069,led)
    vent(-6.87,4.67,11.574,1.53,.376)
    x=-16.7
    box(dark,x,1.122,13.239,1.252,.084,.943,.079)
    panel(steel,x,2.266,13.282,1.4,2.363,1.066,.223)
    for y,h in [(1.8,1.44),(2.97,.86)]:
        panel(0x94d8b7,x,y,13.032,1.36,h-.02,.823,.172)
        panel(metal,x+.301,y+.166,12.578,.428,.067,.092,.032)
        for u in (-.152,.152):bolt(x+.301+u,y+.17,12.534,.017)
    panel(cream,-16.931,2.788,12.609,.262,.381,.046,.017)
    panel(wine,-16.928,2.792,12.584,.206,.282,.018,.007)
    for dx,h,c in [(-.447,3.211,brass),(-.207,3.165,teal),(.016,3.02,red),(.206,2.862,orange),(.402,2.897,blue)]:
        dot(c,x+dx,h,12.599,.077,.064,8)
    # Continuous sealed service splashback for the sink, hob and powered appliances.
    panel(cream,-12.28,2.716,13.829,7.221,1.371,.324,.093)
    panel(sea,-12.28,2.711,13.654,7.122,1.221,.077,.073)
    for x in (-14.326,-9.441):
        panel(steel,x,2.365,13.586,.248,.279,.113,.039)
        dot(cream,x,2.376,13.503,.069,.069)
        pipe(rubber,bez([(x,2.376,13.472),(x,2.187,13.241),(x-.12,2.153,13.14),(x-.35,2.179,13.115)]),.019)
    for i in range(6):
        x=-15.28+i*1.2
        if i==2:
            # Form a deep, rounded basin in the worktop itself. Its underside clears the top drawer.
            box(teal,x,1.47,13.11,1.199,.78,1.18,.07)
            profile=[(1.819,1.135,1.244,.074,13.11),(1.998,1.19,1.329,.051,13.11),
                     (2.052,1.2,1.34,.045,13.11),(2.075,1.16,1.297,.029,13.11),
                     (2.075,1.034,.752,.153,13),(2.068,.945,.661,.136,13),
                     (1.936,.919,.632,.138,13),(1.888,.854,.571,.106,13),
                     (1.871,.786,.534,.091,13)]
            strip([[(x+a,h,z+b) for a,b in rect(w,d,r,5)] for h,w,d,r,z in profile],white)
        else:
            box(teal,x,1.54,13.11,1.199,.92,1.18,.07)
            box(white,x,2.03,13.11,1.2,.09,1.34,.045)
        for j in range(3):
            panel(orange,x,1.284+.281*j,12.496,1.154,.264,.113,.039)
            panel(metal,x,1.324+.281*j,12.405,.451,.043,.071,.021)
        box(steel,x,1.958,12.472,1.194,.058,.07)
    # Countertop oven with a dark glass door, hinge, display and twin selectors.
    panel(cream,-10.33,2.436,13,1.16,.724,.82,.11)
    panel(steel,-10.43,2.436,12.565,.873,.563,.058,.061)
    panel(glass,-10.457,2.436,12.52,.744,.437,.062,.05)
    for h in (2.256,2.587):dot(metal,-10.031,h,12.523,.028,.091)
    panel(metal,-10.031,2.421,12.474,.057,.388,.088,.027)
    for y in (2.301,2.486):
        dot(teal,-9.884,y,12.561,.084,.088)
        dot(metal,-9.884,y,12.492,.066,.089)
        dot(amber,-9.856,y+.027,12.441,.01)
    panel(dark,-9.875,2.642,12.571,.164,.095,.065,.024)
    for k in range(3):panel(led,-9.921+.043*k,2.642,12.536,.024,.046,.012,.009)
    panel(dark,-14.88,2.516,13,.813,.887,.577,.073)
    panel(metal,-14.88,2.826,12.78,.85,.29,.44,.101)
    box(metal,-14.88,2.142,12.724,.866,.095,.78,.046)
    for i in range(6):box(steel,-15.194+.122*i,2.194,12.535,.053,.015,.302)
    for x in (-15.073,-14.68):
        disc(steel,x,2.662,12.64,.097,.152)
        disc(metal,x,2.567,12.64,.057,.07)
        dot(steel,x,2.828,12.532,.088,.074)
        dot(sun,x,2.829,12.492,.048,.023)
        cup(x,2.199,12.594,orange if x<-15 else cream)
    for k in range(3):
        x=-14.103+.273*k
        disc((brass,teal,cream)[k],x,2.218,12.977,.122,.286)
        disc(steel,x,2.389,12.977,.126,.059)
    disc(metal,-12.88,1.873,13,.076,.013)
    for i in range(5):disc(steel,-12.88+.044*sin(i*tau/5),1.88,13+.044*cos(i*tau/5),.009,.005,n=7)
    outline(metal,-12.88,2.081,13,.998,.718,.144,.018,True)
    disc(steel,-12.88,2.094,13.484,.058,.059)
    pipe(metal,bez([(-12.88,2.089,13.484),(-12.88,2.83,13.439),(-12.758,2.641,12.941),(-12.758,2.403,12.941)],16),.032)
    disc(steel,-12.758,2.415,12.941,.043,.058,n=16)
    for s in (-1,1):
        disc(metal,-12.88+.272*s,2.145,13.472,.067,.152)
        disc(red if s<0 else blue,-12.88+.272*s,2.224,13.472,.039,.014)
    box(dark,-11.562,2.087,13.041,1.039,.025,.775,.045)
    for s in (-1,1):hoop(metal,-11.564+s*.246,2.111,13,.204,.012,n=24)
    lathe(copper,-11.311,2.098,13,[(0,.142),(.037,.185),(.201,.221),(.216,.212)],26)
    disc(metal,-11.311,2.335,13,.215,.046)
    disc(steel,-11.311,2.378,13,.05,.079)
    for s in (-1,1):
        tube(steel,(-11.311+s*.154,2.259,13),(-11.311+s*.305,2.29,13),.024)
        disc(brass,-11.564+s*.168,2.111,12.745,.048,.029)
    # Hanging pans are clipped to the rail, clear of the work surface.
    tube(steel,(-12.24,3.065,13.457),(-10.906,3.065,13.457),.03)
    for u in (-12.181,-10.95):dot(metal,u,3.065,13.558,.064,.187)
    for i,u in enumerate((-11.984,-11.58,-11.142)):
        hoop(metal,u,3.061,13.457,.046,.013,True,n=14)
        tube(dark,(u,3.029,13.436),(u,2.832,13.436),.029)
        dot(copper,u,2.747,13.446,.152+i*.023,.112,28)
        dot(bronze,u,2.747,13.383,.129+i*.023,.022,28)
    for i in range(5):
        x=-15.234+i*1.31
        box(wood,x,3.309,13.324,1.31,.099,.676,.029)
        box(steel,x,3.211,13.366,1.023,.136,.531,.036)
        bar(x,3.214,13.104,.863,.052)
        if not i%2:
            root=plant(x,3.358,13.268,.583)
            side=-1 if i==0 else 1
            pipe(green,[(x,root,13.268),(x,3.671,13.257),(x+.213*side,3.701,13.138),(x+.33*side,3.394,12.952)],.013)
            vine(x+.33*side,3.394,12.952,.374,i)
        else:
            for k in range(4):
                disc((orange,steel,metal,teal)[k],x-.494+k*.308,3.536,13.224,.129,.355)
                disc(bronze,x-.494+k*.308,3.736,13.224,.14,.046)
    for i,x in enumerate((-15.6,-12.85,-10.1)):
        lamp(x,3.643,8.80,1.416)
        sofa(x,1.08,9.854,2.481,leather)
        # Keep the cups, cutlery and table together when leaving elbow room.
        with orient(0,0,-.24):
            disc(steel,x,1.55,8.69,.089,.94)
            disc(steel,x,1.123,8.69,.439,.086)
            disc(wood,x,1.995,8.69,.797,.085,n=52)
            disc(cream,x,2.04,8.69,.779,.024,n=52)
            # Tea for two by the window, a single coffee, then a shared fruit bowl.
            for j in ((-1,1),(1,),())[i]:
                u=x+.472*j
                disc(bronze,u,2.057,8.655,.133,.011)
                disc(stitch,u,2.065,8.655,.112,.006)
                with orient(u,2.067,8.655,0 if j>0 else pi):
                    cup(0,0,0,cream if i else orange)
            if i!=2:
                with orient(x-.059,2.057,8.231,.21):
                    box(white,0,0,0,.472,.011,.229,.004)
                    for u in (-.199,-.174,.169,.198):box(orange,u,.006,0,.014,.003,.229)
                    tube(metal,(-.181,.021,.017),(.114,.021,.017),.017)
                    oval(metal,.127,.021,.017,.143,.032,.084)
            if i!=1:
                for j in (-1,1):
                    x1=x+.372*j
                    disc(metal,x1,2.135,9.097,.058,.167)
                    disc(cream if j>0 else teal,x1,2.192,9.097,.062,.08)
                    disc(metal,x1,2.24,9.097,.05,.024)
                lathe(cream,x,2.052,8.823,[(0,.151),(.16,.341),(.172,.342),(.17,.294),(.03,.114)])
                for k,c in enumerate((orange,lime,red,wine,brass)):
                    a=tau*k/5+i
                    oval(c,x+.176*cos(a),2.257+.004*(k%2),8.823+.176*sin(a),.195,.219,.199)
    plant(-18.17,1.08,12.91,1.35)
    group('Galley')

def pedestal(x,y,z,r):
    for h,c,d,k in [(0,steel,.16,1),(.142,orange,.449,.94),(.589,cream,.206,.963),(.781,bronze,.072,1.04),(.849,metal,.029,.961),(.877,navy,.038,.878)]:
        disc(c,x,h+.5*d+y,z,r*k,d,n=40)
    hoop(sun,x,y+.865,z,r*.961,.014,n=40)
    bar(x,y+.382,z-r*.945,.48,.075)
def ammonite(x,y,z,s):
    points=[];radii=[]
    for i,a in enumerate(seq(0,15.7,94)):
        r=s*.049*1.208**a
        p=V((x+cos(a)*r,y+sin(a)*r,z))
        points.append(p);radii.append(.424*r)
        if i%2 or i<37:continue
        with orient(p.x,p.y,p.z):
            v=V((cos(a+.1),sin(a+.1),0))
            pipe((metal,teal,brass)[i%3],[v*(cos(t)*r*.431)+V((0,0,-sin(t)*r*.437)) for t in seq(0,tau,14)[:-1]],r*.026,5,True)
    pipe(0x23caeb5,points,radii,20)
def geode(x,y,z,s):
    oval(basalt,x,y,z,.976*s,1.349*s,.71*s,.23)
    oval(0x815296,x,y,z-.123*s,.938*s,1.265*s,.671*s,.23)
    for i in range(47):
        a=i*2.4;r=sqrt(i/47)
        u=x+s*(r*.374*cos(a)-.101*r*sin(a)); v=y+r*.547*s*sin(a)
        h=s*(.14+.133*sin(i*22)**2)
        p=V((u,v,z-s*(.388-.15*r*r)))
        q=V((-.046*cos(a),.148,-.10))
        col=(gem,0xbca61ff,0xb7635ad,0xba963fa)[i%4]
        tube(col,p,p+q*.76,.105*s,.073*s,n=6)
        tube(col,p+q*.76,p+q*1.28,.073*s,.003,n=6)
def crystal_slice():
    # Open on both sides of the pedestal. A rough skin, two agate bands and
    # an inner wall, with the crystals growing from the rock towards the void.
    def ring(r,z):
        row=[]
        for i in range(28):
            a=tau*i/28
            k=r*(1+.057*sin(a*5)+.046*sin(a*7))
            row.append((.609*k*cos(a)+.072*sin(a),.772*k*sin(a),z*(1+.104*cos(a*5))))
        return row
    def band(c,r1,z1,r2,z2):
        strip([ring(r1,z1),ring(r2,z2)],c,False,False,False)
    band(0x514660,1,-.153,1,.153)
    band(0x491963,.59,-.198,.59,.198)
    for s in (-1,1):
        band(0x837081,1,s*.153,.92,s*.245)
        band(0xc89ba5,.92,s*.245,.85,s*.256)
        band(0xffddce,.85,s*.256,.816,s*.256)
        band(0x9e6f9c,.816,s*.256,.59,s*.198)
    for i in range(55):
        a=tau*i/55
        start=V((.435*cos(a)+.072*sin(a),.552*sin(a),.091*(-1)**i))
        direction=V((-.19*cos(a)+.054*sin(5*a),-.206*sin(a),.127*(-1)**i))
        tip=start+direction*(.69+.83*sin(37*a)**2)
        c=(gem,0xbca61ff,0xb7635ad,0xba963fa)[i%4]
        tube(c,start,start.lerp(tip,.72),.102,.073,n=6)
        tube(c,start.lerp(tip,.72),tip,.073,.003,n=6)

def museum():
    # The other side of this bulkhead is inhabited. Backlit fossil casts replace false portholes.
    for j,(u,col) in enumerate(((-16.96,0x162735),(-13.155,0x133835),(-9.36,0x303040))):
        panel(steel,u,3.779,3.858,3.535,2.313,.276,.239)
        panel(col,u,3.779,3.71,3.368,2.191,.137,.226)
        outline(copper,u,3.779,3.624,3.219,2.036,.184,.021)
        bar(u,4.705,3.609,.822,.044)
        if j==0:
            # Stratified rock and three trilobite-like specimens.
            for k in (-1,0,1):
                x=u+k*.899
                for i in range(11):
                    f=i/10
                    w=(.181+.34*sin(f*pi)**.67)*(1-.29*f)
                    oval(bone if i%2 else brass,x,4.323-i*.116,3.636,w,.137,.139,n=9)
                oval(cream,x,3.725,3.605,.117,1.269,.145,n=10)
        elif j==1:
            for s in (-1,1):
                p=[(u+s*(.319+.701*t),3.016+1.418*t,3.649) for t in seq(0,1,8)]
                pipe(brass,p,.035)
                for i,pt in enumerate(p[1:-1]):
                    for side in (-1,1):
                        oval(0xcad69a,*[pt[0]+s*side*.164,pt[1]+.117,3.645],.13,.423-i*.029,.105,-s*side*.989,n=9)
        else:
            for k in (-1,0,1):
                ammonite(u+k*.953+.064,3.738+.184*((k+1)%2),3.646,.472)
    box(teal,-13.135,.522,3.662,11.426,1.04,.622,.088)
    for u in (-17.92,-16,-14.11,-12.24,-10.3,-8.44):
        box(teal,u,1.79,3.856,1.671,1.195,.32,.057)
        panel(cream,u,1.59,3.766,1.828,1.792,.38,.204)
        panel(navy,u,1.59,3.513,1.659,1.613,.233,.172)
        box(wood,u,.958,3.242,1.747,.092,.724,.044)
        bar(u,2.22,3.377,.931,.051)
        disc(bronze,u,1.043,3.192,.313,.093)
        panel(steel,u,.789,3.278,.571,.174,.177,.035)
        for i in (-1,0,1):box(brass,u+i*.127,.787,3.184,.076,.041,.014)
        if u in (-16,-12.24):tube(steel,(u,1.074,3.195),(u,1.497,3.195),.037)
    geode(-17.92,1.458,3.144,.697)
    ammonite(-16,1.461,3.163,.486)
    geode(-14.11,1.461,3.14,.638)
    ammonite(-12.24,1.461,3.163,.474)
    for i in range(4):
        x=-10.3+i*.03
        oval((copper,metal,cream,brass)[i],x,1.252+.214*i,3.18,.619-i*.064,.344,.483,(-1)**i*.226)
    geode(-8.44,1.461,3.163,.679)
    x=-14.15
    lathe(carpet,-14.44,.002,-2.7,[(0,3.551),(.013,3.535)],84,aspect=.718)
    hoop(brass,-14.44,.017,-2.7,3.443,.016,aspect=.718,n=76)
    for h,c,w,d in [(.162,teal,3.251,.298),(.381,orange,3.178,.169),(.498,cream,3.217,.155),(.583,basalt,2.98,.05)]:
        lathe(c,x,h,-2.7,[(-.5*d,w-.102),(-.3*d,w),(.33*d,w),(.5*d,w-.063)],52,aspect=.365)
    for i in range(16):
        t=i*tau/16
        xx=x+3.171*cos(t);zz=-2.7+1.166*sin(t)
        disc(brass,xx,.805,zz,.027,.557,n=10)
        disc(steel,xx,.592,zz,.063,.098,n=12)
    hoop(brass,x,1.057,-2.7,3.171,.041,n=52,aspect=.366)
    for i in range(9):
        u=-16.302+i*.586
        oval(steel,u,.62,-2.69,.94,.58+.29*sin(i),.878,.46)
        foliage(u,.619,-2.68+(-1)**i*.43,.57+.26*(i%2),i%3==0)
    for x in (-18.21,-16.33,-14.45):
        pedestal(x,0,-6.681,.76)
    for u in (-18.21,-16.33,-14.45):disc(bronze,u,.924,-6.681,.292,.03)
    tube(steel,(-18.219,.937,-6.624),(-18.219,1.879,-6.624),.067)
    ammonite(-18.238,1.855,-6.695,.939)
    # Present the cut faces to the entrance and the aisle by the skeleton.
    with orient(-16.33,1.718,-6.681,-2.68):
        crystal_slice()
        for s in (-1,1):
            tube(bronze,(s*.118,-.801,0),(s*.275,-.609,0),.043)
            disc(steel,s*.275,-.609,0,.067,.071)
    # Fragment of a spiral shell bedded in dark matrix.
    with orient(-14.45,1.39,-6.681,-2.48):
        oval(basalt,0,0,0,1.104,.919,.906,.247)
        ammonite(0,.025,-.386,.566)
        # The back of the sample reveals the smaller imprint in the matrix.
        with orient(-.066,-.043,.381,pi):ammonite(0,0,0,.346)
    # Collars and clevises alternate along an aluminium rail below the opaque vault rib.
    def mount(u):
        return V((u,4.04+2.63*sqrt(1-((u+13.38)/6.595)**2)-.348,-1.6))
    rail=[mount(u) for u in seq(-16.793,-9.177,36)]
    pipe(steel,rail,.068,12)
    for p in rail[::9]:
        tube(copper,p,p+V((0,.329,0)),.058,n=10)
        disc(brass,p.x,p.y+.175,p.z,.103,.077,n=12)
    # Axial skeleton on suspension cables. Rib pairs terminate at the keel.
    def spine(t):return V((-16.46+7.71*t,3.54+.362*cos(t*5.43)+1.98*t**4,-1.88+.431*sin(t*6)+.83*t*t))
    pipe(bone,[spine(t) for t in seq(0,1,66)],[.113-.077*i/66 for i in range(67)],10)
    for i,t in enumerate(seq(0,1,44)):
        p=spine(t);w=.189-.133*t
        u=(spine(t+.003)-spine(t-.003)).normalized()
        tube(bone,p-u*.063,p+u*.063,w*.861,w,n=12)
        for s in (-1,1):
            tube(bone,p,p+V((.071,w*.54,s*w*1.25)),w*.374,.034,n=8)
        tube(bone,p,p+V((w*.841,w*1.79,0)),w*.373,w*.14,n=8)
        if i in (1,11,23,32,40):
            hook=mount(p.x)
            tube(steel,p,hook,.017)
            oval(brass,*hook,.203,.193,.187,n=10)
            tube(brass,p.lerp(hook,.27),p.lerp(hook,.36),.041,n=10)
        if 3<=i<=20:
            k=(i-3)/17
            radius=.42+.522*abs(sin(k*pi))**.78-.19*k
            for s in (-1,1):
                path=[p+V((.407*f,-radius*(1-cos(2.78*f))*.826,s*radius*sin(2.82*f)*.86)) for f in seq(0,1,16)]
                pipe(bone,path,[.064-.027*j/16 for j in range(17)],9)
                oval(bone,*path[-1],.092,.107,.09,n=8)
        if i in (4,18):
            for s in (-1,1):
                a=p+V((.094,-.323,s*.527))
                b=a+V((.391,-.54,s*.634))
                tube(bone,p,a,.114,.158)
                tube(bone,a,b,.169,.089)
                tube(bone,b,b+V((.267,0,0)),.09,.06,n=9)
                for j in range(4):
                    u=b+V((.56+j*.121,-.581,.412*s))
                    pipe(bone,[b+V((.084*j,0,0)),b.lerp(u,.47)+V((.078*j,0,.03)),u],[.069,.051,.019],7)
    # Fenestrated skull with cheek arches, tapered rostrum and mandible.
    for s in (-1,1):
        z=-1.88+s*.318
        def jaw(points,r):
            pipe(bone,[(u,v,z+s*d) for u,v,d in points],r,13)
        jaw([(-16.415,3.934,-.301),(-16.71,4.06,.012),(-17.058,4.128,.146),(-17.462,4.013,.078),(-17.726,3.86,-.037),(-18.579,3.477,-.142),(-18.66,3.367,-.176)],
            [.148,.168,.14,.107,.119,.127,.121])
        jaw([(-16.641,3.77,-.102),(-17.011,3.604,.068),(-17.587,3.653,.015),(-18.61,3.381,-.109)],[.181,.119,.125,.091])
        jaw([(-17.536,3.938,.01),(-17.29,3.666,.052)],[.083,.101])
        jaw([(-16.656,3.881,-.06),(-16.69,3.544,-.03),(-17.537,3.309,-.021),(-18.554,3.18,-.16),(-18.65,3.251,-.192)],[.125,.132,.069,.069,.058])
        for k in range(12):
            q=k/11
            p=V((-17.469-q*1.041,3.586-.282*q,z-s*.114*q))
            tube(cream,p,p-V((.022,.081+.035*sin(k*2),0)),.032,.006,n=7)
    oval(bone,-18.608,3.379,-1.88,.265,.244,.52)
    plant(-18.9,0,2,1.63,True)
    group('Archive')

def exhibits():
    # Copy the actual unworn outfit from the crew source. No duplicate armature in the station.
    with bpy.data.libraries.load(str(base.parent/'Crew'/'Surveyors.blend'),link=False) as (src,dst):
        dst.meshes=['Helm0','FormF','BootF0']
    for i,m in enumerate(dst.meshes):
        vs=[v.co for v in m.vertices]
        groups={}
        for f in m.polygons:
            ids=list(f.vertices)
            if i==1 and not all(vs[j].z<.931 and vs[j].z>.71 and abs(vs[j].x)>.203 for j in ids):continue
            uv=m.uv_layers[0].data[f.loop_start].uv
            slot=round(uv.x*32)
            colors=[cream,orange,teal,glass,brass,orange,cream,teal,metal,cream,bronze,cream,orange,orange,bronze,steel]
            c=colors[slot]
            if round(uv.y*8)==4 and slot==3:c=rubber
            groups.setdefault(c,[]).append(ids)
        for c,faces in groups.items():
            ids={v for f in faces for v in f}
            mapping={v:j for j,v in enumerate(ids)}
            verts=[]
            for v in ids:
                a,b,h=vs[v]
                if i==0:p=(7.956+1.616*a,2.354+1.616*(h-1.64),2.334+1.616*b)
                elif i==1:p=(7.955+(a-(.185 if a>0 else -.185))*2.22,1.425+2.22*(h-.85),2.445+b*2.22)
                else:p=(7.958+a*1.231,.274+h*1.231,2.452+b*1.231)
                verts.append(p)
            mesh(verts,[tuple(mapping[k] for k in f) for f in faces],c,True)
        bpy.data.meshes.remove(m)
def workshop():
    x=10.15
    box(steel,x,.041,3.362,3.136,.082,.482,.076)
    panel(steel,x,1.822,3.437,3.489,3.621,.637,.571)
    panel(cream,x,1.728,3.286,3.257,3.434,.714,.481)
    panel(teal,x,1.491,3.044,2.739,3.025,.341,.339)
    panel(0x154856,x,1.578,2.894,2.4,2.796,.146,.369)
    outline(led,x,1.541,2.806,2.372,2.682,.345,.021)
    for u in (-1,1):
        panel(steel,x+u*1.431,1.694,2.915,.201,2.192,.153,.097)
        panel(sun,x+u*1.431,1.694,2.824,.081,1.774,.047,.039)
        for j in range(6):bolt(x+u*1.563,.487+.417*j,2.911)
        for j in range(8):
            panel(led,x+.947*u,.506+.272*j,2.815,.113 if j%2==0 else .071,.013,.019,.006)
    for h,c,r,d in [(.083,metal,1.242,.162),(.146,steel,1.251,.069),(.177,sea,1.197,.021),(2.944,teal,1.193,.087),(3.056,orange,1.244,.146),(3.181,cream,1.198,.143),(3.28,steel,.86,.089)]:
        disc(c,x,h,2.31,r,d,n=52)
    for h in (.191,2.876):
        for r in (.78,1.048):hoop(led,x,h,2.31,r,.022)
    for i in range(5):
        with orient(x,.112,2.31,(i-2)*.511):bar(0,0,-1.247,.314,.043,led)
    disc(steel,x,2.795,2.31,.212,.269)
    disc(metal,x,2.655,2.31,.166,.066)
    disc(led,x,2.619,2.31,.126,.018)
    panel(cream,x-2.19,1.43,3.149,1.202,2.916,.941,.19)
    panel(dark,x-2.19,1.468,2.721,1.063,2.738,.199,.167)
    for i in range(3):
        box(metal,x-2.19,.222+i*.876,2.547,1.116,.104,.817,.077)
        bar(x-2.19,.226+i*.876,2.132,.624,.035,led)
    disc(steel,7.955,2.059,2.37,.177,.069)
    for u in (7.743,8.167):
        dot(steel,u,1.566,2.519,.044,.231)
        disc(steel,u,1.606,2.392,.111,.046)
    exhibits()
    # Boot diagram, service gauges and three sprout cells.
    u=12.154
    box(steel,u,.052,3,.901,.104,.634,.072)
    panel(cream,u,1.541,3.003,1.067,3.036,.694,.185)
    panel(steel,u,2.394,2.543,1.122,1.086,.312,.215)
    panel(0x11415c,u,2.394,2.39,.955,.912,.128,.156)
    panel(0x11415c,u,2.394,2.331,.893,.872,.048,.154)
    path=[(-.099,.296),(.143,.296),(.103,.106),(.165,-.194),(.125,-.278),(-.31,-.279),(-.284,-.165),(-.092,-.054),(-.099,.296)]
    pipe(led,[(u+a,2.412+h,2.306) for a,h in path],.012)
    for h in (2.248,2.429,2.633):box(led,u+.015,h,2.302,.178,.01,.018)
    panel(navy,u,1.299,2.612,.985,.963,.246,.14)
    for j in (-1,0,1):
        w=u+j*.288
        disc(juice,w,1.287,2.398,.117,.561)
        for h in (.998,1.582):disc(metal,w,h,2.398,.121,.112)
        pipe(green,[(w,1.157,2.273),(w,1.334,2.273)],.014)
        for k in (-1,1):oval(green,w+k*.039,1.347,2.267,.068,.135,.035,-k*.848,n=9)
    for y in (.323,.631):
        panel(white,u,y,2.612,.894,.291,.261,.048)
        bar(u,y,2.466,.341,.038)
    for j in range(3):panel(brass,x,.005,.21-j*.435,.42,.012,.129,.004)
    # Tool bench with an optical repair drone, rotor guards, landing skids and tools.
    z=-3.62
    box(orange,14,.52,z,3.04,1.04,1.93,.185)
    box(metal,14,1.061,z,3.2,.127,2.042,.181)
    box(teal,14.09,1.125,z,1.21,.034,1.43,.12)
    outline(brass,14.09,1.146,z,1.17,1.404,.109,.007,True)
    for s in (-1,1):
        with orient(14,0,z,pi if s==1 else 0):
            for i in (-1,0,1):
                for j in range(3):
                    panel(orange,i*.866,.24+j*.286,-.979,.825,.259,.09,.035)
                    panel(metal,i*.866,.27+j*.286,-1.045,.36,.049,.051)
                    bolt(i*.866+.33,.27+j*.286,-1.024,.016)
    lathe(cream,14,1.59,z,[(-.233,.236),(-.149,.423),(.064,.471),(.167,.386),(.224,.151)],40,aspect=.686)
    lathe(orange,14,1.59,z,[(.071,.478),(.124,.443)],40,aspect=.692)
    for dz,r,c in [(.316,.168,teal),(.351,.147,metal),(.391,.127,glass),(.422,.084,led)]:
        dot(c,14,1.574,z-dz,r,.053)
    for s in (-1,1):
        for k in (-1,1):
            p=V((14+s*.613,1.627,z+k*.44))
            tube(steel,(14,1.608,z),p,.053)
            hoop(orange,*p,.269,.019,n=24)
            disc(steel,*p,.063,.188)
            disc(metal,p.x,p.y+.104,p.z,.041,.048)
            for j in (0,1):
                with orient(*p,.27+s*.5+j*pi):
                    box(cream,.127,.091,0,.231,.025,.078,.033)
                    box(orange,.211,.094,0,.057,.023,.079,.019)
            tube(steel,(14+s*.217,1.452,z+k*.098),(14+s*.324,1.168,z+k*.196),.037)
        tube(rubber,(14+s*.324,1.168,z-.292),(14+s*.324,1.168,z+.292),.029)
    box(steel,13.133,1.144,-3.932,.623,.045,.564,.044)
    for i in range(4):
        x=12.912+i*.149
        tube(metal,(x,1.191,-4.137),(x,1.191,-3.676),.019)
        tube((brass,orange,teal,brass)[i],(x,1.199,-4.161),(x,1.199,-3.984),.033)
    # The articulated task lamp is bolted to the back lip of the drone bench.
    arm=[(15.249,1.167,-2.946),(15.417,1.89,-2.946),(14.761,2.342,-3.231),(14.345,2.246,-3.542)]
    disc(steel,15.249,1.163,-2.946,.169,.104)
    for p,q in zip(arm,arm[1:]):
        for s in (-1,1):
            delta=V((0,0,.054*s))
            tube(orange,V(p)+delta,V(q)+delta,.024)
        dot(steel,*p,.083,.158,14)
        dot(metal,p[0],p[1],p[2]-.088,.047,.02,10)
    pipe(rubber,arm,.021)
    disc(steel,*arm[-1],.058,.172)
    lathe(teal,14.345,2.196,-3.542,[(-.129,.24),(-.052,.216),(.053,.081),(.06,.071)],20)
    hoop(brass,14.345,2.072,-3.542,.237,.014,n=24)
    disc(sun,14.345,2.059,-3.542,.218,.019)
    box(steel,15.018,1.219,-3.745,.423,.192,.522,.057)
    for s in (-1,1):box(metal,15.018+s*.121,1.416,-3.732,.111,.227,.523,.043)
    tube(metal,(14.66,1.292,-3.74),(15.447,1.292,-3.74),.032)
    tube(steel,(15.452,1.156,-3.74),(15.452,1.533,-3.74),.027)
    box(teal,15.75,.51,3.44,6.23,1.02,.82,.13)
    box(metal,15.75,1.031,3.44,6.311,.079,.929,.059)
    for i in range(6):
        for j in range(3):
            xx=13.166+i*1.022
            panel(orange,xx,.222+j*.296,3.02,.988,.274,.145,.031)
            panel(metal,xx,.264+j*.296,2.921,.421,.053,.072,.021)
    # Tool holders on a backed magnetic rail. Machine heads clip onto insulated mounts.
    box(steel,15.641,2.208,3.771,5.759,1.813,.458,.097)
    panel(cream,14.314,2.208,3.54,3.487,2.097,.21,.19)
    panel(0x23404d,14.314,2.208,3.397,3.34,1.951,.179,.168)
    for i in range(10):
        x=12.979+i*.3
        y=2.72-.049*(i%6)
        if i<5:
            tube(metal,(x,y-.083,3.19),(x,1.87,3.19),.042)
            hoop(metal,x,1.814,3.19,.054,.026,True,16)
            pipe(metal,[(x+.103*cos(t),y+.101*sin(t),3.19) for t in seq(2.272,7.149,13)],.033)
        else:
            tube(metal,(x,1.922,3.191),(x,y,3.191),.021)
            tube(brass,(x,2.213,3.191),(x,y,3.191),.052)
            if i==6:box(steel,x,y,3.191,.401,.134,.16,.026)
        dot(brass,x,2.954,3.283,.025,.059,8)
        dot(steel,x,2.315,3.256,.063,.107,n=10)
        dot(metal,x,2.315,3.175,.058,.054,n=12)
    box(teal,14.28,1.076,3.307,2.958,.031,.427,.017)
    for i in range(7):
        x=13.047+i*.404
        box((orange,steel,brass)[i%3],x,1.213,3.301,.382,.253,.366,.038)
        panel(white,x,1.24,3.124,.138,.067,.014,.009)
    panel(steel,14.287,3.067,3.255,3.138,.182,.149,.066)
    bar(14.287,3.067,3.209,2.81,.077)
    for i in range(7):
        x=8.121+i*1.587
        box(cream,x,3.838,3.576,1.572,.128,.633,.069)
        box(steel,x,3.734,3.891,.204,.406,.241,.056)
        tube(bronze,(x,3.521,3.855),(x,3.806,3.389),.038)
        if i in (3,4,5):
            box(teal,x,4.043,3.555,.859,.283,.495,.065)
            box(orange,x,4.186,3.555,.879,.052,.502,.031)
            panel(cream,x,4.072,3.308,.288,.103,.037,.025)
        else:
            root=plant(x,3.901,3.513,.795,i%3==0)
            pipe(green,[(x,root,3.513),(x,4.332,3.513),(x+.235,4.347,3.189),(x+.311,3.907,3.204)],.016)
            vine(x+.311,3.907,3.204,.549+.301*(i%2),i)
    # The workshop sign sits on a standoff above the tools and spare thruster rack.
    box(steel,14.32,5.057,3.916,5.247,.82,.189,.082)
    panel(cream,14.32,5.057,3.77,5.759,1.052,.377,.377)
    panel(teal,14.32,5.057,3.545,5.55,.901,.128,.337)
    for u in (11.906,16.734):
        bolt(u,5.057,3.48,.064)
    panel(steel,14.32,5.511,3.538,2.361,.156,.206,.046)
    bar(14.32,5.511,3.433,2.159,.053)
    for x in (16.769,17.879):
        for h in (1.414,2.57):dot(steel,x,h,3.423,.238,.298,n=12)
        panel(steel,x,2.23,3.512,1.083,2.035,.283,.155)
        for h,r,c in [(1.382,.433,metal),(1.944,.368,cream),(2.417,.402,copper),(2.615,.353,steel)]:
            disc(c,x,h,3.202,r,.622 if h==1.944 else .312)
        disc(steel,x,1.579,3.202,.298,.202)
        disc(steel,x,2.25,3.202,.32,.108)
        disc(orange,x,2.056,3.201,.386,.129)
        disc(metal,x,2.851,3.203,.227,.192)
        bar(x,1.786,2.837,.355,.052,led)
    plant(18.83,0,2.11,1.7)
    group('Refit')

def exterior():
    # Layered pressure hull. Raised observation gallery, side engine pods and garden vault.
    def shell(c,levels):
        strip([[(a,y,b) for a,b in rect(w,d,r,14)] for y,w,d,r in levels],c)
    shell(teal,[(-3,29,17,6),(-2.16,37,23,7),(-.94,40.68,26.107,6.41),(-.56,41,26.342,6.469),(.54,40.787,26.391,6.315)])
    shell(cream,[(-.414,40.916,26.224,6.328),(.081,41.39,26.72,6.459),(1.079,41.521,26.884,6.471),(1.464,41.41,26.789,6.429),(2.025,40.763,26.287,6.295),(3.864,40.522,26.042,6.342),(4.924,40.072,25.268,6.228),(5.788,38.723,24.061,6.167),(6.382,35.46,21.307,5.411),(6.75,30.0,17.86,4.68)])
    shell(orange,[(.461,41.471,26.818,6.49),(.88,41.615,26.951,6.513)])
    shell(steel,[(1.897,40.991,26.578,6.466),(2.206,41.118,26.562,6.566),(4.213,40.746,26.095,6.458),(4.466,40.379,25.957,6.369)])
    # Forward (-Z) face. Reserve four former cabin bays for the observation
    # window and the telescopic launch lock. This hull is viewed from the ice.
    with orient(-2.08,2.6,-13.286):
        panel(cream,0,0,.313,5.258,4.821,1.127,.778)
        panel(teal,0,0,-.18,5.049,4.605,.309,.683)
        panel(glass,0,0,-.316,4.8,4.32,.223,.589)
        outline(metal,0,0,-.404,4.794,4.319,.573,.047)
        bar(0,-2.29,-.327,1.641,.078,led)
    with orient(4.25,2.47,-13.167):
        panel(cream,0,0,.388,7.293,5.867,1.437,.724)
        panel(orange,0,0,-.263,7.022,5.601,.288,.621)
        panel(steel,0,0,-.36,6.838,5.438,.227,.511)
        # Raised rails around a 6.4 x 5 m aperture.
        panel(dark,0,0,-.396,6.411,5.018,.206,.334)
        for s in (-1,1):
            panel(metal,s*3.31,0,-.537,.159,4.797,.231,.055)
        for k in range(4):
            y=1.25*(k-1.5)
            z=-.554+.023*k
            panel(teal,0,y,z,6.365,1.221,.179,.152)
            panel(cream,0,y+.036,z-.082,5.953,.841,.107,.143)
            panel(orange,0,y-.458,z-.097,5.692,.056,.052,.024)
            for s in (-1,1):
                bar(s*3.054,y,z-.094,.095,.391,led)
                # Flat inlaid chevrons on the two centre leaves, 3.75 m apart.
                if k in (1,2):
                    cx=s*1.875
                    arrow=[(-.48,-.229),(-.48,-.033),(0,.253),(.48,-.033),(.48,-.229),(0,.057)]
                    strip([[(cx+a,y+.043+b,z+t) for a,b in arrow] for t in (-.129,-.149)],orange,False)
        for s in (-1,1):
            for h in (-1.299,0,1.299):bolt(s*3.31,h,-.651,.053)
            bar(0,s*2.603,-.463,1.641,.074,led)
    for s in (-1,1):
        with orient(0,0,0,pi if s==1 else 0):
            for i in range(-4,5):
                if s<0 and -1<=i<=2:continue
                inset=.4 if s<0 and i in (-2,3) else 0
                u=i*3.042+(.5 if i>0 else -.5)*inset
                with orient(u,3.201,-13.103):
                    panel(teal,0,0,0,3.031-inset,2.34,.562,.526)
                    panel(glass,0,0,-.242,2.798-inset,2.017,.373,.504)
                    outline(metal,0,0,-.426,2.624-inset,1.866,.413,.048)
                    bar(0,.739,-.459,1.818,.056,led)
                    box(cream,0,1.634,.529,3.03-inset,1.09,1.706,.346)
                    if not i%3:box(orange,0,2.168,.529,.831,.123,1.362,.055)
                    panel(steel,0,-3.8,-.04,2.111,.669,.445,.302)
                    bar(0,-3.751,-.299,1.43,.202)
                    if not i%2:vent(0,-2.157,-.343,1.644,.342,3)
                    else:
                        for dx in (-1,1):bolt(dx,-2.181,-.332,.111)
            for j in (-1,1):
                for i in range(3):
                    with orient(j*14,0,-6.91,-j*(.162+.357*i)):
                        panel(teal,0,3.174,-6.232,2.136,2.339,.519,.476)
                        panel(glass,0,3.176,-6.424,1.972,1.963,.381,.356)
                        outline(metal,0,3.176,-6.612,1.882,1.866,.359,.046)
                        bar(0,3.789,-6.617,1.39,.092,led)
                        panel(steel,0,-.435,-6.198,1.944,.322,.259,.146)
                        bar(0,-.435,-6.321,1.717,.132)
            for x in (-22.091,22.091):
                for offset,r,c in [(7.76,3.353,steel),(8.383,3.221,orange),(8.619,3.111,cream),(8.986,2.91,metal),(9.185,2.722,dark),(9.277,2.137,bronze)]:
                    dot(c,x,2.397,-offset,r,.552,48)
                for r,c in [(2.58,steel),(2.239,brass),(1.944,amber),(1.344,sun),(.81,copper)]:
                    hoop(c,x,2.397,-9.526 if r>2.2 else -9.64,r,.098,True,n=48)
                for j in range(12):
                    a=tau*j/12
                    pipe(brass,[(x+t*cos(a+.174*t),2.397+t*sin(a+.174*t),-9.68) for t in seq(.467,1.922,6)],.13)
                dot(sun,x,2.397,-9.721,.589,.159)
        x=s*22.091
        lathe(cream,x,2.397,0,[(v,r) for v,r in [(-7.893,3.29),(-6.524,3.615),(-4.72,3.699),(4.72,3.699),(6.524,3.615),(7.893,3.29)]],48,True)
        for k in (-1,1):
            for v,r,c,w in [(2.798,3.719,orange,.827),(3.368,3.765,steel,.199),(4.621,3.766,teal,.439),(5.069,3.796,metal,.176),(6.498,3.679,copper,.42)]:
                dot(c,x,2.397,k*v,r,w,48)
        box(teal,19.861*s,1.482,0,6.23,4.211,11.47,1.321)
        box(orange,19.828*s,3.171,0,5.442,1.74,11.59,.88)
        for j in (-1,1):
            u=12*s
            box(cream,u,6.159,j*8.109,5.99,1.007,4.301,1.087)
            for k in range(6):box(steel,u,6.72,j*8.109+k*.54-1.35,4.317,.192,.231,.102)
    # The observation bridge with paired orange racing stripes.
    box(cream,0,6.478,-6.86,12.328,2.916,8.74,1.783)
    panel(teal,0,7.024,-11.134,10.362,1.758,.725,.696)
    panel(glass,0,7.024,-11.392,9.911,1.414,.56,.62)
    for x in (-3.11,0,3.11):panel(metal,x,7.024,-11.679,.119,1.402,.114,.046)
    for x in (-4.242,4.242):box(orange,x,7.882,-6.816,.812,.208,8.47,.256)
    panel(steel,-2.08,5.421,-12.237,3.627,.377,.402,.172)
    bar(-2.08,5.421,-12.426,3.369,.171)
    for k in range(6):box(steel,0,8.005,-4.791-.42*k,3.071,.194,.189,.076)
    box(cream,9.648,6.244,1.113,12.482,1.473,12.597,1.793)
    oval(0x306566f,9.648,6.047,1.11,11.541,8.04,12.946,n=56)
    for k in range(-3,4):
        a=k*.228
        p=1.11+6.43*a
        pipe(cream,[(9.648+5.79*cos(t)*sqrt(1-a*a),6.047+4.035*sin(t)*sqrt(1-a*a),p) for t in seq(.057,pi-.057,32)],.135,10)
    for xx in (-15.21,-10.176):
        disc(steel,xx,6.503,0,2.354,.848,1.99)
        disc(orange,xx,6.941,0,1.93,.382)
        disc(metal,xx,7.739,0,.46,1.322)
    disc(steel,-15.21,8.979,0,.169,2.967)
    oval(sun,-15.21,10.48,0,.673,.673,.673)
    for y in (8.424,9.692):disc(brass,-15.21,y,0,.367,.124)
    v=V((-10.176,8.228,0));a=V((-.511,.714,-.475)).normalized()
    tube(cream,v,v+a*1.052,.313,2.023,36)
    tube(teal,v+a*1.051,v+a*1.16,2.039,2.038,36)
    tube(cream,v+a*1.16,v+a*1.21,1.969,1.964,36)
    tube(steel,v,v+2.163*a,.112)
    for i in range(6):
        b=a.orthogonal().normalized()
        t=i*pi/3
        tube(metal,v+a*1.211+1.94*(cos(t)*b+sin(t)*a.cross(b)),v+a*1.875,.041)
    for s in (-1,1):
        # High shoulders protect the engine conduits and the cooling grilles.
        x=17.177*s
        box(teal,x,6.02,0,2.487,1.372,12.127,1.068)
        box(orange,x,6.277,0,2.248,1.063,11.926,.968)
        box(steel,x,6.712,0,1.712,.41,8.902,.711)
        for j in range(-6,7):
            box(metal,x,6.926,j*.56,1.46,.161,.19,.052)
        for j in (-1,1):
            box(teal,s*12,6.594,j*8.107,4.919,.138,3.657,.432)
            for k in (10.159,13.841):
                box(orange,s*k,6.678,j*8.107,.329,.163,4.072,.066)
            x0=7.876*s
            box(cream,x0,6.32,j*9.63,1.96,1.162,5.019,.875)
            box(orange,x0,6.856,j*9.618,1.105,.241,4.603,.124)
            with orient(x0,6.269,j*12.122,pi if j>0 else 0):
                vent(0,0,-.023,1.202,.437,3)
        pipe(copper,[(s*k,h,-4.76) for k,h in [(5.939,6.452),(6.44,7.058),(7.33,7.058),(8.1,6.52)]],.27)
        box(steel,s*4.74,7.993,-4.78,1.848,.72,2.171,.231)
        for j in range(4): box(metal,s*4.74,8.362,-5.445+j*.45,1.458,.099,.158,.032)
    for j in (-1,1):
        with orient(0,0,0,pi if j>0 else 0):
            for i in (-1,1):
                for k in (-.58,.58):box(steel,i*10.82+k,4.661,-12.946,.295,.747,1.764,.132)
                box(orange,i*10.82,4.681,-12.946,.982,.747,1.788,.142)
            if j<0:continue
            panel(steel,0,.464,-13.443,6.562,2.25,.741,.708)
            panel(orange,0,.458,-13.813,6.301,2.046,.245,.69)
            panel(dark,0,.439,-13.994,5.608,1.565,.228,.573)
            for i in (-1,0,1):bar(0,.399+i*.359,-14.122,4.717,.19)
            for i in (-1,1):
                for dy in (-1,1): bolt(2.529*i,.47+dy*.382,-14.136,.119)
    return group("Canopy")

def export(name):
    bpy.ops.export_scene.fbx(filepath=str(assets/(name+".fbx")), use_selection=True,
        object_types={'MESH'},axis_forward='-Z',axis_up='Y',apply_scale_options='FBX_SCALE_UNITS',
        bake_space_transform=True,colors_type='SRGB',bake_anim=False,add_leaf_bones=False)

def select(items):
    bpy.ops.object.select_all(action='DESELECT')
    for obj in items:obj.select_set(True)
room()
lounge()
conservatory()
kitchen()
museum()
workshop()
interior=list(bpy.context.scene.objects)
occlusion(interior)
select(interior)
export("Habitat")
craft=puffin()
occlusion([craft])
select([craft])
export("HabitatPod")
hull=exterior()
select([hull])
export("HabitatHull")
hull.hide_set(True)
hull.hide_render=True
craft.rotation_euler.z=-pi
craft.location=(-pad_x,-pad_z,.027)
scene=bpy.context.scene
scene.render.engine='CYCLES'
scene.world=bpy.data.worlds.new('Daylight')
scene.world.use_nodes=True
background=next(node for node in scene.world.node_tree.nodes if node.type=='BACKGROUND')
background.inputs[0].default_value=(.7,.85,1,1)
bpy.context.preferences.filepaths.save_version=0
bpy.ops.object.select_all(action='DESELECT')
for a in bpy.context.screen.areas:
    if a.type=='VIEW_3D':
        v=a.spaces.active
        v.region_3d.view_location=(0,0,1.75)
        v.region_3d.view_distance=8.76
        v.region_3d.view_rotation=(0,.0,.731,.682)
        v.region_3d.view_perspective='PERSP'
        v.shading.color_type='VERTEX'
        v.shading.show_cavity=True
        v.overlay.show_overlays=False
if not draft:bpy.ops.wm.save_as_mainfile(filepath=str(base/"Habitat.blend"),compress=True)
