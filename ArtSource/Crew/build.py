"""Tailored expedition uniforms. Run with Blender 4.5 -b --factory-startup -P ArtSource/Crew/build.py.
Coordinates use the front elevation of the approved character sheet. Z points towards the viewer.
"""
import bpy, bmesh, os
from math import sin, cos, pi, sqrt, exp
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from pathlib import Path
from collections import defaultdict
from functools import lru_cache

HERE=Path(__file__).resolve().parent
OUT=HERE.parent.parent/'Assets'/'Resources'
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.preferences.filepaths.save_version=0
V=Vector
tau=2*pi
unit=1.8/1074
def xyz(p):
    x,y,z=p
    return V((x,-z,1138-y))*unit

# Use the same dye channels as SuitStyle. The second UV component selects the finish.
CLOTH,TRIM,RIB,METAL,GLOVE,POUCH,BOOT,FLASH,SOLE,WELT,BAND=range(5,16)
FABRIC,SHELL,SOFT,GLASS,RUBBER,CHROME,SHINE,SEAM=range(8)
PALETTE=[0xffe2c9,0xff5c0b,0x00666a,0x11191d,0xffbc12,0xff560b,0xffe3c8,0x006970,0x998077,0xffe3c8,0x646236,0xffe2c7,0xff570b,0xff6507,0x735646,0x72815a,
         0xffe3c8,0x006970,0x998077,0xb5fc0c]
def clamp(v,low=0.,high=1.): return min(high,max(low,v))
def mix(a,b,t): return a+(b-a)*t
def smooth(a,b,x):
    t=clamp((x-a)/(b-a))
    return t*t*(3-2*t)
def sq(x): return x*x
def power(x,p): return (-1 if x<0 else 1)*abs(x)**p
def steps(a,b,n): return [mix(a,b,j/n) for j in range(n+1)]
def curve(keys,y):
    # Cubic Hermite lofts with monotone tangents at changes in width.
    if y<=keys[0][0]:return keys[0][1:]
    if y>=keys[-1][0]:return keys[-1][1:]
    i=next(k for k in range(len(keys)-1) if keys[k+1][0]>=y)
    a,b=keys[i],keys[i+1]
    d=b[0]-a[0]; t=(y-a[0])/d
    def slope(k,j):
        q,r=keys[k],keys[k+1]
        return (r[j]-q[j])/(r[0]-q[0])
    def tangent(k,j):
        if k==0:return slope(k,j)
        if k==len(keys)-1:return slope(k-1,j)
        m,n=slope(k-1,j),slope(k,j)
        return 2*m*n/(m+n) if m*n>0 else 0
    return [mix(a[j],b[j],t*t*(3-2*t))+t*(1-t)*d*((1-t)*tangent(i,j)-t*tangent(i+1,j)) for j in range(1,len(a))]

rig_data=bpy.data.armatures.new('SurveyorSkeleton')
rig=bpy.data.objects.new('Surveyor',rig_data)
scene=bpy.context.scene
scene.collection.objects.link(rig)
bpy.context.view_layer.objects.active=rig
bpy.ops.object.mode_set(mode='EDIT')
def bone(name,p,parent=None,length=36):
    b=rig_data.edit_bones.new(name)
    b.head=xyz(p)
    b.tail=b.head+V((0,0,length*unit))
    if parent:b.parent=rig_data.edit_bones[parent]
bone('Pelvis',(0,566,0),length=120)
bone('Chest',(0,446,0),'Pelvis',158)
bone('Head',(0,241,0),'Chest',147)
for male in [False,True]:
    for s in (-1,1):
        id=('M' if male else 'F')+('L' if s>0 else 'R')
        bone(id+'Sleeve',(s*(110 if male else 88),318,0),'Chest')
        bone(id+'Elbow',(s*(157 if male else 134),456,0),id+'Sleeve')
        bone(id+'Hand',(s*(187 if male else 166),581,14),id+'Elbow')
        bone(id+'Thigh',(s*52,569,0),'Pelvis')
        bone(id+'Calf',(s*66,773,11),id+'Thigh')
        bone(id+'Ankle',(s*(83 if male else 94),1003,-1),id+'Calf')
bpy.ops.object.mode_set(mode='OBJECT')
rig_data.display_type='STICK'
def blend(a,b,t):
    return {a:1-t,b:t}
def body_weight(p):return blend('Pelvis','Chest',smooth(518,333,p[1]))
weight=body_weight
def arm_weight(p):
    y=p[1]
    if y<369:return blend('Chest',side+'Sleeve',smooth(271,342,y))
    if y<518:return blend(side+'Sleeve',side+'Elbow',smooth(421,485,y))
    return blend(side+'Elbow',side+'Hand',smooth(551,599,y))
def leg_weight(p):
    y=p[1]
    if y<695:return blend('Pelvis',side+'Thigh',smooth(516,627,y)*smooth(0,22,abs(p[0])))
    if y<900:return blend(side+'Thigh',side+'Calf',smooth(724,814,y))
    return blend(side+'Calf',side+'Ankle',smooth(938,1040,y))

def linear(rgb):
    return tuple((v/255)**2.2 for v in [(rgb>>16)&255,(rgb>>8)&255,rgb&255])+(1,)
materials={}
def material(finish):
    if finish in materials:return materials[finish]
    mat=bpy.data.materials.new(['Quilted fabric','Enamel','Leather','Obsidian glass','Rubber','Fasteners','Indicator','Piping'][finish])
    mat.use_nodes=True
    nodes=mat.node_tree.nodes; links=mat.node_tree.links
    bs=next(n for n in nodes if n.type=='BSDF_PRINCIPLED')
    bs.inputs['Roughness'].default_value=[.61,.29,.49,.12,.63,.29,.26,.62][finish]
    bs.inputs['Metallic'].default_value=[0,.04,0,.62,0,.64,0,0][finish]
    dye=nodes.new('ShaderNodeVertexColor');dye.layer_name='Dye';dye.location=(-480,360)
    links.new(dye.outputs[0],bs.inputs['Base Color'])
    if finish==SHINE:
        links.new(dye.outputs[0],bs.inputs['Emission Color'])
        bs.inputs['Emission Strength'].default_value=1.5
    if finish in (FABRIC,SOFT):
        tex=nodes.new('ShaderNodeTexNoise');tex.location=(-710,-180)
        tex.inputs['Scale'].default_value=280
        bump=nodes.new('ShaderNodeBump');bump.location=(-300,-220)
        bump.inputs['Strength'].default_value=.18
        bump.inputs['Distance'].default_value=.0017
        links.new(tex.outputs[0],bump.inputs['Height'])
        links.new(bump.outputs[0],bs.inputs['Normal'])
    materials[finish]=mat
    return mat

# One mesh per interchangeable item. Adjacent strips use identical skin weights.
vertices=[]; faces=[]; data=[]; skins=[]; pieces={}
def grid(rows,zone,finish=FABRIC,wrap=True,caps=False,aim=None,shade=1):
    n=len(rows[0]); m=len(rows); start=len(vertices)
    for row in rows:
        for p in row:
            vertices.append(xyz(p))
            skins.append(weight(p) if callable(weight) else {weight:1})
            data.append((zone,finish,shade))
    def ix(i,j):return start+i*n+(j%n)
    ff=[(ix(i,j),ix(i,j+1),ix(i+1,j+1),ix(i+1,j)) for i in range(m-1) for j in range(n if wrap else n-1)]
    if caps:
        ff.extend([tuple(ix(0,k) for k in reversed(range(n))),tuple(ix(m-1,k) for k in range(n))])
    # Orient each patch in Blender space. Closed components are checked again upon assembly.
    if aim is not None:
        i=(m-1)//2;j=(n-1)//2
        a,b,c=(vertices[ix(i,j)],vertices[ix(i,j+1)],vertices[ix(i+1,j)])
        goal=V((aim[0],-aim[2],-aim[1]))
        if (b-a).cross(c-a).dot(goal)<0:ff=[f[::-1] for f in ff]
    faces.extend(ff)

def loft(profiles,zone,finish=FABRIC,n=28,shape=1,shade=1):
    rows=[]
    for y,x,w,z,d in profiles:
        rows.append([(x+w*power(sin(a),shape),y,z+d*power(cos(a),shape)) for a in [tau*j/n for j in range(n)]])
    grid(rows,zone,finish,True,True,(0,0,-1),shade)
def pipe(path,r,zone,finish=SEAM,n=7,shade=1):
    path=list(map(V,path))
    rows=[];u=None
    for i,p in enumerate(path):
        tangent=(path[min(len(path)-1,i+1)]-path[max(0,i-1)]).normalized()
        if u is None:u=tangent.orthogonal().normalized()
        else:u=(u-tangent*tangent.dot(u)).normalized()
        v=tangent.cross(u)
        size=r[i] if isinstance(r,list) else r
        rows.append([p+(u*cos(j*tau/n)+v*sin(j*tau/n))*size for j in range(n)])
    # In author space the ring is right handed. Blender uses the opposite handedness.
    first=len(faces)
    grid(rows,zone,finish,True,True,shade=shade)
    faces[first:]=[f[::-1] for f in faces[first:]]
def patch(fn,u,v,zone,finish=FABRIC,aim=(0,0,1),shade=1):
    grid([[fn(i,j) for i in u] for j in v],zone,finish,False,False,aim,shade)
def panel(x,y,z,w,h,d,bevel,zone,finish=SHELL,shade=1,tilt=0):
    rows=[]
    k=min(d*.35,bevel*.66)
    for t,r in [(-d/2,k),(-d/2+k,0),(d/2-k,0),(d/2-.2*k,k*.3),(d/2,k)]:
        row=[]
        for j,(sx,sy) in enumerate([(1,1),(-1,1),(-1,-1),(1,-1)]):
            for a in steps(j*pi/2,(j+1)*pi/2,4):
                u=sx*(w*.5-bevel)+(bevel-r)*cos(a)
                v=sy*(h*.5-bevel)+(bevel-r)*sin(a)
                row.append((x+u*cos(tilt)-v*sin(tilt),y+v*cos(tilt)+u*sin(tilt),z+t))
        rows.append(row)
    grid(rows,zone,finish,True,True,(-1,0,0),shade)
def group(name):
    mesh=bpy.data.meshes.new(name)
    mesh.from_pydata(vertices,[],faces)
    obj=bpy.data.objects.new(name,mesh)
    scene.collection.objects.link(obj)
    pieces[name]=obj
    # Skin binding is explicit to keep the joint centres independent of the importer.
    buckets=defaultdict(list)
    for i,weights in enumerate(skins):
        for joint,factor in weights.items():
            if factor>.0001:buckets[(joint,round(factor,5))].append(i)
    for (joint,factor),ids in buckets.items():
        g=obj.vertex_groups.get(joint) or obj.vertex_groups.new(name=joint)
        g.add(ids,factor,'REPLACE')
    mod=obj.modifiers.new('Tailoring','ARMATURE');mod.object=rig;obj.parent=rig
    indices={}
    for z,f,a in data:
        if f not in indices:
            indices[f]=len(indices);mesh.materials.append(material(f))
    for poly in mesh.polygons:
        poly.material_index=indices[data[poly.vertices[0]][1]]
        poly.use_smooth=len(poly.vertices)==4
    # Keep RGB preview colours for Blender and the dye/material indices for Unity.
    mesh.uv_layers.new(name='Style')
    mesh.uv_layers.new(name='RestXY')
    mesh.uv_layers.new(name='RestZ_AO')
    dye=mesh.color_attributes.new(name='Dye',type='BYTE_COLOR',domain='POINT')
    for i,(z,f,a) in enumerate(data):
        col=linear(PALETTE[z])
        dye.data[i].color=tuple(v*a for v in col[:3])+(1,)
    uv0,uv1,uv2=mesh.uv_layers
    for i,loop in enumerate(mesh.loops):
        v=loop.vertex_index
        z,f,a=data[v]
        p=vertices[v]
        uv0.data[i].uv=(z/32,f/8)
        uv1.data[i].uv=(p.x,p.z)
        uv2.data[i].uv=(p.y,a)
    mesh.update()
    vertices.clear();faces.clear();data.clear();skins.clear()
    return obj

# Continuous composite dome, flared optical band and a fitted brow gasket.
def helmet(which):
    global weight
    weight='Head'
    def shell(a,y,o=0):
        r=sqrt(max(.00001,1-((y-159)/95)**2))
        return V(((95+o)*r*sin(a),y+(y-159)*o/95,(100+o)*r*cos(a)+5+5*smooth(153,240,y)))
    grid([[shell(a,159-94.999*cos(b)) for a in steps(-pi,pi,64)[:-1]] for b in steps(0,pi,34)],0,SHELL,True,True,(0,0,1))
    # The orange band crosses the entire helmet, narrowing at the brow.
    stripe=1 if which!=2 else 2
    def crown(u,t,r=1.1):
        k=u*(.198+.274*sin(t)**2+.047*smooth(1.7,2.9,t))
        return V(((95+r)*sin(k),159-(95+r)*cos(k)*sin(t),5+(100+r)*cos(k)*cos(t)))
    patch(crown,steps(-1,1,12),steps(-.04,3.96,50),stripe,SHELL,(0,-1,0))
    for s in [-1,1]:
        pipe([crown(s,a,1.35) for a in steps(.01,3.96,52)],.78,0,SEAM,6,.48)
    def lens(u,v,offset):
        k=u*u
        a=u*(1.319+.026*cos(pi*v))
        brow=154-28*smooth(.035,.78,abs(u))+12*k**6
        bottom=231-61*k-17*k**7
        y=mix(brow,bottom,v)
        p=shell(a,y,offset)
        p.z+=max(0,cos(a))*(3.5+6*sin(pi*v))
        return p
    def rim(u,v):
        # Wrap the chin plate around the lower hemisphere, right up to the lens.
        a=u*(.83+.43*smooth(0,.9,v))
        t=-.07+1.42*v
        y=159+96.45*cos(a)*cos(t)
        return V((96.45*sin(a),y,5+5*smooth(153,240,y)+101.45*cos(a)*sin(t)))
    patch(rim,steps(-1,1,48),steps(0,1,18),1,SHELL,(0,1,1))
    for s in (-1,1):
        pipe([rim(s,t) for t in steps(0,1,18)],1,2,RUBBER,6,.46)
    def glass(u,v):
        # A rounded inset near both temples.
        return lens(u*(1-.047*abs(2*v-1)**6),v,4.5)
    patch(glass,steps(-1,1,58),steps(0,1,16),3,GLASS)
    path=[glass(u,0) for u in steps(-1,1,52)]+[glass(1,v) for v in steps(0,1,16)[1:]]+[
        glass(u,1) for u in steps(1,-1,52)[1:]]+[glass(-1,v) for v in steps(1,0,16)[1:]]
    pipe(path,2.6,3,RUBBER,9,.34)
    pipe([V((p.x*.995,p.y-1.3,p.z-2.8)) for p in path],3.6,0,SHELL,8,.63)
    # Air intakes, flush action lights and the rear comms housing.
    for s in (-1,1):
        for j in range(3):
            y=174+8*j
            pipe([shell(s*t,y+.7*sin(12*t),.75) for t in steps(1.79,2.22,10)],2.05,3,RUBBER,7,.5)
        pipe([shell(s*1.43,t,1.14) for t in steps(146,190,9)],1.2,2,RUBBER)
        if which==0:
            pipe([shell(s*t,158,1.1) for t in steps(1.58,1.83,7)],2.8,4,SHINE)
        if which==1:
            patch(lambda a,y:shell(s*a,y,1.6),steps(1.49,2.76,21),steps(147,155,3),1,SHELL,(s,0,0))
        if which==3:
            loft([(45,s*103,1,-8,1),(51,s*100,4,-8,4),(103,s*76,27,-14,24),(116,s*72,25,-17,22)],2,SHELL,18,.78)
            loft([(51,s*100,.6,-6,1),(55,s*99,3,-5,3),(104,s*76,21,-3,17)],1,SHELL,16,.76)
    panel(0,178,-91,65,29,11,8,2,RUBBER)
    panel(0,178,-97,49,7,4,3,1,SHELL)
    if which==2:
        pipe([(0,69,0),(0,51,0),(5,40,1)],4,2,CHROME)
        for s in (-1,1):
            pipe([(2,46,0),(11*s,37,-1),(23*s,32,0),(36*s,27,1)],[2,9,6,1],2,SHELL,10)
    group('Helm'+str(which))

# Spline sections measured from the two reference silhouettes, in common units.
female=[
    (252,40,38,38),(268,59,45,44),(284,83,55,52),(301,88,63,57),
    (325,84,75,60),(358,82,89,60),(376,79,88,60),(395,73,76,58),
    (423,65,60,54),(448,62,55,52),(465,64,56,54),(491,77,58,61),
    (516,91,60,67),(548,105,61,70),(564,111,61,69)]
male_profile=[
    (252,43,39,40),(267,62,47,48),(283,101,60,59),(300,113,70,64),
    (337,109,76,67),(377,103,73,64),(415,97,67,61),(460,96,64,60),
    (497,97,63,64),(547,101,64,67),(564,102,64,67)]

@lru_cache(None)
def measures(y,man):return curve(male_profile if man else female,y)
def chest(t,y,man):
    w,d,b=measures(y,man)
    x=w*sin(t)
    z=(d if cos(t)>=0 else b)*power(cos(t),.84)
    if not man and z>0:
        z+=exp(-sq((y-362)/36))*(10.6*exp(-sq((abs(x)-38)/29))-2.5*exp(-sq(x/12)))*cos(t)
    z-=2.1*exp(-sq(x/9))*smooth(388,303,y)*max(0,cos(t))
    z+=.72*sin(.23*y+.036*x)*exp(-sq((y-460)/46))
    return V((x,y,z))

def seat(p,man):
    # Apply the same depth adjustment across the pelvis/thigh join and side trim.
    x,y,z=p
    if not man and 465<y<655 and z<0:
        lift=smooth(465,557,y)*smooth(655,570,y)
        p.z-=lift*smooth(0,-60,z)*(8+3*exp(-sq((abs(x)-39)/30)))
    return p

def pelvis(t,y,man):
    # Continuous Y junction. At the last ring the two inner seams meet at one point.
    if y<=552:return seat(chest(t,y,man),man)
    s=1 if t>=0 else -1
    u=abs(t)
    p=chest(t,552,man)
    a=u*2-pi/2
    w=51 if man else 56.9
    q=V((s*w*(1+sin(a)),603,cos(a)*(57 if cos(a)>0 else 61)))
    k=clamp((y-552)/51)
    f=k*k*(1.84-.84*k)
    r=p.lerp(q,f)
    r.y=y
    r.z+=sin(k*pi)*min(1,abs(r.x)/27)*cos(u)*4
    return seat(r,man)
def surface(x,y,man):
    lo=-pi*.5; hi=pi*.5
    for _ in range(12):
        t=(lo+hi)/2
        if pelvis(t,y,man).x<x:lo=t
        else:hi=t
    return pelvis((lo+hi)/2,y,man)

def upper(man):
    global weight,side
    for s in (-1,1):
        side=('M' if man else 'F')+('L' if s>0 else 'R')
        def trunk(p):
            if p[1]>515:return leg_weight(p)
            return body_weight(p)
        weight=trunk
        rows=[250,264,271,282,290,302,316,327,342,355,364,373,384,396,410,424,440,451,460,472,484,496,510,524,537,552,562,572,581,589,595,600,603]
        # At the split use the same 40-vertex ring as the top of each thigh.
        grid([[pelvis(s*t,y,man) for t in steps(0,pi,40)] for y in rows],CLOTH,FABRIC,False,False,(s,0,0))
        # Narrow quilted expansion panels bridge the waist and hip.
        def inset(u,y):
            k=smooth(329,415,y)
            span=.255+.316*k-.273*smooth(516,600,y)
            a=pi/2+u*span
            p=pelvis(s*a,y,man)
            v=V((s*sin(a),0,cos(a)))
            return p+v*(1.35+1.15*(.5+.5*cos((y-336)*tau/14))**.6)
        patch(inset,steps(-1,1,6),steps(337,603,76),RIB,RUBBER,(s,0,0))
        for i in [-1,1]:pipe([inset(i,y) for y in steps(337,603,33)],1.36,CLOTH,SEAM,6,.66)
        for y in range(343,602,14):
            pipe([inset(a,y) for a in steps(-1,1,6)],.76,RIB,SEAM,5,.24)
        pipe([pelvis(s*1.02,y,man) for y in steps(289,423,23)],1.08,CLOTH,SEAM,6,.74)
    weight=body_weight
    pipe([chest(0,y,man) for y in steps(282,405,25)],.82,CLOTH,SEAM,6,.76)
    for s in (-1,1):
        pipe([chest(s*t,268+20*cos(t)**2,man) for t in steps(0,pi,36)],1.83,CLOTH,SOFT,7,.69)
    # Collar and compression rings.
    weight='Chest'
    loft([(235,0,37,0,34),(254,0,46,0,43),(278,0,51,0,47),(289,0,47,0,40)],RIB,RUBBER,36,shade=.45)
    for i in range(3):
        y=241+i*14;w=45+i*2
        loft([(y,0,w-2,0,w-1),(y+2,0,w+1,0,w+9),(y+8,0,w+1.4,0,w+11),(y+13,0,w,0,w+9),(y+14,0,w-2,0,w+6)],RIB,RUBBER,36)
    pipe([(0,241,54),(0,259,58),(0,275,60),(0,284,56)],1.05,RIB,SEAM,6,.29)

def trim(man,version):
    global weight,side
    side=('M' if man else 'F')+'R'
    def trim_weight(p):return leg_weight(p) if p[1]>515 else body_weight(p)
    weight=trim_weight
    if version==0:
        # The sash is patterned directly on the torso. Zipper travel follows its inner welt.
        keys=[(274,58,72),(289,42,75),(319,15,73),(353,-9,68),(387,-23,57),(418,-33,43),(452,-43,31),
              (481,-55,15),(507,-72,-6),(537,-91,-40),(565,-96,-74),(586,-97,-96)]
        if man:keys=[(268,61,82),(290,45,82),(346,14,68),(408,-26,45),(476,-64,10),(532,-90,-33),(579,-96,-79),(594,-96,-95)]
        ys=steps(keys[0][0],keys[-1][0],67)
        def cut(u,y):
            a,b=curve(keys,y)
            p=surface(mix(a,b,u),y,man)
            return p+V((.012*p.x,0,2.2+1.5*sin(pi*u)+2.7*smooth(295,270,y)))
        patch(cut,steps(0,1,14),ys,TRIM,SOFT)
        for u in [0,1]:
            pipe([cut(u,y) for y in ys],1.6,TRIM,SEAM,7,.57)
        # Recessed gunmetal track, twin stitched rails and individual teeth.
        def track(y):return cut(.185,y)+V((0,0,1.23))
        zy=steps(300,548,52)
        pipe([track(y) for y in zy],4.1,8,RUBBER,9,.36)
        for s in (-1,1):
            pipe([track(y)+V((s*4.5,s*2,1.4)) for y in zy],1.36,8,CHROME,6,1.28)
            pipe([track(y)+V((s*7,s*2,1)) for y in zy],.7,TRIM,SEAM,5,.78)
        for i in range(69):
            pos=track(306+i*3.43)
            pipe([pos+V((-2.44,-1.1,3.8)),pos+V((2.44,1.1,3.8))],1.09,8,CHROME,5,1.86)
        p=track(301)
        panel(p.x,p.y,p.z+5,16,14,8,4,8,CHROME,1.33,.48)
        for s in (-1,1):pipe([p+V((s*3,3,9)),p+V((s*4-5,16,10)),p+V((-6,18,10))],1.8,8,CHROME)
    else:
        for s in (-1,1):
            side=('M' if man else 'F')+('L' if s>0 else 'R')
            def plate(u,y):
                p=chest(s*(u*.95+.08),y,man)
                p.z+=4+3*sin(pi*u)
                return p
            patch(plate,steps(0,1,17),steps(319,388,12),TRIM,SHELL)
            for y in (319,388):pipe([plate(t,y) for t in steps(0,1,20)],2,8,RUBBER)
            for y in (350,362):pipe([plate(t,y)+V((0,0,1.7)) for t in steps(.16,.71,14)],2,8,SHELL)
            panel(64*s,532,55,52,57,24,9,POUCH,SOFT,1,.08*s)
            panel(64*s,516,68,54,22,11,6,POUCH,SOFT,1.18,.08*s)
            panel(64*s,526,76,14,15,6,3,8,CHROME)
        pipe([surface(0,y,man)+V((0,0,1)) for y in steps(290,543,38)],3,8,CHROME)
    group('Trim'+('M' if man else 'F')+str(version))

def pad(cx,cy,z,rx,ry,angle):
    # Padded inserts have a recessed gasket, contrast piping and three stitched cushions.
    def at(a,b,d):
        x=rx*a; y=ry*b
        return V((cx+x*cos(angle)-y*sin(angle),cy+x*sin(angle)+y*cos(angle),z+d))
    for radius,top,finish,col,shade in [(1.19,-3,SOFT,CLOTH,.94),(1.055,2,RUBBER,8,.51),(1,5,SOFT,TRIM,1)]:
        rows=[]
        for r,d in [(.88,-25),(1,-8),(.997,-2),(.965,0),(.83,3),(.56,6),(.25,7.1),(.01,7.7)]:
            rows.append([at(r*radius*sin(a),r*radius*cos(a),top+d) for a in steps(0,tau,32)[:-1]])
        grid(rows,col,finish,True,True,(0,-.5,1),shade)
    for v in [-.49,.06,.57]:
        path=[]
        for t in steps(-1,1,17):
            a=t*sqrt(1-v*v)*.967
            b=v+.09*(1-t*t)
            path.append(at(a,b,12.95-7.25*(a*a+b*b)))
        pipe(path,1.57,TRIM,SEAM,8,.73)

def leg(man,s):
    global weight,side
    side=('M' if man else 'F')+('L' if s>0 else 'R')
    weight=leg_weight
    w=51 if man else 56.9
    keys=[(603,w,w,0,57),(626,55 if man else 59,51 if man else 57,1,56),(664,58 if man else 62,49 if man else 54,4,53),
          (702,61 if man else 64,45 if man else 48,7,47),(733,64,40,9,42),(769,66,38,11,40),(803,69,35,6,37),
          (844,74,41,-1,43),(878,77 if man else 81,39,-3,40),(932,81 if man else 88,30,-6,30)]
    @lru_cache(None)
    def profile(y):return curve(keys,y)
    def at(a,y):
        x,w,z,d=profile(y)
        crease=(.8*sin(.24*y+a*1.7)+.45*sin(.34*y-2*a))*(exp(-sq((y-725)/18))+exp(-sq((y-806)/24)))
        p=V((s*(x+(w+crease)*sin(a)),y,z+(d+crease+4*max(0,-cos(a))*smooth(648,603,y))*cos(a)))
        return seat(p,man)
    rows=steps(603,707,9)+steps(711,810,20)+steps(816,932,14)
    grid([[at(a,y) for a in steps(-pi/2,3*pi/2,40)[:-1]] for y in rows],CLOTH,FABRIC,True,False,(s,0,0))
    def inset(u,y):
        a=pi/2+u*.625
        return at(a,y)+V((s*sin(a),0,cos(a)))*(1.5+1.2*(.5+.5*cos((y-336)*tau/14)))
    patch(inset,steps(-1,1,6),steps(602.7,731,39),RIB,RUBBER,(s,0,0))
    for y in range(609,731,14): pipe([inset(i,y) for i in steps(-1,1,6)],.78,RIB,SEAM,5,.23)
    for i in [-1,1]:
        pipe([inset(i,y) for y in steps(603,733,14)],1.3,CLOTH,SEAM,6,.71)
        pipe([at(.95*i,y) for y in steps(795,911,18)],1.16,CLOTH,SEAM,6,.7)
    def hem(cy,r,col,shade):
        loft([(cy+v,s*profile(cy+v)[0],profile(cy+v)[1]+o,profile(cy+v)[2],profile(cy+v)[3]+o)
              for v,o in [(-r,-2),(-r+2,2.5),(-r+4,4.3),(r-4,4.3),(r-2,3),(r,-1)]],col,SOFT,32,shade=shade)
    hem(724,11,CLOTH,.88);hem(889,8,CLOTH,.86)
    pad(s*66,771,48,36,42,-s*.093)

def sleeve(man,s):
    global weight,side
    side=('M' if man else 'F')+('L' if s>0 else 'R')
    weight=arm_weight
    delta=22 if man else 0
    keys=[(285,71,9,0,17),(295,83,24,0,30),(315,88,34,0,39),(340,96,36,0,41),(376,106,35,0,40),
          (400,114,36,0,38),(419,122,34,0,35),(438,127,32,0,33),(457,134,33,0,34),(481,141,31,3,33),
          (506,150,31,7,32),(535,157,27,11,29),(556,163,24,13,25),(590,168,23,14,23)]
    @lru_cache(None)
    def profile(y):return curve(keys,y)
    def at(a,y,distance=0):
        x,w,z,d=profile(y)
        ease=exp(-sq((y-419)/26))*(1.22*sin(.31*y+3*a)+.9*sin(.43*y-3*a))
        return V((s*(x+delta+(w+distance+ease)*sin(a)),y,z+(d+ease+distance)*cos(a)))
    grid([[at(a,y) for a in steps(0,tau,28)[:-1]] for y in steps(285,590,42)],CLOTH,FABRIC,True,True,(0,0,-1))
    for i in (-1,1):
        pipe([at(.63 if i==1 else 2.4,y,.3) for y in steps(314,420,18)],1.45,CLOTH,SEAM,6,.76)
    def cap(u,v):
        a=.04+2.67*u
        y=294+v*61+6*sin(pi*u)
        return at(a,y,3.8+3*sin(v*pi)*sin(u*pi))
    patch(cap,steps(0,1,14),steps(0,1,8),CLOTH,SOFT,(s,0,0),.99)
    for u in (0,1):pipe([cap(u,v) for v in steps(0,1,10)],2,CLOTH,SEAM,6,.67)
    for v in (0,.34,.66,1):pipe([cap(u,v) for u in steps(0,1,17)],1.9 if v in (0,1) else 1.15,CLOTH,SEAM,7,.78)
    def cuff(y,h,w,col,finish=SOFT,shade=1):
        def point(a,b,d):
            p=at(a,y+b,d)
            p.y-=sin(a)*8
            return p
        grid([[point(a,t,k) for a in steps(0,tau,28)[:-1]] for t,k in
              [(-h,-3),(-h,w-2),(-h+2,w),(h-2,w),(h,w-2),(h,-3)]],col,finish,True,True,(0,0,-1),shade)
    cuff(420,6,4,CLOTH,SOFT,.79)
    cuff(491,6,3,CLOTH,SOFT,.83)
    cuff(520.1,27,3,TRIM)
    cuff(547,7,3.35,8,CHROME,.78)
    cuff(569,16,6.3,TRIM)
    cuff(584,3,6.8,TRIM,SEAM,.84)
    panel(s*(153+delta),517,40,33,48,10,7,TRIM,SHELL,1,-s*.278)
    panel(s*(153+delta),517,44,25,39,6,5,TRIM,SOFT,.93,-s*.278)
    pad(s*(134+delta),458,31,31,27,-s*.388)
    # Cupped glove. Four flexed fingers and a separate opposable thumb.
    weight=side+'Hand'
    x=167+delta
    loft([(y,s*(x+xx),w,z,d) for y,xx,w,z,d in [(573,-1,23,13,20),(589,1,25,15,22),(610,4,25,18,23),
        (631,6,23,21,21),(646,6,21,22,17),(651,6,16,22,14)]],GLOVE,SOFT,24,.82)
    panel(s*(x+12),613,38,19,40,8,5,GLOVE,SHELL,.94,-s*.1)
    for j in range(4):
        a=j/3
        start=x+12-a*14
        z=37-j*10.3
        y=695+7*sin(a*pi)-9*a
        pts=[(start,630,z),(start+1,649,z+1),(start-2,661,z+2),(start-10,675-5*a,z+3),(start-21,y-5,z+4),(start-27,y,z+5)]
        path=[V((s*u,v,t)) for u,v,t in pts]
        pipe(path[:4],[9.7,10.2,9.9,9.1],GLOVE,SOFT,11)
        pipe(path[3:]+[path[-1]+V((-s*3,2,0))],[9.7,9.15,7.3,3],CLOTH,SOFT,11)
        pipe([path[3]+V((0,-2,0)),path[3]+V((0,1,0))],9.8,GLOVE,SEAM,10,.65)
    thumb=[V((s*(x+dx),y,z)) for dx,y,z in [(-13,598,20),(-22,611,21),(-27,630,26),(-30,642,30),(-33,655,32),(-34,662,32),(-34,665,32)]]
    pipe(thumb[:4],[14,14,12.3,11.7],GLOVE,SOFT,13)
    pipe(thumb[2:],[12.9,12.4,11.5,8,3],CLOTH,SOFT,13)

def boots(man,s,version):
    global weight,side
    side=('M' if man else 'F')+('L' if s>0 else 'R')
    weight=leg_weight
    x=(83 if man else 94)
    delta=x-(77 if man else 81)
    shape=[(891,x-delta,43,-5,42),(910,x-.7*delta,47,-4,44),(944,x-.54*delta,43,-4,42),
           (982,x-.28*delta,40,-3,39),(1008,x,41,1,44),(1024,x+1,43,11,53),(1047,x+2,49,24,68),
           (1067,x+3,53,31,76),(1089,x+4,53,30,78),(1101,x+4,54,30,78)]
    @lru_cache(None)
    def profile(y):return curve(shape,y)
    def at(a,y,k=0):
        xx,w,z,d=profile(y)
        sharp=mix(.97,.63,smooth(989,1086,y))
        return V((s*(xx+(w+k)*power(sin(a),sharp)),y,z+(d+k)*power(cos(a),sharp)))
    colors=BOOT if version==0 else BAND
    grid([[at(a,y) for a in steps(0,tau,32)[:-1]] for y in [891,912,933,953,976,996,1009,1017,1025,1034,1044,1054,1064,1075,1088,1099]],BOOT,SOFT,True,True,(0,0,-1))
    def band(ys,c,f=SOFT,shade=1):
        grid([[at(a,y,k) for a in steps(0,tau,32)[:-1]] for y,k in ys],c,f,True,True,(0,0,-1),shade)
    band([(891,-3),(893,2),(898,5),(905,5),(928,5),(935,4),(938,0),(938,-2)],colors)
    for y in [900,933]:band([(y-1.7,4.8),(y,6),(y+1.7,4.8)],colors,SEAM,.85)
    for sign in [-1,1]:pipe([at(sign*1.8,y,0) for y in steps(936,1098,22)],1.8,WELT,SEAM)
    if not version:
        # The swept accent on the upper follows the instep on each foot.
        def flash(t,k):
            y=959+79*t
            a=-.66+1.43*t-.07*sin(t*tau)+(.015+.107*sin(pi*t)**.64)*k
            return at(a,y,1.32)
        patch(lambda u,v:flash(v,u),steps(-1,1,4),steps(0,1,23),FLASH,SHELL)
        for k in [-1,1]:pipe([flash(t,k) for t in steps(0,1,24)],.85,FLASH,SEAM,6,.61)
    else:
        for y in (954,987,1021):
            band([(y-7,-1),(y-6,3),(y+6,3),(y+8,-1)],BAND,RUBBER)
            panel(s*x,y,profile(y)[2]+profile(y)[3]+4,38,16,8,4,WELT,CHROME)
    def toe(a,t):
        return at(a,mix(1035+17*abs(sin(a)),1094,t),2+1.9*sin(t*pi))
    patch(toe,steps(-1.32,1.32,26),steps(0,1,9),FLASH if version else BOOT,SHELL)
    for t in (0,.14):pipe([toe(a,t) for a in steps(-1.32,1.32,30)],1.46,BOOT,SEAM,7,.75)
    weight=side+'Ankle'
    def outsole(y,k,c,shade):
        loft([(a,s*(x+4),b,32,d) for a,b,d in [(y,54,76),(y+2,57,80),(y+k-2,59,82),(y+k,57,82)]],c,RUBBER,32,.58,shade)
    outsole(1090,12,WELT,.79)
    outsole(1098,23,SOLE,1)
    for j in range(4):
        for i in range(5):
            x0=s*(x+4+(j-1.5)*29.2)
            z=30+(i-2)*(31.3 if j in (1,2) else 27.9)
            loft([(1113,x0,14.3,z,15),(1118,x0,14.4,z,15),(1134,x0,13.5,z,14),(1138,x0,10.6,z,12)],SOLE,RUBBER,12,.41,.86 if i%2 else 1)

# Bake ambient occlusion in bind pose. Neighbouring parts supply local contact shadows.
def occlude(names,targets,samples=24):
    vs=[];fs=[]
    for name in names:
        m=pieces[name].data
        start=len(vs)
        vs.extend([v.co.copy() for v in m.vertices])
        fs.extend([tuple(start+i for i in f.vertices) for f in m.polygons])
    bvh=BVHTree.FromPolygons(vs,fs)
    kernel=[]
    for i in range(samples):
        a=i*2.399963
        k=(i+.5)/samples
        kernel.append((cos(a)*sqrt(k),sin(a)*sqrt(k),sqrt(1-k)))
    for name in targets:
        m=pieces[name].data
        values=[]
        for vertex in m.vertices:
            n=vertex.normal.copy().normalized()
            u=n.orthogonal().normalized()
            v=n.cross(u)
            start=vertex.co+n*.0027
            total=0
            for a,b,c in kernel:
                hit=bvh.ray_cast(start,a*u+b*v+c*n,.142)[3]
                if hit is not None:total+=1-hit/.142
            values.append(max(.32,1-1.11*total/samples))
        uv=m.uv_layers[2].data
        for li,loop in enumerate(m.loops):uv[li].uv.y*=values[loop.vertex_index]

# Authoring modules share the grid, weight and group builders above.
for module in (HERE / 'gear.py', HERE / 'outfits.py'):
    exec(compile(module.read_text(encoding='utf8'),str(module),'exec'))

for i in range(4):helmet(i)
for i in range(4,8):field_helmet(i)
for i in range(4):backpack(i)
for man in (False,True):
    sex='M' if man else 'F'
    upper(man)
    for s in [-1,1]:
        leg(man,s)
        sleeve(man,s)
    obj=group('Form'+sex)
    bm=bmesh.new();bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm,verts=bm.verts[:],dist=.000002)
    bm.to_mesh(obj.data);bm.free();obj.data.update()
    for i in range(2):
        trim(man,i)
        for s in [-1,1]:boots(man,s,i)
        group('Boot'+sex+str(i))
    outfit_layers(man)
    print('Form',sex, len(obj.data.vertices),flush=True)
    if not os.getenv('DRAFT'):
        # Interchangeable layers cast no baked shadows on one another.
        base=['Form'+sex,'Helm0']
        occlude(base+['Boot'+sex+'0'],base[:1])
        for prefix,count in [('Trim',5),('Boot',4)]:
            for i in range(count):
                item=prefix+sex+str(i)
                occlude(base+[item],[item])
if not os.getenv('DRAFT'):
    for prefix,count in [('Helm',8),('Pack',4)]:
        for i in range(count):
            item=prefix+str(i)
            occlude(['FormF',item],[item])

# Unity supplies one shader per player. Material indices are only needed for the editable file.
for obj in pieces.values():
    obj['surface_slots']=[f.material_index for f in obj.data.polygons]
    for f in obj.data.polygons:f.material_index=0
bpy.ops.object.select_all(action='SELECT')
bpy.ops.export_scene.fbx(filepath=str(OUT/'SuitKit.fbx'),use_selection=True,object_types={'MESH','ARMATURE'},
    axis_forward='-Z',axis_up='Y',apply_scale_options='FBX_SCALE_UNITS',use_mesh_modifiers=False,
    use_custom_props=False,use_armature_deform_only=True,add_leaf_bones=False,bake_anim=False,colors_type='NONE')
for obj in pieces.values():
    obj.data.polygons.foreach_set('material_index',list(obj['surface_slots']))
    del obj['surface_slots']

# The view model uses a closed right glove, in tool-local space. The handle is
# centred on Z=0. Its radius is 46 mm. No armature is needed for this pose.
def grip():
    global weight
    weight='FRHand'
    def at(x,y,z):
        return V((-x,1138+y,z))
    def roll(points,radii,dye,finish=SOFT,tone=1):
        pipe([at(*p) for p in points],radii,dye,finish,16,tone)
    roll([(56,109,-149),(48,95,-101),(37,82,-65),(26,74,-43)],[43,39,35,31],CLOTH)
    roll([(49,97,-106),(48,95,-102),(42,85,-77),(41,84,-74)],[38,41,39,36],TRIM)
    roll([(42,86,-79),(41,85,-75),(39,83,-71)],[39,40,39],8,CHROME)
    roll([(40,84,-73),(39,83,-70),(36,80,-56),(35,79,-53)],[37,41,40,36],TRIM)
    roll([(39,83,-70),(39,83,-68)],41.6,TRIM,SEAM,.66)
    # Palm, padded thenar and overlapping thumb.
    roll([(30,74,-61),(30,71,-43),(32,66,-20),(33,62,3),(33,62,15)],
         [27,30,33,32,26],GLOVE)
    roll([(26,62,-45),(13,53,-42),(-1,49,-38),(-11,48,-34),(-17,48,-30),(-21,48,-26)],
         [20,19,17,15,14.4,14],GLOVE)
    roll([(-17,48,-30),(-21,48,-26),(-28,49,-19),(-32,50,-11),(-33,51,-5),(-33,52,-1),(-33,52,1.5)],
         [14,14.1,14,13,10,7,2],CLOTH)
    roll([(-16,48,-31),(-17,48,-30),(-20,48,-27),(-21,48,-26)],[14.3,15.6,15.6,14.1],GLOVE,SEAM,.71)
    # Curl the four fingers around the far side. Orange rubber covers the tips.
    for j in range(4):
        y=38+j*17
        k=1-.035*j
        roll([(41,y-1,-9),(42,y,4),(33,y,22),(24,y+1,29),(9,y+1,35),(-7,y+2,34)],
            [12,12,11,10.8,10.7,10.4],GLOVE)
        roll([(9,y+1,35),(7,y+1,35)],10.9,GLOVE,SEAM,.67)
        roll([(-6,y+2,34),(-20*k,y+2,30),(-29*k,y+1,21),(-33*k,y,9),(-33*k,y,2),(-31*k,y,-4),(-29*k,y,-6),(-28*k,y,-7.5)],
            [10.9,10.6,10.5,10,10,8.4,6,1.3],CLOTH)
    obj=group('FlightGlove')
    obj.parent=None
    obj.modifiers.clear()
    obj.vertex_groups.clear()
    if not os.getenv('DRAFT'):occlude([obj.name],[obj.name])
    slots=[f.material_index for f in obj.data.polygons]
    for f in obj.data.polygons:f.material_index=0
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.ops.export_scene.fbx(filepath=str(OUT/'SuitGrip.fbx'),use_selection=True,object_types={'MESH'},
        axis_forward='-Z',axis_up='Y',apply_scale_options='FBX_SCALE_UNITS',bake_space_transform=True,
        use_mesh_modifiers=False,bake_anim=False,colors_type='NONE')
    obj.data.polygons.foreach_set('material_index',slots)

grip()

# Side-by-side, editable characters in the source file. Hidden alternatives stay bound to the rig.
pair=bpy.data.collections.new('Expedition crew')
scene.collection.children.link(pair)
for obj in list(scene.collection.objects):
    pair.objects.link(obj);scene.collection.objects.unlink(obj)
for name,obj in pieces.items():
    show=name in ('FormF','Helm0','Pack0','TrimF0','BootF0')
    obj.hide_set(not show); obj.hide_render=not show
other=rig.copy();other.data=rig.data.copy();other.name='Surveyor Male'
pair.objects.link(other)
for name in ['FormM','Helm0','Pack0','TrimM0','BootM0']:
    obj=pieces[name].copy();obj.parent=other;obj.modifiers[0].object=other
    pair.objects.link(obj)
    obj.hide_set(False);obj.hide_render=False
rig.location.x=-.45;other.location.x=.45
for ob in [rig,other]:ob.hide_set(True)
bpy.ops.object.select_all(action='DESELECT')
scene.world=bpy.data.worlds.new('Studio')
scene.world.use_nodes=True
next(n for n in scene.world.node_tree.nodes if n.type=='BACKGROUND').inputs[0].default_value=(.22,.26,.33,1)
for i,(pos,power,size,tint) in enumerate([((-2,-3,3.5),154,2.2,(1,.82,.71)),((2,-2,2),57,2,(.72,.91,1)),((0,1.25,2.8),270,1.9,(1,.94,.83))]):
    light=bpy.data.lights.new('Softbox '+str(i),'AREA');light.energy=power;light.color=tint;light.size=size
    ob=bpy.data.objects.new(light.name,light);scene.collection.objects.link(ob)
    ob.location=V(pos);ob.rotation_euler=(V((0,0,1))-ob.location).to_track_quat('-Z','Y').to_euler()
    ob.hide_set(True)
cam=bpy.data.cameras.new('Front elevation')
cam.type='ORTHO';cam.ortho_scale=2.12
ob=bpy.data.objects.new(cam.name,cam);scene.collection.objects.link(ob);scene.camera=ob
ob.location=(0,-5,.9);ob.rotation_euler=(pi/2,0,0);ob.hide_set(True)
scene.view_settings.view_transform="Khronos PBR Neutral"
scene.render.resolution_x=1400;scene.render.resolution_y=1400
scene.render.engine='CYCLES';scene.cycles.samples=16;scene.render.film_transparent=True
for area in bpy.context.screen.areas:
    if area.type=='VIEW_3D':
        space=area.spaces.active
        space.region_3d.view_rotation=(.7071068,.7071068,0,0)
        space.region_3d.view_location=(0,0,.9)
        space.region_3d.view_distance=2.31
        space.region_3d.view_perspective='ORTHO'
        space.shading.color_type='VERTEX'
        space.shading.show_cavity=True
        space.overlay.show_overlays=False
bpy.ops.wm.save_as_mainfile(filepath=str(HERE/'Surveyors.blend'),compress=True)
