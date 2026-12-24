"""Построение исходных моделей АвтоПульса. Python 3 + numpy, запуск не нужен для работы приложения."""
from pathlib import Path
from math import cos, sin, pi, sqrt
from collections import defaultdict
import struct
import json
import numpy as np

OUT = Path(__file__).resolve().parents[1] / 'src/AutoPulse.Desktop/Assets/Cars'
OUT.mkdir(parents=True, exist_ok=True)
colors = dict(paint='5695cd', rim='bac4d1', glass='25384d', chrome='c5d5e6', dark='10141d',
              tire='181a1e', trim='252d39', seat='834833', led='e2f9ff', red='dc142e',
              ice='1caefe', rotor='545959', lens='253347', black='07090f', amber='ffaa36')
surfaces = defaultdict(list)


def surface(key, material, rows):
    points = np.array(rows, dtype=float)
    u, v = np.gradient(points, axis=(0, 1))
    normals = np.cross(u, v)
    norm = np.linalg.norm(normals, axis=2, keepdims=True)
    normals /= np.maximum(norm, 1e-10)
    normals[norm[:, :, 0] < 1e-10] = [0, 1, 0]
    a, b = points.shape[:2]
    grid = np.arange(a*b).reshape(a, b)[:-1, :-1].ravel()
    indices = (grid[:, None] + [0, b, b+1, 0, b+1, 1]).ravel()
    surfaces[key, material].append((points.reshape(-1, 3), normals.reshape(-1, 3), indices))


def save(name):
    buf = bytearray()
    views, accessors, meshes, nodes, mats = [], [], [], [], []
    for mat, color in colors.items():
        rgba = [int(color[i:i+2], 16)/255 for i in (0, 2, 4)] + [1]
        mats.append(dict(name=mat, doubleSided=True, pbrMetallicRoughness=dict(
            baseColorFactor=rgba, metallicFactor=0.75 if mat in ('rim', 'chrome', 'paint') else 0.1,
            roughnessFactor=0.19 if mat in ('paint', 'glass', 'chrome') else 0.48)))

    def pack(array, vector):
        data = array.astype('<f4' if vector else '<u4').tobytes()
        views.append(dict(buffer=0, byteOffset=len(buf), byteLength=len(data)))
        buf.extend(data)
        accessors.append(dict(bufferView=len(views)-1, componentType=5126 if vector else 5125,
                              count=len(array), type='VEC3' if vector else 'SCALAR',
                              min=np.atleast_1d(array.min(axis=0)).tolist(),
                              max=np.atleast_1d(array.max(axis=0)).tolist()))
        return len(accessors)-1

    for key in sorted(set(k for k, _ in surfaces)):
        primitives = []
        for (k, mat), pieces in surfaces.items():
            if key != k:
                continue
            offsets = np.cumsum([0] + [len(p) for p, _, _ in pieces])
            pos = pack(np.vstack([p for p, _, _ in pieces]).astype('f'), True)
            normal = pack(np.vstack([n for _, n, _ in pieces]).astype('f'), True)
            ids = pack(np.concatenate([f + i for i, (_, _, f) in zip(offsets, pieces)]), False)
            primitives.append(dict(attributes=dict(POSITION=pos, NORMAL=normal), indices=ids,
                                   material=list(colors).index(mat)))
        nodes.append(dict(name=key, mesh=len(meshes)))
        meshes.append(dict(name=key, primitives=primitives))
    doc = dict(asset=dict(version='2.0', generator='AutoPulse'), scene=0,
               scenes=[dict(nodes=list(range(len(nodes))))], nodes=nodes, meshes=meshes, materials=mats,
               buffers=[dict(byteLength=len(buf))], bufferViews=views, accessors=accessors)
    meta = json.dumps(doc, separators=(',', ':')).encode()
    meta += b' ' * (-len(meta) % 4)
    head = struct.pack('<4s4I', b'glTF', 2, len(meta)+len(buf)+28, len(meta), 0x4e4f534a)
    (OUT / (name + '.glb')).write_bytes(head + meta + struct.pack('<I4s', len(buf), b'BIN\0') + buf)
    print(name, len(nodes), 'parts', sum(len(i)//3 for pieces in surfaces.values() for _, _, i in pieces), 'triangles')
    surfaces.clear()


def oval(key, mat, center, radii, power=0.5, slope=0, n=16):
    def curve(t):
        return np.sign(t)*abs(t)**power

    def point(u, v):
        y = radii[1]*curve(sin(v))
        return (center[0]+radii[0]*curve(cos(u)*cos(v))+slope*y, center[1]+y,
                center[2]+radii[2]*curve(sin(u)*cos(v)))
    surface(key, mat, [[point(u, v) for u in np.linspace(0, pi*2, n+1)]
                       for v in np.linspace(-pi/2, pi/2, 9)])


def strip(key, mat, path, r, n=6):
    path = np.array(path)
    gradient = np.gradient(path, axis=0)
    direction = gradient / np.linalg.norm(gradient, axis=1)[:, None]
    ref = np.eye(3)[np.argmin(np.max(np.abs(direction), axis=0))]
    x = np.cross(direction, ref)
    x /= np.linalg.norm(x, axis=1)[:, None]
    y = np.cross(x, direction)
    surface(key, mat, [path + r*(x*cos(a)+y*sin(a)) for a in np.linspace(0, 2*pi, n+1)])


def wheels(key, x, z, r, side, spokes):
    def wheel_point(angle, radius, depth):
        return (x+r*radius*cos(angle), r+r*radius*sin(angle), z+side*depth)

    def lathe(mat, section):
        surface(key, mat, [[wheel_point(a, rad, d) for a in np.linspace(0, 2*pi, 49)]
                           for rad, d in section])

    lathe('tire', [(.69, -.115), (.94, -.115), (.995, -.092), (1, -.07), (1, .08),
                   (.99, .098), (.94, .117), (.83, .123), (.70, .118), (.69, -.115)])
    for radius in (.79, .91):
        lathe('dark', [(radius, .122), (radius+.015, .124)])
    lathe('black', [(.70, .109), (.70, -.1), (.001, -.1)])
    lathe('rim', [(.66, .088), (.66, .121), (.695, .126), (.737, .12), (.737, .103)])
    lathe('rotor', [(.04, .035), (.53, .035)])
    lathe('dark', [(.05, .087), (.32, .052)])
    oval(key, 'red', (x+r*.45, r, z+side*.052), (.038, .09, .016))
    for a in np.arange(spokes)*2*pi/spokes:
        for d in [-1, 1]:
            start = a+d*.02
            end = a+d*.16+.075
            surface(key, 'rim', [[wheel_point(angle+offset, rad, depth) for offset, depth in
                                   [(-w, .07), (-w, h), (w, h), (w, .07)]]
                                  for rad, angle, w, h in [(.09, start, .25, .103), (.34, start, .09, .131),
                                                           (.57, end, .061, .126), (.7, end, .065, .119)]])
    lathe('rim', [(.001, .14), (.14, .14), (.21, .116), (.21, .07)])
    lathe('dark', [(.001, .142), (.116, .142)])
    for a in np.arange(5)*pi*.4:
        oval(key, 'dark', wheel_point(a, .161, .132), (.009, .009, .009), n=6)


def cabin(h):
    y = h - .18
    oval('dash', 'trim', (.76, y, 0), (.225, .115, .81), .27)
    oval('dash', 'black', (.572, y+.066, -.38), (.07, .107, .215), .32, .28)
    for z in [-.47, -.29]:
        strip('dash', 'ice', [(.485, y+.067+.061*sin(a), z+.061*cos(a)) for a in np.linspace(-.6, pi+1, 28)], .004)
        for angle in np.linspace(-.5, pi+.5, 13):
            strip('dash', 'led', [(.481, y+.067+r*sin(angle), z+r*cos(angle)) for r in [.047, .054]], .0016, 4)
        strip('dash', 'red', [(.482, y+.067, z), (.482, y+.107, z-.032)], .004)
    for z in [.51, -.69]:
        oval('dash', 'dark', (.534, y+.021, z), (.034, .043, .102), .24)
        for offset in [-.023, 0, .023]:
            strip('dash', 'rotor', [(.498, y+.021+offset, z-.085), (.498, y+.021+offset, z+.085)], .004)
    strip('dash', 'ice', [(.536, y-.04, z) for z in np.linspace(.18, .72, 14)], .004)
    oval('console', 'dark', (.13, .47, 0), (.54, .124, .132), .27)
    oval('console', 'black', (.511, y+.065, 0), (.043, .129, .18), .25, .3)
    for j in range(6):
        strip('console', 'ice' if j in (1, 4) else 'rotor',
              [(.45+j*.009, y+.002+.029*j, -.128), (.45+j*.009, y+.002+.029*j, .10-j*.014)], .006)
    oval('console', 'chrome', (.26, .624, 0), (.046, .095, .049))
    oval('console', 'trim', (.26, .7, 0), (.061, .04, .048))
    for side in [-1, 1]:
        oval('console', 'rotor', (.494, y-.104, .083*side), (.022, .028, .028))
        oval('console', 'dark', (.477, y-.104, .083*side), (.014, .023, .023))
        for x in [0, -.89]:
            z = .395*side
            oval('seats', 'seat', (x, .483, z), (.28, .119, .25), .42)
            oval('seats', 'seat', (x-.22, y-.056, z), (.108, .318, .246), .43, -.21)
            oval('seats', 'seat', (x-.284, y+.30, z), (.081, .115, .146), .42)
            for i in [-1, 1]:
                oval('seats', 'seat', (x-.156, y-.10, z+i*.193), (.089, .232, .055), .63, -.16)
                strip('seats', 'amber', [(x-.12, y-.21, z+i*.121), (x-.169, y+.133, z+i*.121)], .003)
    sy = y+.015
    strip('steering', 'dark', [(.34+.046*sin(a), sy+.166*sin(a), -.38+.171*cos(a))
                              for a in np.linspace(0, 2*pi, 41)], .021, 9)
    for dz, dy in [(.168, .026), (-.168, .026), (0, -.155)]:
        strip('steering', 'chrome', [(.34, sy, -.38), (.34+.24*dy, sy+dy, -.38+dz)], .018)
    oval('steering', 'trim', (.342, sy, -.38), (.046, .067, .086), .5, .26)
    oval('steering', 'chrome', (.292, sy, -.38), (.006, .02, .022))

def model(name, front, rear, axle, r, h, roof, roof_start, rear_glass, windshield, spokes):
    suv = name == 'Crossover'
    sedan = name == 'Sedan'
    base = .205 if suv else .145
    w = .98 if suv else .923
    cabin(h)

    def width(x):
        return w-.044*cos(pi*x/3)**2-.133*(max(0, (x-front+.52)/.52)**2 + max(0, (-rear+.46-x)/.46)**2)

    def belt(x):
        return h-.11*max(0, (x-.91)/(front-.91))**1.75-.038*x

    def side_at(x, s, t):
        dz = -.042*(1-t)**4+.017*sin(t*2*pi)-.061*t**11+.024*max(0, 1-abs((t-.89)*12))
        return (x, base+(belt(x)-base)*t, s*(width(x)+dz))

    def deck(x, t):
        return (x, belt(x)+.064*(1-t*t)+.017*cos(t*8)*t*t, t*(width(x)-.061))

    def top(x, t):
        fraction = max(0, (x-.08)/(windshield-.08), (roof_start-x)/(roof_start-rear_glass))
        y = roof-.06*(x+.43)**2
        z = width(x)-.216+.155*fraction
        return (x, (y-.048*t*t)*(1-fraction)+deck(x, t)[1]*fraction, t*z)

    def upper(x, s, t):
        _, y, z = top(x, s)
        return (x, belt(x)+(y-belt(x))*t, (width(x)-.061)*s*(1-t)+t*z+s*.022*sin(t*pi))

    for s, letter in [(-1, 'L'), (1, 'R')]:
        for a, b, group in [(-rear, -rear+.23, 'tail'), (-rear+.23, -1.056, 'wingB'+letter),
                            (-1.056, -.16, 'doorB'+letter), (-.16, .876, 'doorF'+letter),
                            (.876, front-.27, 'wingF'+letter), (front-.27, front, 'nose')]:
            def arch(x):
                dist = abs(abs(x)-axle)
                return max(base, r+sqrt((r+.048)**2-dist**2)) if dist < r+.048 else base

            xs = sorted([*np.linspace(a, b, 28), *[x for pos in [axle, -axle]
                        for sign in [-1, 1] for eps in [-.0002, .0002]
                        if a < (x := pos+sign*(r+.048+eps)) < b]])
            # Низ панели следует вырезу арки. Плечо кузова остаётся непрерывным.
            surface(group, 'paint', [[side_at(x, s, max(t, (arch(x)-base)/(belt(x)-base)))
                                     for t in np.linspace(0, 1, 23)] for x in xs])
            if group.startswith('door'):
                for x in [a, b]:
                    strip(group, 'dark', [side_at(x, s, t) for t in np.linspace((arch(x)-base)/(belt(x)-base), 1, 18)], .005)
                hx = a+.17
                oval(group, 'dark', (hx, belt(hx)-.145, s*(width(hx)-.015)), (.102, .024, .021), .48)
                oval(group, 'chrome', (hx, belt(hx)-.141, s*(width(hx)+.002)), (.093, .011, .017))
                # Внутреннюю карту и стекло связываем с той же петлёй.
                trim = 'trim'+letter+'@'+group
                oval(trim, 'trim', ((a+b)/2, h-.302, s*.80), ((b-a)*.482, .292, .05), .26)
                oval(trim, 'seat', ((a+b)/2, h-.28, s*.739), (.327, .046, .055), .39)
                oval(trim, 'chrome', (b-.184, h-.153, s*.735), (.074, .014, .022))
        for sign, end in [(-1, 'B'), (1, 'F')]:
            group = 'wing'+end+letter
            cx = sign*axle
            wheels('wheel'+end+letter, cx, s*(w-.145), r, s, spokes)
            path = []
            for a in np.linspace(-.15, pi+.15, 42):
                x = cx+(r+.047)*cos(a)
                path.append(side_at(x, s, (r+(r+.047)*sin(a)-base)/(belt(x)-base)))
            strip(group, 'trim' if suv else 'paint', path, .033 if suv else .018)
            surface(group, 'black', [[(x, y, z-d*s) for x, y, z in path] for d in [.016, .28]])
        strip('wingB'+letter, 'trim', [(x, base+.015, s*(width(x)-.045)) for x in np.linspace(-axle+r, axle-r, 18)], .045)
        for a, b, key in [(rear_glass, -1.056, 'wingB'+letter), (-1.056, -.16, 'glassB'+letter),
                          (-.16, .876, 'glassF'+letter), (.876, windshield, 'wingF'+letter)]:
            moving = '@door'+key[-2:] if key.startswith('glass') else ''
            for low, high, mat in [(0, .062, 'chrome'), (.062, .92, 'glass' if moving else 'paint'), (.92, 1, 'paint')]:
                surface(key+moving, mat, [[upper(x, s, t) for t in [low, (low+high)*.5, high]]
                                         for x in np.linspace(a, b, 16)])
            if moving:
                for x in [a, b]:
                    strip('door'+key[-2:], 'dark', [upper(x, s, t) for t in np.linspace(0, 1, 7)], .027)
        mirror = 'mirror'+letter+'@doorF'+letter
        strip(mirror, 'dark', [(.74, h+.02, s*.794), (.719, h+.064, s*.991)], .036)
        oval(mirror, 'paint', (.72, h+.086, s*1.016), (.103, .063, .132), .64)
        oval(mirror, 'lens', (.644, h+.086, s*1.016), (.025, .048, .109))
        strip(mirror, 'led', [(.812, h+.077, s*.967), (.82, h+.077, s*1.075)], .006)
        for end, lx, dist, section, material in [('light', front, -.426, .75, 'lens'), ('lamp', -rear, .29, .748, 'red')]:
            # Боковая секция оптики продолжает линию фары над аркой.
            def corner(t, offset):
                xx = lx+t*dist
                xx, yy, zz = side_at(xx, s, section+.17*t+offset*(1-.92*t))
                return xx, yy, zz+s*.008
            surface(end+letter, material, [[corner(t, offset) for t in np.linspace(0, 1, 16)]
                                            for offset in np.linspace(-.084, .11, 9)])
            strip(end+letter, 'led' if end == 'light' else 'red',
                  [corner(t, .035) for t in np.linspace(0, .94, 19)], .009)
            if end == 'light':
                strip(end+letter, 'amber', [corner(t, -.03) for t in np.linspace(.61, .92, 9)], .006)
        strip('wingB'+letter, 'chrome', [side_at(x, s, .077) for x in np.linspace(-axle+r+.11, axle-r-.11, 24)], .009)
        if suv:
            strip('roof', 'chrome', [(*top(x, s*.85)[:1], top(x, s*.85)[1]+.034, top(x, s*.85)[2])
                                       for x in np.linspace(roof_start, .04, 22)], .022)

    for a, b, group, mat in [(rear_glass, roof_start, 'backGlass' if sedan else 'backGlass@trunk', 'glass'),
                               (roof_start, .08, 'roof', 'paint'), (.08, windshield, 'windshield', 'glass')]:
        for low, high in [(-1, -.935), (-.935, .935), (.935, 1)]:
            surface(group, mat if low == -.935 else 'paint',
                    [[top(x, t) for t in np.linspace(low, high, 20)] for x in np.linspace(a, b, 15)])
        for x in [a, b]:
            strip(group, 'dark', [top(x, t) for t in np.linspace(-1, 1, 19)], .008)

    oval('engine', 'black', (0, base+.014, 0), (axle+.37, .055, .68), .2)
    oval('dash', 'dark', (.905, .479, 0), (.04, .297, .763), .26)
    surface('dash', 'trim', [[(.82, h-.16, z), (windshield, h-.041, z)]
                             for z in np.linspace(-.8, .8, 18)])
    surface('dash', 'dark', [[(windshield, .315, z), (windshield, h-.041, z)]
                               for z in np.linspace(-.8, .8, 18)])
    oval('tail', 'dark', (-axle-.045, h-.416, 0), (.033, .34, .656), .2)
    oval('tail', 'trim', (-rear+.423, .373, 0), (.408, .065, .691), .2)
    oval('engine', 'trim', (1.47, h-.376, 0), (.425, .19, .588), .25)
    for z in np.linspace(-.316, .316, 7):
        oval('engine', 'rotor', (1.473, h-.177, z), (.226, .028, .024), .3)
    for sign, x, edge, group, bumper in [(1, front, windshield, 'hood', 'nose'),
                                          (-1, -rear, rear_glass, 'trunk', 'tail')]:
        for low, high, suffix in [(-1, -.78, 'L'), (-.78, .78, ''), (.78, 1, 'R')]:
            key = ('wing'+('F' if sign == 1 else 'B')+suffix) if suffix else group
            surface(key, 'paint', [[deck(i, t) for t in np.linspace(low, high, 16)]
                                   for i in np.linspace(edge, x, 18)])
            if suffix:
                strip(key, 'dark', [deck(i, -.78 if low == -1 else .78) for i in np.linspace(edge, x, 16)], .005)
        # Контур торца совпадает с кромками капота и бортов.
        def face(t, v, delta=0):
            _, y, z = side_at(x, 1, v)
            return (x+sign*((1-t*t)*(.065+.052*sin(v*5))+delta), y+(deck(x, t)[1]-belt(x))*v, z*t)
        def patch(key, mat, path, delta):
            surface(key, mat, [[face(t, v, delta) for t in np.linspace(a, b, 26)] for v, a, b in path])
        for low, high in [(0, .44), (.44, 1)]:
            patch(group if sign < 0 and low else bumper, 'paint', [(v, -1, 1) for v in np.linspace(low, high, 15)], 0)
        surface(group, 'paint', [[f(t) for t in np.linspace(-1, 1, 36)]
                                 for f in [lambda t: face(t, 1), lambda t: deck(x, t)]])
        patch(bumper, 'trim', [(0, -.98, .98), (.065, -1, 1), (.105, -.96, .96)], .009)
        if sign > 0:
            patch(bumper, 'black', [(.103, -.61, .61), (.165, -.696, .696), (.425, -.553, .553),
                                     (.475, -.49, .49)], .012)
            for v in [.16, .245, .33, .415]:
                strip(bumper, 'rotor', [face(t, v, .02) for t in np.linspace(-.49, .49, 22)], .004)
            for t in np.linspace(-.48, .48, 19):
                strip(bumper, 'trim', [face(t*1.16, .14, .021), face(t, .43, .021)], .007)
            patch(bumper, 'black', [(.59, -.36, .36), (.805, -.59, .59)], .012)
            for t in np.linspace(-.35, .35, 13):
                strip(bumper, 'trim', [face(t, .62, .018), face(t*1.16, .775, .018)], .007)
            strip(bumper, 'chrome', [face(t, .79, .022) for t in np.linspace(-.61, .61, 27)], .009)
        else:
            patch(group, 'dark', [(.684, -.82, .82), (.783, -.82, .82)], .016)
            strip(group, 'red', [face(t, .734, .028) for t in np.linspace(-.76, .76, 25)], .009)
        for s, letter in [(-1, 'L'), (1, 'R')]:
            key = ('light' if sign > 0 else 'lamp')+letter
            patch(key, 'lens' if sign > 0 else 'red',
                  [(.61, s*.49, s*.858), (.682, s*.399, s*.991), (.84, s*.55, s*.986), (.88, s*.84, s*.974)], .023)
            for offset in [0, .056]:
                strip(key, 'led' if sign > 0 else 'red',
                      [face(t*s, .636+.15*(t-.4)+offset, .038) for t in np.linspace(.466, .964, 14)], .011)
            if sign > 0:
                patch(bumper, 'dark', [(.144, s*.752, s*.952), (.37, s*.669, s*.945), (.52, s*.85, s*.919)], .018)
                strip(bumper, 'chrome', [face(t*s, .196, .033) for t in np.linspace(.75, .93, 9)], .01)
            else:
                oval(bumper, 'chrome', (x-.076, base+.062, s*.56), (.09, .042, .103), .5)
                oval(bumper, 'black', (x-.152, base+.062, s*.56), (.02, .035, .087), .5)
        oval(bumper, 'dark', (x+sign*.13, base+.298, 0), (.02, .062, .221), .25)
        oval(bumper, 'trim', (x+sign*.15, base+.298, 0), (.004, .05, .199), .23)
        oval(group, 'chrome', (x+sign*.055, belt(x)-.011, 0), (.018, .031, .039))
    save(name)


model('Sedan', 2.36, 2.34, 1.416, .345, 1.015, 1.471, -1.018, -1.856, 1.021, 5)
model('Hatchback', 2.161, 1.92, 1.29, .317, 1.007, 1.497, -1.327, -1.863, .982, 7)
model('Crossover', 2.39, 2.275, 1.424, .384, 1.131, 1.718, -1.456, -2.175, 1.042, 6)
