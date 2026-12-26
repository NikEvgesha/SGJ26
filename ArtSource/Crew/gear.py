"""Interchangeable equipment for Surveyors. Coordinates and helpers come from build.py."""

def socket(p,axis,profile,zone,finish=SHELL,n=18,shade=1):
    """A turned part, with axial distance/radius pairs measured from the mounting surface."""
    p=V(p)
    normal=V(axis).normalized()
    pipe([p+d*normal for d,r in profile],[r for d,r in profile],zone,finish,n,shade)

def field_helmet(which):
    global weight
    weight='Head'
    # The same head joint, collar seal and sight line as the basic helmet.
    orbit,ray,skate,lynx=[which==i for i in range(4,8)]
    w,h,d,cy=[
        (99,99,103,155),(92,92,105,161),(106,94,100,159),(95,96,100,157)
    ][which-4]
    def shell(a,y,o=0):
        t=(y-cy)/h
        r=sqrt(max(.00008,1-t*t))
        return V(((w+o)*sin(a)*r,cy+(h+o)*t,5+(d+o)*cos(a)*r))
    grid([[shell(a,cy-h*cos(t)) for a in steps(-pi,pi,48)[:-1]]
          for t in steps(.014,pi-.014,30)],0,SHELL,True,True,(0,0,1))

    def crown(u,t,o=1.65):
        width=(.21 if orbit else .32 if ray else .245 if skate else .18)
        k=u*(width+.151*sin(t)**2)
        return V(((w+o)*sin(k),cy-(h+o)*cos(k)*sin(t),5+(d+o)*cos(k)*cos(t)))
    # Swooping centre stripe, with pinstripes on the racing helmet.
    patch(crown,steps(-1,1,10),steps(0,3.54,35),1,SHELL,(0,-1,0))
    for s in (-1,1):
        pipe([crown(s*(1.15 if ray else 1.01),t,1.25) for t in steps(.1,3.5,23)],
             2.65 if ray else 1.42,1 if ray else 2,SHELL,6,.82)
    # Rear comms collar is seated in the back of the dome.
    panel(0,cy+26,9-d,67,30,19,11,2,RUBBER,.51)
    panel(0,cy+26,1-d,58,23,9,9,0)
    for j in (-1,0,1):
        panel(j*14,cy+26,-4-d,10,6,5,2,4 if j==0 else 2,SHINE if j==0 else RUBBER)

    # Shape the mask in spherical coordinates. Keep a continuous optical surface
    # under the brow with a mechanical seat under the rubber gasket all around.
    def lens(u,v,extra=0):
        q=abs(u)
        if orbit:
            a=u*(1.154-.088*(2*v-1)**4)
            top=110+25*q**2
            bottom=224-33*q**2
        elif ray:
            a=u*(1.357-.08*(2*v-1)**4)
            top=149-12*q**2
            bottom=211-48*q**1.5
        elif skate:
            a=u*(1.587-.145*(2*v-1)**6)
            top=121+8*q**4
            bottom=216-20*q**4
        else:
            a=u*(1.29-.06*(2*v-1)**6)
            top=158-34*smooth(.05,.79,q)+10*q**6
            bottom=223-58*q**2
        p=shell(a,mix(top,bottom,v),5.2+extra)
        p.z+=max(0,cos(a))*(2.8+sin(pi*v)*(6 if not skate else 3.2))
        return p
    patch(lens,steps(-1,1,44),steps(0,1,14),3,GLASS)
    perimeter=([(u,0) for u in steps(-1,1,34)]+[(1,v) for v in steps(0,1,10)[1:]]
               +[(u,1) for u in steps(1,-1,34)[1:]]+[(-1,v) for v in steps(1,0,10)[1:]])
    pipe([lens(u,v,-2.6) for u,v in perimeter],6.5 if skate else 5.15,1 if skate else 0,SHELL,8,.87)
    pipe([lens(u,v) for u,v in perimeter],4.1 if skate else 3.1,2,RUBBER,8,.24)
    # Lower colour blocking follows the shell down beyond the chin.
    def jaw(a,t):
        return shell(a,cy+h*sin(t),1.65)
    patch(jaw,steps(-1.62,1.62,34),steps(.48 if ray else .58,1.47,10),1,SHELL,(0,1,1))
    for s in (-1,1):
        axis=(s,0,0)
        for j in range(3):
            pipe([shell(s*t,175+9*j+.7*sin(10*t),1) for t in steps(2.17,2.53-.037*j,6)],2.2,2,RUBBER,6,.38)
        if orbit:
            # Floating gimbal in a concentric enamel earcup with an illuminated hub.
            ear=(s*w,157,1)
            socket(ear,axis,[(-15,31),(-8,37),(2,37),(6,35)],2,RUBBER,28,.56)
            socket(ear,axis,[(3,35),(6,36),(11,34),(14,29)],1,SHELL,28)
            socket(ear,axis,[(12,27),(16,28),(20,23),(21,20)],0,SHELL,28)
            socket(ear,axis,[(20,14),(23,14),(25,12)],2,CHROME)
            socket(ear,axis,[(24,8),(26,8),(27,6)],4,SHINE)
            pipe([shell(s*t,221,1) for t in steps(1.53,2.82,13)],2.3,2,RUBBER,7,.48)
        if ray:
            # Tapered stabilisers run back from circular temple hinges.
            ear=(s*w,166,-5)
            socket(ear,axis,[(-9,23),(0,25),(5,23),(8,17)],2,RUBBER,20,.46)
            socket(ear,axis,[(7,16),(11,15),(12,12)],1)
            socket(ear,axis,[(11,8),(14,7)],4,SHINE)
            loft([(106,s*107,1,-118,3),(110,s*106,3,-113,10),(122,s*102,6,-92,27),
                  (143,s*95,9,-57,41),(161,s*91,10,-35,35),(174,s*87,8,-26,16)],0,SHELL,16,.74)
            pipe([(s*99,164,-14),(s*105,144,-51),(s*108,125,-88),(s*107,109,-116)],[4,5,3,1],1,SHELL,8)
            for j in range(3):
                pipe([shell(s*t,211+7*j-17*t,1.46) for t in steps(.68,1.14,6)],2.1,2,RUBBER,6,.47)
        if skate:
            # Low, wide visor with a clamp over each temple and twin floodlights.
            for j in (-1,1):
                p=lens(.81*s,.5+.5*j,-.4)
                socket(p,(s,0,.28),[(0,5.2),(4,5.2),(6,4)],0,CHROME,10,.83)
            p=(98*s,162,-26)
            socket(p,axis,[(-20,28),(0,30),(8,26),(10,19)],2,RUBBER,22,.64)
            socket(p,axis,[(8,20),(13,18),(14,15)],0)
            for j in range(3):
                pipe([(s*111,153+j*8,-34),(s*112,153+j*8,-18)],2,2,RUBBER,6,.4)
            p=shell(s*.71,103)
            outward=(.41*s,-.095,1)
            socket(p,outward,[(-13,14),(0,18),(15,18),(18,16)],2,SHELL,18)
            socket(p,outward,[(13,18),(18,19),(22,17)],0,CHROME)
            socket(p,outward,[(21,14),(24,14),(27,11),(29,6)],4,SHINE)
        if lynx:
            # Rounded triangular ears swept outwards. Recessed amber pickups
            # follow the soft return of the two-tone inner shell.
            loft([(29,s*90,2,-5,2),(32,s*88,6,-5,5),(52,s*79,15,-6,12),
                  (79,s*70,26,-9,22),(101,s*64,33,-13,29),(118,s*63,28,-15,24)],0,SHELL,18,.73)
            loft([(40,s*88,1,1,1),(47,s*85,5,3,3),(71,s*74,14,6,7),
                  (94,s*69,24,6,10),(103,s*66,22,6,10)],2,RUBBER,14,.74,.47)
            loft([(49,s*85,1,5,1),(72,s*75,10,12,5),(93,s*69,18,12,6),
                  (100,s*68,13,12,5)],1,SHELL,14,.69)
            p=(s*w,158,-6)
            socket(p,axis,[(-8,22),(1,25),(5,21)],2,RUBBER,20,.58)
            socket(p,axis,[(1,20),(7,20),(10,14)],0)
            socket(p,axis,[(9,11),(12,9)],4,SHINE)
            for j in range(3):
                pipe([shell(s*t,197+8*j-6*(t-1),1.28) for t in steps(.88,1.49-.087*j,8)],
                     [1,2,2,2,2,2,2,2,1],2,RUBBER,6,.48)
    if ray:
        # Folded upper and lower skins form a closed sun peak projecting over the mask.
        def peak(u,v):
            p=shell(1.36*u,130+11*u*u,1.65)
            p.z+=(-4+45*v)*(1-.78*u*u)
            p.y+=-6+19*v-10*u*u*v
            p.x*=.97+.11*v
            return p
        grid([[peak(u,t)+V((0,y,0)) for t,y in ((0,-1),(.94,-2),(1,0),(.98,3),(0,5))]
              for u in steps(-1,1,34)],1,SHELL,True,True,(0,-1,1))
        pipe([peak(u,1)+V((0,1,0)) for u in steps(-1,1,34)],2.35,0,SHELL,7)
    if skate:
        p=(0,237,62)
        socket(p,(0,.5,1),[(-20,19),(-4,22),(4,20),(7,17)],2,RUBBER,22,.42)
        socket(p,(0,.5,1),[(5,17),(10,18),(12,16)],0,CHROME)
        socket(p,(0,.5,1),[(11,13),(13,12)],2,RUBBER,18,.41)
        for j in (-1,0,1):
            pipe([(-8,243+j*6,74-j*3),(8,243+j*6,74-j*3)],1.8,0,CHROME,6)
    group('Helm'+str(which))

def backpack(which):
    global weight
    weight='Chest'
    body,trim,metal,glow=range(16,20)
    # Both torso shapes meet the same padded inner shoe. Its outer rim is
    # behind the deepest point of the fabric, including a full crouch.
    panel(0,359,-60,96,110,33,20,metal,RUBBER,.35)
    panel(0,365,-73,126,131,34,21,trim,RUBBER,.59)
    panel(0,363,-84,128,117,32,20,body,SHELL)
    if which==0:
        # Botanical cartridge. Preserve the window bounds expected by the shader.
        panel(0,364,-97,83,126,26,16,metal,CHROME)
        panel(0,364,-108,65,112,24,16,trim,RUBBER,.35)
        panel(0,364,-113,53,99,21,15,glow,SHINE,.66)
        pipe([(0,393,-124),(0,362,-124)],2.6,body,SHELL,8)
        for s in (-1,1):
            pipe([(0,364,-124),(s*7,356,-124),(s*13,351,-124),(s*19,345,-124)],[1,6.8,6,1],body,SHELL,9)
            for j in range(3):
                panel(s*52,343+j*20,-99,16,8,7,3,trim,RUBBER,.6)
            for y in (323,403):
                socket((s*51,y,-99),(0,0,-1),[(-3,4.8),(1,5),(3,4)],metal,CHROME,8)
    if which==1:
        # Vector. Paired thrusters flare out from the housing. Nozzle lips,
        # divergent bells, hot cores and cooling ribs have separate profiles.
        panel(0,361,-110,48,121,42,15,trim)
        for j in range(3):
            y=339+j*16
            for s in (-1,1):
                panel(s*8,y,-132,21,8,6,3,glow if j==0 else body,SHINE if j==0 else SHELL,1,s*.49)
        for s in (-1,1):
            p=V((s*46,357,-116))
            axis=V((s*.18,1,-.24)).normalized()
            socket(p,axis,[(-65,9),(-60,18),(-47,25),(20,26),(30,23)],body,SHELL,22)
            socket(p,axis,[(-50,24),(-46,26),(-36,26),(-34,25)],trim,SHELL,22)
            socket(p,axis,[(12,26),(14,28),(21,28),(25,25)],trim,SHELL,22)
            socket(p,axis,[(20,23),(34,23),(44,16)],metal,CHROME,20)
            for j in (29,36):
                socket(p,axis,[(j,24),(j+4,24)],trim,RUBBER,20,.47)
            socket(p,axis,[(39,16),(54,23),(60,24),(61,22),(56,18)],metal,CHROME,20)
            socket(p,axis,[(55,18),(59,18)],trim,RUBBER,20,.21)
            socket(p,axis,[(58,13),(61,11)],glow,SHINE)
            pipe([(s*57,326,-124),(s*72,341,-120),(s*75,363,-125),(s*66,385,-128)],4,metal,CHROME,7)
    if which==2:
        # Depth. Manifold, twin high-pressure cylinders, rounded tank ends,
        # restraining bands and a mechanical gauge between the bottles.
        panel(0,355,-110,47,102,39,15,trim)
        for s in (-1,1):
            p=(s*38,369,-121)
            axis=(0,1,0)
            socket(p,axis,[(-74,7),(-70,14),(-61,24),(-51,28),(-45,29),(55,29),
                           (61,27),(66,21),(69,12),(70,6)],body,SHELL,24)
            socket(p,axis,[(-81,8),(-80,12),(-71,12)],metal,CHROME,14)
            socket(p,axis,[(-84,7),(-81,9),(-77,9)],trim,SHELL,14)
            socket(p,axis,[(47,29),(50,31),(60,30),(65,26)],trim,RUBBER,22)
            for y in (-37,23):
                socket(p,axis,[(y-8,29),(y-6,31),(y+6,31),(y+8,29)],metal,CHROME,20)
                socket(p,axis,[(y-3,32),(y+3,32)],trim,RUBBER,20,.58)
            panel(s*38,360,-150,11,36,5,5,trim)
            panel(s*38,360,-153,5,29,3,2,glow,SHINE)
            pipe([(s*38,289,-120),(s*24,280,-124),(s*13,284,-129),
                  (s*8,298,-131),(s*6,319,-128),(s*4,331,-129)],4.7,trim,RUBBER,8,.51)
        p=(0,337,-134)
        axis=(0,0,-1)
        socket(p,axis,[(-13,17),(2,20),(10,19),(13,17)],metal,CHROME,20)
        socket(p,axis,[(11,14),(14,14)],trim,RUBBER,18,.44)
        socket(p,axis,[(13,12),(15,11)],glow,SHINE)
        pipe([(-3,341,-149),(7,330,-149)],2.25,metal,CHROME,7,.55)
    if which==3:
        # Relay. A telescopic mast angles away from the helmet and rests in a
        # reinforced side socket. The front has a band meter, speaker and dials.
        panel(0,361,-113,114,109,39,15,trim)
        panel(-4,357,-128,94,89,22,10,body)
        panel(-4,341,-139,79,37,9,8,metal,CHROME)
        panel(-4,341,-144,71,30,6,6,trim,RUBBER,.22)
        for j,k in enumerate((7,12,18,11,7,13,20,18,11)):
            panel(-32+j*7,352-k/2,-148,4,k,4,1.5,glow,SHINE)
        for j in range(4):
            panel(-18,366+j*9,-139,44,5,5,2,trim,RUBBER,.51)
        for j in range(2):
            p=(23,370+20*j,-138)
            socket(p,(0,0,-1),[(-3,10),(4,10),(10,8)],metal,CHROME,14)
            panel(23,p[1],-148,4,12,4,1,trim,RUBBER,.5,.6-j)
        p=V((61,351,-122))
        axis=V((.425,-1,-.47)).normalized()
        socket(p,axis,[(-37,9),(-32,13),(17,13),(20,16),(41,16),(46,12)],metal,CHROME,16)
        socket(p,axis,[(11,14),(31,16)],trim,RUBBER,16,.64)
        socket(p,axis,[(41,11),(54,11),(58,8),(85,7)],trim,RUBBER,14)
        socket(p,axis,[(81,6),(124,5),(125,3.6),(188,3)],metal,CHROME,12)
        for j in (68,78,118,174):
            socket(p,axis,[(j,8 if j<90 else 6),(j+6,8 if j<90 else 6)],trim,SHELL,12)
        socket(p,axis,[(181,4),(187,8),(194,7),(198,3)],glow,SHINE,12)
        pipe([(-49,349,-110),(-68,332,-112),(-72,307,-108),(-55,292,-103),
              (-17,292,-103),(-10,310,-105)],5.6,trim,RUBBER,9,.55)
    group('Pack'+str(which))
