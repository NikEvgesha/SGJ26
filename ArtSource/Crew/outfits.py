"""Additional tailoring patterns, evaluated by Crew/build.py in its authoring frame.

All coordinates and profiles are in the same front-elevation units as the base
mesh. The body is never duplicated. Each garment follows the original joints
and each boot has its own vamp, ankle, welt and ground-contact geometry.
"""


_KIT_LIGHT = POUCH


def _suit_point(man, angle, y, ease):
    return chest(angle, y, man) + V((ease*sin(angle), 0, ease*cos(angle)))


def _kit_belt(man, y, half, zone, finish):
    def loop(a, h, k):
        return _suit_point(man, a, y+h+4*cos(a), k)
    # Sample the concavity of the waist under the loops, especially at the
    # back. A straight chord from the top to the bottom would cover the tabs.
    rows = [(-half, -1), (-half, 4.5), (2-half, 6.5), (-half*.44, 6.5),
            (0, 6.5), (half*.44, 6.5), (half-2, 6.5), (half, 4.5), (half, -1)]
    grid([[loop(a, h, k) for a in steps(0, tau, 56)[:-1]] for h, k in rows],
         zone, finish, True, False, (0, 0, -1))
    for h in (-half+2.3, half-2.3):
        pipe([loop(a, h, 6.5) for a in steps(0, tau, 60)], 1.17, zone, SEAM, 6, .69)
    for s in (-1, 1):
        for a in (.93, 2.35, 2.79):
            def loop_tab(u, v):
                return loop(s*a+u, v, 7.4+1.2*cos(u*17))
            patch(loop_tab, steps(-.075, .075, 4), steps(-half, half, 6),
                  METAL, CHROME, (s*sin(a), 0, cos(a)))


def _kit_sleeves(man, version):
    """Shells fit over the existing deltoid pad, well above elbow flexion."""
    global weight, side
    keys = [(285,71,9,17), (295,83,24,30), (315,88,34,39),
            (340,96,36,41), (376,106,35,40), (400,114,36,38)]
    weight = arm_weight
    for s in (-1, 1):
        side = ('M' if man else 'F') + ('L' if s > 0 else 'R')
        def shoulder(u, v, offset=0):
            a = -.095 + 2.93*u
            wave = sin(pi*u)
            h = (70, 77, 82)[version-2]
            y = 293 + h*v + (6 if version == 2 else 4)*wave
            cx, w, depth = curve(keys, y)
            d = 6.9 + (3, 7, 9)[version-2]*sin(v*pi)*wave + offset
            if version == 4:
                d += 2.75*sin(v*3*pi)**2
            return V((s*(cx+(22 if man else 0)+(w+d)*sin(a)), y, (depth+d)*cos(a)))
        us = steps(0, 1, 20)
        vs = steps(0, 1, 18 if version == 4 else 12)
        def skin(u, v):
            return shoulder(u, v)
        patch(skin, us, vs, CLOTH if version != 3 else TRIM,
              FABRIC if version == 4 else SHELL, (s, 0, 0))
        # Turn in all four raw edges, including the small gap at the sleeve seam.
        for a in (0, 1):
            for path, aim in [
                ([shoulder(u, a) for u in us], (0, 2*a-1, 0)),
                ([shoulder(a, v) for v in vs], (0, 0, 1-2*a))]:
                inner = [p+V((-s*4, 2-4*a, -8 if p.z > 0 else 8)) for p in path]
                grid([path, inner], CLOTH, SOFT, False, False, aim, .72)
                pipe(path, 1.68, METAL if version == 3 else CLOTH, SEAM, 7, .76)
        if version == 2:
            def chevron(u, v):
                return shoulder(u, .51-.34*u+.243*v, 1.85)
            patch(chevron, us, (0, .5, 1), TRIM, SHELL, (s, 0, 0))
            pipe([shoulder(u, .83-.34*u, 1.51) for u in us], 1.95, RIB, RUBBER, 7)
        elif version == 3:
            for v in (.41, .58, .75):
                pipe([shoulder(u, v-.107*u, 1.22) for u in steps(.214, .66, 10)],
                     3.12, RIB, RUBBER, 8, .6)
            pipe([shoulder(u, .245, 1.3) for u in steps(.19, .55, 9)], 2.49, _KIT_LIGHT, SHINE)
        else:
            for v in (1/3, 2/3):
                pipe([shoulder(u, v, .19) for u in us], 1.25, CLOTH, SEAM, 6, .49)
            pipe([shoulder(u, .849, 1.3) for u in us], 3.41, TRIM, SOFT, 8)
    weight = body_weight


def _kit_vector(man):
    # Swept race yoke. Quadratic rounding keeps both halves tangent at the point.
    def vshape(u, v, ease=0):
        f = (sqrt(u*u+.0025)-.05)/.95125
        y = 354-(71 if man else 68)*f + (31-6*f)*v
        return _suit_point(man, u*1.027, y, 3.46+ease+1.44*sin(pi*v))
    across = steps(-1, 1, 48)
    patch(vshape, across, steps(0, 1, 7), TRIM, SOFT)
    for v in (0, 1):
        pipe([vshape(u, v) for u in across], 1.72, TRIM, SEAM, 7, .71)
    # Narrow secondary V and an illuminated start marker.
    for offset, size, col in ((1.27, 4.06, RIB), (1.52, 1.28, TRIM)):
        pipe([vshape(u, offset, 1.68) for u in across], size, col, SHELL, 8)
    for s in (-1, 1):
        pipe([vshape(s*u, .517, 1.45) for u in steps(.545, .92, 10)], 2.36, _KIT_LIGHT, SHINE)
        # The lower panels narrow into the structured waistband.
        def gusset(u, v):
            y = 362 + 116*v + 17*(1-u)
            a = s*(.39+.371*(1-v)+u*(.632-.24*(1-v)))
            return _suit_point(man, a, y, 3.44+1.49*sin(pi*u))
        patch(gusset, steps(0, 1, 6), steps(0, 1, 19), RIB, RUBBER, (s, 0, 1))
        pipe([gusset(0, v) for v in steps(0, 1, 20)], 1.9, TRIM, SHELL)
        for j in range(3):
            pipe([gusset(u, .576+.101*j)+V((s,0,1)) for u in steps(.26, .85, 7)],
                 1.96, TRIM, SOFT)
    _kit_belt(man, 483, 9, RIB, RUBBER)
    z = chest(0, 486, man).z+8
    panel(0, 487, z, 47, 23, 9, 7, METAL, CHROME)
    panel(0, 487, z+5, 37, 16, 6, 6, POUCH, RUBBER)
    pipe([(-10,484,z+8), (0,490,z+9), (10,484,z+8)], 2, _KIT_LIGHT, SHINE)


def _kit_depth(man):
    # Pressure seal, annular bead and a rigid coupling at each side of the neck.
    for y, w, d, col, finish in ((266,55,63,METAL,CHROME), (275,59,66,RIB,RUBBER),
                                 (284,63,69,TRIM,SHELL)):
        # Follow the shoulder slope instead of cutting a horizontal ring
        # through the upper back. The seals interlock under their rolled lips.
        def gasket(a, dy, k):
            h = y - (9 if man else 7)*sin(a)**2
            r = max(w, measures(h+3, man)[0]+6.5)
            return V(((r+k)*sin(a), h+dy, (d+k)*cos(a)))
        section = [(-6,-24), (-6,-6), (-4,0), (2,1), (5,0), (6,-6), (6,-18)]
        grid([[gasket(a, dy, k) for a in steps(0, tau, 52)[:-1]]
              for dy, k in section], col, finish, True, False, (0,0,-1))
    # Paired pressure lines are independently skinned along their whole length.
    depth = 79 if man else 93
    for s in (-1, 1):
        def harness(u, v):
            a = s*(.436 + .427*v + .273*u)
            y = 288+185*v
            return _suit_point(man, a, y, 4.5+1.8*sin(pi*u))
        patch(harness, steps(0, 1, 8), steps(0, 1, 27), POUCH, SOFT, (s, 0, 1))
        for edge in (0, 1):
            pipe([harness(edge, v) for v in steps(0, 1, 29)], 2, RIB, SEAM)
        # A tension-free U bend leaves the shoulder sockets free to move.
        def hose(t):
            x = 33 + 28*sin(pi*t) + 6*t
            y = 283+89*t+7*t*t
            z = surface(s*x, y, man).z + 13.5 + 6*sin(t*pi)
            z = mix(z, 59, smooth(.15, 0, t))
            z = mix(z, depth+16, smooth(.546, .954, t))
            return V((s*x, y, z))
        pipe([hose(t) for t in steps(0, 1, 33)], 8.63, RIB, RUBBER, 12)
        for t in steps(.145, .79, 13):
            pipe([hose(t-.009), hose(t+.009)], 9.13, RIB, SEAM, 10, .52)
        for t, r in ((.044,12.4), (.889,10.93)):
            pipe([hose(t-.041), hose(t-.032), hose(t+.032), hose(t+.041)],
                 [9.5,r,r,9.5], METAL, CHROME, 14)
    # Bevelled chest pack with dual vent banks, an inset gauge and release latch.
    panel(0, 378, depth-8, 83, 90, 36, 19, RIB, RUBBER, .54)
    panel(0, 376, depth+8, 81, 83, 26, 15, TRIM, SHELL)
    panel(0, 374, depth+20, 69, 70, 14, 13, METAL, CHROME)
    panel(0, 374, depth+26, 62, 62, 10, 10, RIB, RUBBER, .42)
    for s in (-1, 1):
        panel(32*s, 378, depth+15, 17, 23, 21, 7, METAL, CHROME)
        for j in range(3):
            panel(s*14, 383+7*j, depth+31, 21, 3, 3, 1.4, TRIM, SHELL)
    for z, r, col, finish in ((31,14,TRIM,SHELL), (34,11,METAL,CHROME), (37,8,_KIT_LIGHT,SHINE)):
        pipe([(0,362,depth+z-3), (0,362,depth+z+1)], r, col, finish, 28)
    panel(0, 414, depth+15, 26, 11, 12, 3, POUCH, SOFT)
    _kit_belt(man, 467, 14, RIB, RUBBER)
    z = chest(0, 471, man).z+8
    panel(0, 471, z, 53, 32, 12, 9, METAL, CHROME)
    panel(0, 471, z+6, 42, 19, 6, 5, RIB, RUBBER)
    for s in (-1, 1):
        panel(10*s, 471, z+9, 12, 5, 3, 2, _KIT_LIGHT, SHINE)

def _kit_polar(man):
    # Continuous insulated bib. Horizontal channels are sculpted in the loft
    # instead of being printed on the underlying stretch fabric.
    def baffle(u, v):
        a = 1.055*u
        wave = sin(a)**2
        y = 294 + 163*v - 8*wave
        fill = 4.49+5.99*sin(5*pi*v)**2+1.58*cos(a)
        return _suit_point(man, a, y, fill)
    span = steps(-1, 1, 36)
    patch(baffle, span, steps(0, 1, 40), CLOTH, FABRIC)
    for i in range(6):
        pipe([baffle(u, i*.2) for u in span], 1.48, CLOTH, SEAM, 6, .62)
    for s in (-1, 1):
        pipe([baffle(s, v) for v in steps(0, 1, 40)], 3.1, RIB, SOFT, 7)
    def placket(u, v):
        p = baffle(.119*u, v)
        p.z += 8.3-5.99*sin(5*pi*v)**2
        return p
    patch(placket, steps(-1, 1, 6), steps(0, 1, 37), TRIM, SOFT)
    for u in (-1, 1):
        pipe([placket(u, v) for v in steps(0, 1, 40)], 1.68, TRIM, SEAM, 6, .66)
    for v in steps(.195, .932, 4):
        p = placket(0, v)
        pipe([p-V((0,0,1)), p+V((0,0,2.4))], 3.57, METAL, CHROME, 12)
    # Turned-over collar. Higher at the nape, lower at the chin; it stays
    # outside the compression rings with the head turned.
    shape = [(0,47,56), (.11,57,63), (.29,66,69), (.51,71,73),
             (.78,72,75), (.93,68,73), (1,59,62)]
    def roll(a, t):
        w, d = curve(shape, t)
        h = 255 + 39*t + 8*cos(a) - (18 if man else 14)*t*sin(a)**2
        # Follow the shoulder rise all the way round, including the broader
        # male trapezius. The final return tucks into the chest insulation.
        w = max(w, measures(h, man)[0] + 9*sin(pi*t)**.56)
        d += (7 if man else 4)*sin(pi*t)
        k = (sin(9*a)**2-.3)*3.09*sin(t*pi)
        return V(((w+k)*sin(a), h, (d+k)*cos(a)))
    ring = steps(0, tau, 90)[:-1]
    grid([[roll(a,t) for a in ring] for t in steps(0, 1, 12)], TRIM, SOFT,
         True, False, (0,0,-1))
    hem = [roll(a, 1) for a in ring]
    grid([hem, [(p.x*.71,p.y+3.2,p.z*.72) for p in hem]], TRIM, SOFT,
         True, False, (0,1,0), .72)
    for i in range(18):
        pipe([roll(i*tau/18, t) for t in steps(.085, .929, 9)], 1.08,
             TRIM, SEAM, 6, .59)
    for t in (.08,.93):
        pipe([roll(a,t) for a in steps(0, tau, 74)], 1.98, TRIM, SEAM, 7, .83)
    _kit_belt(man, 463, 18, RIB, SOFT)
    z = chest(0, 467, man).z+9
    panel(0, 466, z, 47, 35, 12, 8, METAL, CHROME)
    panel(0, 466, z+7, 33, 23, 6, 6, RIB, RUBBER)
    panel(0, 466, z+11, 22, 6, 4, 2, _KIT_LIGHT, SHINE)
    for s in (-1, 1):
        # Give the utility pockets a little toe-out so they sit flush at each hip.
        x = s*(58 if man else 49)
        z = surface(x, 483, man).z+6
        start = len(vertices)
        w = 51 if man else 43
        panel(x, 481, z, w, 63, 26, 9, POUCH, SOFT)
        panel(x, 488, z+9, w-5, 41, 15, 6, POUCH, FABRIC, .78)
        panel(x, 463, z+13, w+1, 24, 13, 7, POUCH, SOFT, 1.22)
        panel(x, 478, z+20, 12, 31, 6, 3, RIB, RUBBER)
        panel(x, 483, z+24, 17, 15, 6, 3, METAL, CHROME)
        panel(x, 483, z+27, 10, 6, 3, 2, RIB, SOFT)
        a = s*(.356 if man else .583)
        for i in range(start,len(vertices)):
            p = vertices[i]
            u, v = p.x/unit-x, -p.y/unit-z
            p.x = unit*(x+u*cos(a)+v*sin(a))
            p.y = -unit*(z-u*sin(a)+v*cos(a))


def _kit_boot(man, s, polar):
    global weight, side
    side = ('M' if man else 'F') + ('L' if s > 0 else 'R')
    weight = leg_weight
    ankle = 83 if man else 94
    delta = ankle-(77 if man else 81)
    controls = [(891, ankle-delta, 42, -5, 41), (912, ankle-.71*delta, 45, -4, 43),
                (953, ankle-.46*delta, 42, -4, 42), (981, ankle-.28*delta, 38, -2, 38),
                (1006, ankle, 39, 1, 44), (1025, ankle+1, 43, 11, 54),
                (1048, ankle+2, 49, 24, 69), (1066, ankle+3, 52, 32, 74),
                (1089, ankle+4, 53, 30, 77), (1102, ankle+4, 54, 30, 78)]
    @lru_cache(None)
    def profile(y):
        return curve(controls, y)
    def point(a, y, ease=0):
        x, w, z, d = profile(y)
        sharp = mix(.98, .59 if polar else .735, smooth(987,1080,y))
        k = ease + ((3.22+1.55*sin(.126*y))*smooth(1064,997,y) if polar else 0)
        return V((s*(x+(w+k)*power(sin(a), sharp)), y, z+(d+k)*power(cos(a), sharp)))
    arc = steps(0, tau, 36)[:-1]
    def band(rows, col, finish=SOFT, shade=1):
        grid([[point(a,y,k) for a in arc] for y,k in rows], col, finish,
             True, True, (0,0,-1), shade)
    band([(y,0) for y in (892,908,925,939,951,963,975,987,997,1007,1016,
                          1025,1033,1040,1048,1057,1066,1078,1089,1100)], BOOT)
    # Rolled upper seals the calf and hides the join even at full plantar flexion.
    if polar:
        band([(891,-5), (891,3), (895,8), (904,10), (914,9),
              (920,7), (923,8), (931,8), (938,5), (939,-2)], BAND, FABRIC)
        for y in (898,921,935):
            pipe([point(a,y,8.1) for a in steps(0,tau,36)], 1.46, BAND, SEAM, 6, .68)
        for i, y in enumerate((954,986,1018)):
            band([(y-10,-2), (y-8,3), (y-6,5), (y+6,5), (y+9,3), (y+10,-2)],
                 BAND if i == 1 else WELT, RUBBER, .93)
            p = point(0,y,7)
            panel(*p, 38, 19, 10, 6, WELT, CHROME)
            panel(p.x,y,p.z+5, 27,11,6, 3, BAND, SOFT)
            panel(p.x+s*4,y,p.z+8, 6,13,4, 2, WELT, CHROME)
        for a in (-1.66, 1.66):
            pipe([point(a,y,1) for y in steps(936,1097,30)], 2.02, BOOT, SEAM, 6, .76)
    else:
        band([(892,-4), (893,2), (897,5), (908,5.5), (917,4.6), (920,-2)], BAND)
        for y in (898,915):
            pipe([point(a,y,5.21) for a in steps(0,tau,36)], 1.33, BOOT, SEAM, 6, .92)
        def tongue(u, v):
            return point(u*(.463+.162*v), 921+115*v, 2.8+1.4*sin(pi*v))
        patch(tongue, steps(-1,1,10), steps(0,1,18), BAND, RUBBER)
        for u in (-1, 1):
            pipe([tongue(u,v) for v in steps(0,1,18)], 1.5, BAND, SEAM, 6, .68)
        for i in range(3):
            def strap(u,v):
                y = 931+31*i+20*(1-sqrt(u*u+.005))+10*v
                return point(1.35*u,y,5.4+1.4*sin(pi*v))
            patch(strap, steps(-1,1,26), (0,.5,1), FLASH if i==0 else WELT, SHELL)
            for v in (0,1):
                pipe([strap(u,v) for u in steps(-1,1,24)], 1.51,
                     FLASH if i==0 else WELT, SEAM, 6, .73)
            for a in (-1,1):
                p = strap(a,.5)
                pipe([p-V((s*a*7,0,0)),p+V((s*a*1.7,0,0))], 6.55, WELT, CHROME, 10)
        for a in (-1,1):
            def speed(u,v):
                return point(a*(.951+1.72*v),1062-64*v+u*(6+12*sin(pi*v)),2.31)
            patch(speed, (0,.5,1), steps(0,1,16), FLASH, SHELL, (s*a,0,0))
            pipe([speed(0,v) for v in steps(0,1,17)], 1.05, FLASH, SEAM, 6, .67)
    # The toe follows the instep, ending below the welt. An impact bumper
    # covers the heel, leaving the ankle free to bend.
    def cap(a,v):
        y0 = (1034 if polar else 1038)+(22 if polar else 18)*abs(sin(a))
        return point(a, mix(y0,1095,v), 2.45+2.11*sin(v*pi))
    front = steps(-1.442,1.442,32)
    patch(cap, front, steps(0,1,10), FLASH, SHELL)
    for v in (0, .224):
        pipe([cap(a,v) for a in front], 1.69, WELT if polar else BOOT, SEAM, 7, .89)
    for a in (-1.442,1.442):
        pipe([cap(a,v) for v in steps(0,1,12)], 1.78, FLASH, SEAM)
    def heel(a,v):
        return point(pi+a, mix(1022+34*abs(sin(a)),1097,v),2.8+1.61*sin(v*pi))
    patch(heel, steps(-1.16,1.16,26), steps(0,1,10),
          BAND if polar else FLASH, SOFT, (0,0,-1))
    pipe([heel(a,0) for a in steps(-1.16,1.16,26)], 1.78, WELT, SEAM)
    weight = side+'Ankle'
    x = s*(ankle+4)
    def sole(rows, col, shade):
        loft([(y,x,w,31,d) for y,w,d in rows], col, RUBBER, 36, .575 if polar else .691, shade)
    sole([(1087,54,77), (1091,58,82), (1096,59,83), (1103,58,82)], WELT, .81)
    sole([(1099,57,81), (1102,60,85), (1111,60,85), (1116,58,83),
          (1122,58,83), (1126,54,81)], SOLE, 1)
    # Individual tread lugs leave a drainage channel in the centre of the sole.
    for row in range(5):
        for col in (-1.5,-.5,.5,1.5):
            end = abs(col)>1
            z = 31+(row-2)*(27.2 if end else 31.9)
            w, d = (14.5,13.2) if end else (13.9,15.1)
            u = x+s*col*(28 if polar else 26.3)
            if not polar:
                z += (4 if end else -3)
                w -= 1.43
            loft([(1116,u,w,z,d), (1122,u,w,z,d), (1134,u,w-.62,z,d-.77),
                  (1138,u,w-3.18,z,d-2.46)], SOLE, RUBBER, 12,
                 .446 if polar else .721, .81 if (row+int(col+.5))%2 else .96)


def outfit_layers(man):
    global weight
    sex = 'M' if man else 'F'
    for version, pattern in enumerate((_kit_vector, _kit_depth, _kit_polar), 2):
        weight = body_weight
        pattern(man)
        _kit_sleeves(man, version)
        group('Trim'+sex+str(version))
    for version in (2, 3):
        for s in (-1, 1):
            _kit_boot(man, s, version == 3)
        group('Boot'+sex+str(version))
    weight = body_weight
