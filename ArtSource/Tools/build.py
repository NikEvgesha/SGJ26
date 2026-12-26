"""Blender 4.5 -b --factory-startup -P ArtSource/Tools/build.py

The grip is the origin. Work in Unity axes, in millimetres. Export one
single-material mesh per tool. Only the studio duplicates are posed.
"""
import bpy
import bmesh
import numpy as np
from contextlib import contextmanager
from math import sin, cos, pi, sqrt
from mathutils import Vector as V, Matrix
from mathutils.bvhtree import BVHTree
from pathlib import Path

here = Path(__file__).resolve().parent
assets = here.parent.parent / 'Assets' / 'Resources'
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.preferences.filepaths.save_version = 0
scene = bpy.context.scene
tau = 2*pi
# High byte selects a FieldPaint shader finish, lower bytes are sRGB.
ivory, orange, teal, blue = 0xffe4c5, 0xff5a14, 0x0a676b, 0x1295a1
steel, brass, chrome = 0x146555c, 0x1e4954d, 0x1c9c5b8
rubber, grip, dark = 0x219353b, 0x2254950, 0x20a1920
glass, fire, water, active = 0x313cfeb, 0x4ff9620, 0x527eafe, 0x6ffb736
levels = (0x8ffb736, 0x9ffb736, 0xaffb736)
parts = []
kit = []

def seq(lo, hi, n):
    return [lo+(hi-lo)*i/n for i in range(n+1)]

def strip(c, rows, loop=False):
    n = len(rows[0])
    vs = [p for row in rows for p in row]
    fs = []
    for k in range(len(rows) if loop else len(rows)-1):
        a = k*n
        b = (a+n)%len(vs)
        fs.extend([(a+i, a+(i+1)%n, b+(i+1)%n, b+i) for i in range(n)])
    if not loop:
        fs.extend([tuple(reversed(range(n))),tuple(range(len(vs)-n,len(vs)))])
    parts.append((vs,fs,c))

@contextmanager
def frame(x=0,y=0,z=0,yaw=0,pitch=0,roll=0):
    first = len(parts)
    yield
    r = Matrix.Rotation(yaw,3,'Y') @ Matrix.Rotation(pitch,3,'X') @ Matrix.Rotation(roll,3,'Z')
    pos = V((x,y,z))
    for vs,fs,c in parts[first:]:
        vs[:] = [pos + r @ V(p) for p in vs]

def rect(w,h,r,segments=3):
    r = min(w*.493,h*.493,r)
    return [(sx*(w/2-r)+r*cos(a),sy*(h/2-r)+r*sin(a))
            for k,(sx,sy) in enumerate(((1,1),(-1,1),(-1,-1),(1,-1)))
            for a in seq(k*pi/2,(k+1)*pi/2,segments)]

def shell(c,sections,n=4):
    # Loft a succession of rounded transverse sections along the barrel.
    strip(c,[[(x,y+cy,z) for x,y in rect(w,h,r,n)] for z,w,h,r,cy in sections])

def plate(c,x,y,z,w,h,d,r=3,n=2):
    b = min(d*.32,r*.55)
    rows = []
    for t,k in ((-d/2,b),(-d/2+b,0),(d/2-b,0),(d/2,b)):
        rows.append([(x+u,y+v,z+t) for u,v in rect(w-2*k,h-2*k,r-k,n)])
    strip(c,rows)

def path(c,points,r,n=9,loop=False):
    points = list(map(V,points))
    rows = []
    u = None
    for i,p in enumerate(points):
        after = points[(i+1)%len(points)] if loop else points[min(i+1,len(points)-1)]
        before = points[i-1] if loop or i else p
        tangent = (after-before).normalized()
        u = (tangent.orthogonal() if u is None else u-tangent*tangent.dot(u)).normalized()
        v = tangent.cross(u)
        radius = r[i] if isinstance(r,list) else r
        rows.append([p + radius*(u*cos(a)+v*sin(a)) for a in seq(0,tau,n)[:-1]])
    strip(c,rows,loop)

def turn(c,profile,n=24,loop=False):
    strip(c,[[(r*cos(t),r*sin(t),z) for t in seq(0,tau,n)[:-1]] for z,r in profile],loop)

def ring(c,z,r,length=6,bevel=1.5,n=24):
    b = min(bevel,length*.4)
    a = length/2
    turn(c,[(z-a,r-b),(z-a+b,r),(z+a-b,r),(z+a,r-b)],n)

def bolt(x,y,z,size=3):
    with frame(x,y,z):
        turn(dark,[(-2,size*1.28),(1,size*1.28)],10)
        turn(chrome,[(.5,size),(2,size)],8)
        turn(steel,[(1.7,size*.54),(2.1,size*.54)],6)

def handgrip(col):
    # The closed glove from Surveyors wraps the barrel at y=-60..-135.
    # Keep the root, knuckle clearance and heel independent of the engine.
    with frame(pitch=pi/2):
        shell(steel,[(21,67,58,20,0),(42,78,74,24,0),(61,73,65,20,0)])
        shell(col,[(35,77,72,24,0),(41,81,76,23,0),(52,78,73,22,0),(54,72,70,21,0)])
        shell(rubber,[(52,72,64,22,0),(88,68,62,23,-1),(130,70,62,22,-3),
                      (153,76,68,22,-5)])
        for j in range(7):
            y = 67+j*12
            plate(grip,0,-2,y,72,65,5,20)
        plate(steel,0,-4,151,78,73,12,22)
        plate(col,0,-5,161,84,78,17,20,3)
        plate(dark,0,-5,170,70,66,7,17)
    # Trigger and finger stop, tucked inside the guard.
    path(orange,[(0,-35,47),(0,-57,51),(0,-72,54),(0,-81,63)],7,10)
    path(steel,[(0,-145,20),(0,-142,44),(0,-128,68),(0,-94,84),
                (0,-64,84),(0,-49,78),(0,-26,68)],8,10)
    path(col,[(0,-124,70),(0,-94,85),(0,-65,85)],8.7,10)

def dial(cy,z,size):
    # Rear instrument. The centre and rim use the active circuit colour.
    # Only the three cells on the upper arc respond to the player's rank.
    with frame(0,cy,z,yaw=pi):
        turn(rubber,[(-14,size*.88),(-4,size),(2,size),(5,size*.93)])
        ring(chrome,4,size*.96,4)
        ring(dark,6,size*.86,3)
        r = size*.48
        turn(active,[(7,r-2),(8.5,r-2),(8.5,r),(7,r)],24,True)
        for i,col in enumerate(levels):
            a = (i-1)*.57
            with frame(roll=-a):
                plate(col,0,size*.664,7.7,size*.283,size*.143,2.7,1.9)
        for i in (-1,1):
            for j in range(4):
                with frame(roll=i*(1.16+j*.323)):
                    plate(chrome,0,size*.66,7.58,2,size*.13,1.8,.84,1)
        # A small sunburst, with clear negative space around the needle.
        with frame(roll=-.55):
            plate(active,0,r*.39,8,3.1,r*1.05,3.1,1)
        ring(active,8,r*.31,3.3,1,12)

def window(x,y,z,sgn,hot=True):
    # Side hatch, stamped with either a droplet or three heat waves.
    with frame(sgn*x,y,z,yaw=sgn*pi/2):
        turn(steel,[(-9,20),(1,22),(4,20)],24)
        ring(ivory,4,18,5,1.6,22)
        ring(teal if not hot else orange,6.5,14,3,1,22)
        if hot:
            for i in (-1,0,1):
                path(ivory,[(5*i+1.4*sin(t),t*2.44,8.1) for t in seq(-pi,pi,7)],1.5,6)
        else:
            with frame(0,0,8,pitch=-pi/2):
                turn(ivory,[(-8,2),(-6,6),(-3,7),(1,6),(10,.6)],12)

def emitter(z,r,wet):
    # The recessed face and nozzle lip finish exactly at the effect origin.
    # Open annular profiles preserve a physical bore at oblique angles.
    col = water if wet else fire
    with frame(0,0,z):
        turn(steel,[(-15,.67*r),(-17,r*.92),(-14,r),(-3,r),(0,r*.91),
                    (0,r*.74),(-3,r*.69)],26,True)
        ring(dark,-9,r*.76,8,2)
        ring(col,-5,r*.53,4,1)
        if wet:
            for j in range(7):
                with frame(roll=tau*j/7):
                    with frame(0,r*.59,0):
                        turn(chrome,[(-8,r*.131),(-1,r*.117)],9)
                        turn(water,[(-2,r*.081),(-.8,r*.064)],9)
        else:
            ring(rubber,-3,r*.35,4,1)
            ring(fire,-2,r*.25,3,1)

def burner():
    handgrip(orange)
    shell(ivory,[(-48,64,61,26,0),(-43,76,72,31,0),(-33,82,78,34,0),
                 (41,82,78,34,0),(58,74,72,32,0),(62,60,60,29,0)])
    plate(teal,0,0,-40,84,79,13,33,4)
    dial(0,-48,29)
    for s in (-1,1):
        window(40,0,20,s)
        with frame(s*40,0,-12,yaw=s*pi/2):
            for y in (-8,0,8):
                plate(steel,0,y,0,13,4,4,1.9)
    plate(steel,0,35,3,38,15,53,6)
    plate(orange,0,44,-1,32,13,35,6)
    for j in range(3):
        plate(rubber,0,50,-10+j*9,21,3,5,1)
    turn(orange,[(59,32),(67,34),(77,32),(90,18)])
    plate(steel,0,0,60,80,78,9,36,4)
    ring(steel,85,24,12)
    turn(brass,[(85,14),(145,14),(158,22)])
    for j in range(4):
        ring(steel,97+12*j,18,6,1.5,18)
    path(brass,[(0,-20,67),(0,-29,88),(0,-30,119),(0,-27,139),(0,-13,160)],4.8)
    ring(steel,148,22,16)
    turn(orange,[(149,22),(153,26),(173,26),(185,30),(189,28)])
    for j in range(8):
        with frame(roll=j*pi/4):
            plate(rubber,0,25,165,7,5,18,2)
    ring(fire,182,30,5)
    emitter(202,30,False)
    collect('Burner')

def lance():
    handgrip(orange)
    # Tapered insulated combustor. Its carrying arch clears the cooling stack.
    shell(ivory,[(-74,91,84,37,7),(-68,112,102,41,7),(-51,124,117,47,8),
                 (67,124,117,47,8),(108,110,105,44,4),(116,95,90,42,0)],5)
    plate(orange,0,7,-58,125,118,22,49,4)
    dial(7,-75,41)
    for s in (-1,1):
        window(61,7,9,s)
        with frame(59*s,11,61,yaw=s*pi/2):
            plate(steel,0,0,-2,56,43,9,11)
            for j in range(4):
                with frame((j-1.5)*11,0,3,roll=-s*.25):
                    plate(dark,0,0,0,7,30,6,3)
                    plate(fire,0,0,3,3,24,2,1)
            bolt(-18,17,2,2.4)
            bolt(19,-17,2,2.4)
        path(brass,[(s*32,-28,-34),(s*49,-45,-17),(s*52,-49,12),
                    (s*52,-49,96),(s*42,-38,134),(s*28,-25,166)],7,12)
        with frame(52*s,-49,0):
            for z in (21,88):
                ring(steel,z,10,10,2,14)
    path(steel,[(0,53,-26),(0,77,-15),(0,89,5),(0,89,85),(0,84,100),
                (0,62,116),(0,49,122)],15,14)
    plate(orange,0,88,47,39,32,89,14,3)
    for j in range(6):
        plate(rubber,0,102,19+j*11,25,6,5,2)
    turn(orange,[(105,47),(115,58),(144,57),(156,45)])
    plate(steel,0,1,111,122,122,12,55,5)
    ring(steel,152,52,16)
    turn(fire,[(151,32),(298,32)])
    for j in range(6):
        z = 172+j*20
        turn(steel,[(z-6,33),(z-4,45),(z+2,47),(z+6,44)],24)
        ring(brass,z+3,47,4,1)
    turn(rubber,[(265,32),(285,51),(315,51)])
    ring(orange,285,54,12)
    ring(fire,307,52,18)
    turn(steel,[(308,41),(341,43),(364,51)])
    for j in range(6):
        with frame(roll=tau*j/6):
            shell(ivory,[(287,32,12,5,48),(295,38,21,7,49),(326,38,23,7,51),
                         (355,34,21,6,55),(361,31,13,5,55)],2)
            plate(orange,0,62,335,18,6,29,3)
            with frame(0,60,310,pitch=-pi/2):
                bolt(0,0,0)
    emitter(372,57,False)
    collect('Lance')

def spray():
    handgrip(blue)
    # Hydrostatic bulb, sight glass, scales and a captive filling cap.
    shell(teal,[(-62,71,69,32,1),(-49,97,89,37,2),(-25,105,92,38,2),
                (94,105,92,39,2),(108,96,89,39,1),(115,79,78,36,0)])
    plate(ivory,0,2,-43,108,96,20,38,4)
    dial(0,-62,34)
    with frame(0,0,57,pitch=-pi/2):
        ring(steel,39,60,21)
        ring(ivory,49,64,15)
        turn(glass,[(46,53),(57,59),(71,60),(82,58),(94,52),(104,43),(110,33),(113,23)],30)
        ring(rubber,109,29,8)
        ring(orange,118,32,13,3)
        ring(chrome,124,24,6)
        for i in range(12):
            with frame(roll=tau*i/12):
                plate(teal,0,31,118,6,5,9,2)
        for j in range(4):
            with frame(roll=pi/4+j*pi/2):
                path(ivory,[(0,58,49),(0,61,64),(0,60,81),(0,54,95),(0,42,106),(0,24,113)],5,9)
    for s in (-1,1):
        window(51,-4,17,s,False)
        with frame(s*51,-2,71,yaw=s*pi/2):
            plate(dark,0,0,-1,42,27,8,11,3)
            for j in range(3):
                plate(water,11*(1-j),0,3,6,15,4,2.6)
        with frame(59*s,71,57,yaw=s*pi/2):
            for j in range(4):
                plate(ivory,0,j*8-12,0,19 if j%2==0 else 10,2.8,8,1)
        path(blue,[(35*s,-22,26),(43*s,-35,39),(46*s,-49,81),
                   (45*s,-51,120),(34*s,-40,148),(20*s,-19,168)],6.5)
    turn(ivory,[(106,40),(116,46),(141,43),(168,27)])
    plate(steel,0,0,110,103,98,12,43,4)
    ring(blue,150,42,13)
    turn(chrome,[(149,23),(201,23),(218,34)])
    ring(water,173,26,21)
    for i in range(6):
        with frame(roll=tau*i/6):
            plate(teal,0,25,178,8,9,49,3)
    ring(steel,196,32,14)
    turn(blue,[(199,24),(213,36),(243,44),(258,40)])
    for i in range(12):
        with frame(roll=tau*i/12):
            path(ivory,[(0,32,211),(0,43,235),(0,44,248)],4,7)
    ring(ivory,252,47,16,4)
    ring(water,260,46,5)
    emitter(275,46,True)
    collect('Water')

def duo():
    handgrip(teal)
    # Mirrored circuits on a single grip. A bridge and split saddle support
    # separate pressure vessels, feed lines and their matching forward heads.
    shell(ivory,[(-81,107,74,30,0),(-74,134,86,33,2),(-38,156,96,36,3),
                 (66,162,97,34,3),(99,152,79,30,2),(109,132,70,29,0)])
    plate(steel,0,3,-64,146,92,20,34,4)
    dial(0,-83,34)
    for s in (-1,1):
        wet = s>0
        lamp = water if wet else fire
        col = blue if wet else orange
        with frame(49*s,0,0):
            ring(col,-76,17,16,3)
            ring(dark,-84,14,7)
            ring(lamp,-87,9,4)
        with frame(40*s,0,0):
            turn(rubber,[(68,31),(93,38),(151,38),(176,31)])
            turn(col,[(83,35),(93,40),(136,40),(141,33)])
            for j in range(3):
                ring(steel,142+j*12,36,7)
            turn(brass if not wet else chrome,[(155,23),(267,23)])
            if wet:
                ring(glass,201,27,69)
                for j in range(5):
                    with frame(roll=tau*j/5):
                        plate(ivory,0,28,201,9,7,69,3)
            else:
                ring(fire,202,24,76)
                for j in range(5):
                    ring(steel,178+j*13,32,8,2)
            ring(col,239,34,17)
            ring(steel,254,33,13)
            turn(ivory,[(253,31),(260,35),(302,35),(317,31)])
            for j in range(6):
                with frame(roll=tau*j/6):
                    plate(col,0,34,282,12,6,36,3)
                    plate(steel,0,37,283,5,3,22,1)
            ring(lamp,310,35,11)
            ring(col,318,38,9)
            emitter(335,37,wet)
        # Secondary cartridges sit on top, just outside the line of sight.
        with frame(s*39,46,0):
            turn(steel,[(-34,19),(-31,24),(-20,30),(2,30)])
            turn(glass if wet else orange,[(-7,21),(-3,26),(10,29),(68,29),
                                           (77,26),(84,21),(88,16)],22)
            for z in (0,69):
                ring(ivory,z,32,12)
            ring(col,-24,28,10)
            ring(lamp,-34,14,5)
            if not wet:
                for j in range(4):
                    ring(brass,16+j*12,30,4,1)
            path(chrome,[(0,0,81),(0,0,97),(0,-7,111),(0,-23,118)],6)
        window(80,3,17,s,not wet)
        with frame(x=79*s,y=3,z=-22,yaw=s*pi/2):
            for j in range(3):
                plate(steel,0,-9+9*j,0,16,5,6,2)
        path(col,[(s*54,-29,18),(s*63,-46,33),(s*65,-54,86),(s*59,-49,126),
                  (s*51,-38,153),(s*47,-26,194)],6)
    plate(steel,0,47,25,24,24,130,8)
    plate(ivory,0,57,17,23,14,91,6)
    for j in range(3):
        plate(levels[j],0,64,-5+19*j,13,5,9,2)
    # Figure-eight support joining the barrels at the impact collars.
    plate(teal,0,0,252,39,37,18,7)
    plate(chrome,0,0,252,31,44,9,6)
    collect('Duo')

def ao(mesh, samples=20):
    bvh = BVHTree.FromPolygons([v.co for v in mesh.vertices],[tuple(f.vertices) for f in mesh.polygons])
    kernel = []
    for i in range(samples):
        t,r = i*2.399963,(i+.5)/samples
        kernel.append((cos(t)*sqrt(r),sin(t)*sqrt(r),sqrt(1-r)))
    values = []
    for vertex in mesh.vertices:
        normal = vertex.normal.copy().normalized()
        u = normal.orthogonal().normalized()
        v = normal.cross(u)
        p = vertex.co + normal*.0006
        total = 0
        for a,b,c in kernel:
            hit = bvh.ray_cast(p,a*u+b*v+c*normal,.045)[3]
            if hit is not None:
                total += 1-hit/.045
        values.append(max(.26,1-1.04*total/samples))
    return values

def collect(name):
    vertices,faces,colors = [],[],[]
    for vs,fs,c in parts:
        start = len(vertices)
        vertices.extend((-x*.001,-z*.001,y*.001) for x,y,z in vs)
        faces.extend([tuple(i+start for i in f) for f in fs])
        colors.extend([c]*len(vs))
    parts.clear()
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices,[],faces)
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm,faces=bm.faces[:])
    bm.to_mesh(mesh)
    bm.free()
    for f in mesh.polygons:
        f.use_smooth = len(f.vertices)==4
    mesh.update()
    paint = np.array(colors,dtype=np.int64)
    rgb = ((paint[:,None]>>np.array([16,8,0])) & 255)/255
    attr = mesh.color_attributes.new(name='Enamel',type='BYTE_COLOR',domain='POINT')
    attr.data.foreach_set('color_srgb',np.c_[rgb,np.ones(len(colors))].astype('f').ravel())
    ids = np.empty(len(mesh.loops),dtype='i')
    mesh.loops.foreach_get('vertex_index',ids)
    values = np.c_[(paint >> 24)/16,ao(mesh)].astype('f')
    mesh.uv_layers.new(name='Finish').data.foreach_set('uv',values[ids].ravel())
    obj = bpy.data.objects.new(name,mesh)
    scene.collection.objects.link(obj)
    kit.append(obj)
    print(name,len(vertices),'vertices,',sum(len(f)-2 for f in faces),'triangles',flush=True)

def studio():
    # Authoring swatches only. The runtime uses one material and one draw call.
    materials = {}
    for i,(label,rough,metallic,emission) in enumerate([
            ('Porcelain',.32,.04,0),('Brushed metal',.25,.67,0),('Grip',.65,0,0),
            ('Liquid',.13,.42,.3),('Hot',.2,.03,1.1),('Cool',.2,.03,1.1),
            ('Mode',.2,.04,1.3),('Lamp',.25,.03,1.1)]):
        mat = bpy.data.materials.new(label)
        mat.use_nodes = True
        tree = mat.node_tree
        bs = next(n for n in tree.nodes if n.type=='BSDF_PRINCIPLED')
        rgb = tree.nodes.new('ShaderNodeVertexColor')
        rgb.layer_name = 'Enamel'
        rgb.location = (-500,300)
        tree.links.new(rgb.outputs[0],bs.inputs['Base Color'])
        bs.inputs['Metallic'].default_value = metallic
        bs.inputs['Roughness'].default_value = rough
        if emission:
            tree.links.new(rgb.outputs[0],bs.inputs['Emission Color'])
            bs.inputs['Emission Strength'].default_value = emission
        materials[i] = mat
    for i,obj in enumerate(kit):
        mesh = obj.data
        for mat in materials.values():
            mesh.materials.append(mat)
        uv = mesh.uv_layers[0].data
        for f in mesh.polygons:
            f.material_index = min(7,round(uv[f.loop_start].uv.x*16))
        # Side-by-side layout; undoing the translations aligns all handles.
        obj.location = (0,(.24 if i%2==0 else -.24)+(.068,.137,.09,.116)[i],.221 if i<2 else -.133)
    scene.world = bpy.data.worlds.new('Satin')
    scene.world.use_nodes = True
    next(n for n in scene.world.node_tree.nodes if n.type=='BACKGROUND').inputs[0].default_value=(.068,.115,.134,1)
    for pos,power,size,color in [((-1.4,.65,1.6),54,1.12,(1,.86,.75)),((-.73,-1,.2),16,.61,(.54,.83,1)),
                                 ((.6,-.21,.72),38,.65,(.85,.96,1)),((-.3,-.5,-.6),8,.9,(1,.7,.44))]:
        light=bpy.data.lights.new('Key','AREA')
        light.energy=power*.76
        light.color=color
        light.size=size
        ob=bpy.data.objects.new(light.name,light)
        scene.collection.objects.link(ob)
        ob.location=V(pos)
        ob.rotation_euler=(-ob.location).to_track_quat('-Z','Y').to_euler()
        ob.hide_set(True)
    camera=bpy.data.cameras.new('Tools')
    camera.type='ORTHO'
    camera.ortho_scale=1.12
    ob=bpy.data.objects.new(camera.name,camera)
    scene.collection.objects.link(ob)
    scene.camera=ob
    ob.location=(-2,-.77,.65)
    ob.rotation_euler=(-ob.location).to_track_quat('-Z','Y').to_euler()
    ob.hide_set(True)
    scene.view_settings.view_transform='Khronos PBR Neutral'
    scene.render.resolution_x=1600
    scene.render.resolution_y=1110
    scene.render.engine='CYCLES'
    scene.cycles.samples=12
    for area in bpy.context.screen.areas:
        if area.type=='VIEW_3D':
            space=area.spaces.active
            space.region_3d.view_rotation=ob.rotation_euler.to_quaternion()
            space.region_3d.view_distance=1.13
            space.region_3d.view_perspective='ORTHO'
            space.shading.color_type='VERTEX'
            space.shading.show_cavity=True
            space.overlay.show_overlays=False

burner()
lance()
spray()
duo()
bpy.ops.object.select_all(action='SELECT')
bpy.ops.export_scene.fbx(filepath=str(assets/'FieldKit.fbx'),use_selection=True,object_types={'MESH'},
    axis_forward='-Z',axis_up='Y',apply_scale_options='FBX_SCALE_UNITS',bake_space_transform=True,
    colors_type='SRGB',bake_anim=False,add_leaf_bones=False)
studio()
bpy.ops.wm.save_as_mainfile(filepath=str(here/'FieldKit.blend'),compress=True)
