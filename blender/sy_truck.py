"""S.Y Phone Truck – בניית המשאית בבלנדר.

הרצה בתוך Blender: Scripting → Open → sy_truck.py → Run Script
הרצה בלי ממשק:   blender -b -P blender/sy_truck.py -- --export assets/models/truck/sy-truck.glb [--render out.png]

הסקריפט בונה את החלק החיצוני של המשאית במידות של האתר (js/truck.js),
כך שהקובץ שיוצא נכנס בדיוק במקום המשאית שבנויה בקוד. הפנים (מדפים, דלפק) נשארים מהאתר.
צירים: בבלנדר Z למעלה; האתר (glTF) הופך אוטומטית: x נשאר, y של בלנדר = ‎-z באתר.
הצד הפתוח של המשאית פונה ל-‎-Y בבלנדר (= ‎+z באתר), הקבינה ב-‎+X.
"""
import bpy, bmesh, math, os, sys
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__)) if '__file__' in dir() else os.getcwd()
TEX = os.path.join(HERE, 'textures')

# מידות (כמו T ב-js/truck.js)
F, ROOF = 0.95, 3.85
X0, X1 = -6.1, 6.1
HALF_W = 1.95
OPEN_X, OPEN_TOP = 3.9, 3.42
L = X1 - X0


# ---------------------------------------------------------------- עזרים
def clear():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    for c in (bpy.data.meshes, bpy.data.materials, bpy.data.images):
        for b in list(c):
            if b.users == 0:
                c.remove(b)


COL = None


def link(obj):
    COL.objects.link(obj)
    return obj


def mat(name, color, rough=0.5, metal=0.0, coat=0.0, emit=None, emit_strength=0.0, alpha=1.0, image=None, transmission=0.0):
    m = bpy.data.materials.get(name)
    if m:
        return m
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    b = nt.nodes['Principled BSDF']
    b.inputs['Base Color'].default_value = (*color, 1)
    b.inputs['Roughness'].default_value = rough
    b.inputs['Metallic'].default_value = metal
    if 'Coat Weight' in b.inputs:
        b.inputs['Coat Weight'].default_value = coat
        b.inputs['Coat Roughness'].default_value = 0.08
    if emit:
        b.inputs['Emission Color'].default_value = (*emit, 1)
        b.inputs['Emission Strength'].default_value = emit_strength
    if transmission:
        b.inputs['Transmission Weight'].default_value = transmission
    if alpha < 1:
        b.inputs['Alpha'].default_value = alpha
        m.blend_method = 'BLEND' if hasattr(m, 'blend_method') else None
    if image:
        tex = nt.nodes.new('ShaderNodeTexImage')
        tex.image = bpy.data.images.load(os.path.join(TEX, image), check_existing=True)
        tex.extension = 'CLIP'
        nt.links.new(tex.outputs['Color'], b.inputs['Base Color'])
        if image.endswith('door_logo.png'):
            nt.links.new(tex.outputs['Alpha'], b.inputs['Alpha'])
            m.blend_method = 'BLEND'
        if emit_strength:
            nt.links.new(tex.outputs['Color'], b.inputs['Emission Color'])
    return m


def hexc(h):
    h = h.lstrip('#')
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple(v / 12.92 if v <= 0.04045 else ((v + 0.055) / 1.055) ** 2.4 for v in c)  # sRGB → linear


def cube(name, size, loc, m, bevel=0.0, segs=3, rot=(0, 0, 0)):
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        v.co = Vector((v.co.x * size[0], v.co.y * size[1], v.co.z * size[2]))
    bm.to_mesh(me)
    bm.free()
    o = link(bpy.data.objects.new(name, me))
    o.location = loc
    o.rotation_euler = rot
    o.data.materials.append(m)
    if bevel:
        bv = o.modifiers.new('bevel', 'BEVEL')
        bv.width = bevel
        bv.segments = segs
        bv.limit_method = 'ANGLE'
    for p in o.data.polygons:
        p.use_smooth = True
    return o


def plane(name, w, h, loc, rot, m):
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    verts = [bm.verts.new((x * w / 2, 0, z * h / 2)) for x, z in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    f = bm.faces.new(verts)
    uv = bm.loops.layers.uv.new()
    for loop, (u, v) in zip(f.loops, ((0, 0), (1, 0), (1, 1), (0, 1))):
        loop[uv].uv = (u, v)
    bm.to_mesh(me)
    bm.free()
    o = link(bpy.data.objects.new(name, me))
    o.location = loc
    o.rotation_euler = rot
    o.data.materials.append(m)
    return o


def cyl(name, r, depth, loc, m, rot=(0, 0, 0), verts=48):
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=verts, radius1=r, radius2=r, depth=depth)
    bm.to_mesh(me)
    bm.free()
    o = link(bpy.data.objects.new(name, me))
    o.location = loc
    o.rotation_euler = rot
    o.data.materials.append(m)
    for p in o.data.polygons:
        p.use_smooth = True
    return o


def rod(name, a, b, r, m):
    a, b = Vector(a), Vector(b)
    o = cyl(name, r, (b - a).length, (a + b) / 2, m, verts=16)
    o.rotation_mode = 'QUATERNION'
    o.rotation_quaternion = Vector((0, 0, 1)).rotation_difference((b - a).normalized())
    return o


# ---------------------------------------------------------------- חומרים
def materials():
    return dict(
        paint=mat('Paint', hexc('#0b1020'), 0.28, 0.45, coat=1.0),
        yellow=mat('Yellow', hexc('#ffd21f'), 0.35, 0.0, coat=0.6),
        chassis=mat('Chassis', hexc('#141619'), 0.6, 0.4),
        chrome=mat('Chrome', (0.9, 0.9, 0.92), 0.08, 1.0),
        brushed=mat('Brushed', (0.62, 0.63, 0.66), 0.3, 1.0),
        tire=mat('Tire', hexc('#151515'), 0.85),
        rim=mat('Rim', (0.75, 0.76, 0.78), 0.2, 1.0),
        glass=mat('Glass', hexc('#0a0f16'), 0.04, 0.2, coat=1.0, alpha=0.85),
        oak=mat('Oak', hexc('#b9895a'), 0.5),
        led=mat('LED', (1, 0.96, 0.88), 0.4, emit=(1, 0.96, 0.88), emit_strength=6.0),
        head=mat('Headlight', (1, 1, 1), 0.1, emit=(1, 0.98, 0.92), emit_strength=3.0),
        tail=mat('Taillight', hexc('#b0101a'), 0.2, emit=hexc('#ff1a2a'), emit_strength=2.0),
        awning_under=mat('AwningUnder', hexc('#f4f2ee'), 0.7),
        rubber=mat('Rubber', hexc('#0e0f11'), 0.7),
        wrap_side=mat('WrapSide', (1, 1, 1), 0.35, coat=1.0, image='wrap_side.png'),
        wrap_end=mat('WrapEnd', (1, 1, 1), 0.35, coat=1.0, image='wrap_end.png'),
        fascia=mat('Fascia', (1, 1, 1), 0.4, image='fascia.png', emit_strength=0.6),
        door=mat('DoorLogo', (1, 1, 1), 0.4, image='door_logo.png'),
    )


# ---------------------------------------------------------------- המשאית
def build_body(M):
    t = 0.08
    H = ROOF - F
    zc = (ROOF + F) / 2
    # רצפה, שלדה וגג
    cube('Floor', (L, 2 * HALF_W, 0.15), (0, 0, F - 0.075), M['chassis'], 0.01)
    cube('ChassisRail', (L + 2.6, 1.1, 0.22), (1.3, 0, F - 0.3), M['chassis'], 0.02)
    cube('Roof', (L + 0.06, 2 * HALF_W + 0.06, 0.14), (0, 0, ROOF - 0.07), M['paint'], 0.05)
    # מסגרת עליונה וקורת פינה (פרופיל אלומיניום כמו במשאית אמיתית)
    for y in (-HALF_W, HALF_W):
        cube('RoofRail', (L + 0.08, 0.07, 0.07), (0, y, ROOF - 0.035), M['brushed'], 0.015)
    for x in (X0, X1):
        for y in (-HALF_W, HALF_W):
            cube('CornerPost', (0.08, 0.08, H), (x, y, zc), M['brushed'], 0.015)
    # מזגן על הגג
    cube('RoofAC', (1.5, 1.0, 0.32), (-2.5, 0.3, ROOF + 0.16), mat('White', (0.85, 0.86, 0.88), 0.4), 0.06)
    cube('RoofACGrill', (1.2, 0.8, 0.01), (-2.5, 0.3, ROOF + 0.325), M['chassis'], 0)
    # דופן אחורית (‎+Y) עם עטיפת מיתוג
    cube('BackWall', (L, t, H), (0, HALF_W - t / 2, zc), M['paint'], 0.01)
    plane('BackWrap', L - 0.2, H - 0.2, (0, HALF_W + 0.002, zc), (0, 0, math.pi), M['wrap_side'])
    # דפנות הקצה
    for x, ry in ((X0, -math.pi / 2), (X1, math.pi / 2)):
        cube('EndWall', (t, 2 * HALF_W, H), (x + (t / 2 if x < 0 else -t / 2), 0, zc), M['paint'], 0.01)
    plane('EndWrap', 2 * HALF_W - 0.2, H - 0.2, (X0 - 0.002, 0, zc), (0, 0, -math.pi / 2), M['wrap_end'])
    # צד פתוח (‎-Y): קירות בצדי הפתח ושלט מעליו
    side_w = X1 - OPEN_X
    for s in (-1, 1):
        cube('SideWall', (side_w, t, H), (s * (OPEN_X + side_w / 2), -HALF_W + t / 2, zc), M['paint'], 0.01)
        # פס צהוב לאורך הקירות שבצדי הפתח
        cube('SideStripe', (side_w - 0.1, 0.01, 0.12), (s * (OPEN_X + side_w / 2), -HALF_W - 0.006, F + 0.35), M['yellow'], 0)
    cube('Header', (OPEN_X * 2, t, ROOF - OPEN_TOP), (0, -HALF_W + t / 2, (ROOF + OPEN_TOP) / 2), M['paint'], 0.01)
    plane('Fascia', OPEN_X * 2 - 0.15, ROOF - OPEN_TOP - 0.06, (0, -HALF_W - 0.004, (ROOF + OPEN_TOP) / 2), (0, 0, 0), M['fascia'])
    # מסגרת פתח מאלומיניום
    cube('OpenFrameTop', (OPEN_X * 2 + 0.1, 0.12, 0.05), (0, -HALF_W + 0.04, OPEN_TOP - 0.025), M['brushed'], 0.01)
    for s in (-1, 1):
        cube('OpenFrameSide', (0.05, 0.12, OPEN_TOP - F), (s * OPEN_X, -HALF_W + 0.04, (OPEN_TOP + F) / 2), M['brushed'], 0.01)
    # חצאיות צד בין הגלגלים
    for y in (-HALF_W + 0.05, HALF_W - 0.05):
        cube('Skirt', (5.6, 0.04, 0.38), (0.5, y, F - 0.3), M['chassis'], 0.01)
    # פנסים אחוריים
    for s in (-1, 1):
        cube('Taillight', (0.04, 0.3, 0.12), (X0 - 0.03, s * 1.5, F + 0.2), M['tail'], 0.01)
        cube('Reflector', (0.03, 0.12, 0.06), (X0 - 0.03, s * 1.5, F + 0.05), M['tail'], 0.005)


def build_awning(M):
    """הדופן שהורמה וסוככת על הלקוחות (נוטה מעט כלפי מעלה)"""
    aw, al = OPEN_X * 2 + 0.4, 2.3
    tilt = 0.14
    pivot = Vector((0, -HALF_W, ROOF))
    d = Vector((0, -math.cos(tilt), math.sin(tilt)))
    c = pivot + d * (al / 2)
    o = cube('Awning', (aw, al, 0.07), c, M['paint'], 0.02, rot=(-tilt, 0, 0))
    cube('AwningEdge', (aw + 0.02, 0.06, 0.09), pivot + d * al, M['yellow'], 0.02, rot=(-tilt, 0, 0))
    plane('AwningUnder', aw - 0.1, al - 0.1, c - Vector((0, 0, 0.037)), (-tilt + math.pi / 2, 0, 0), M['awning_under'])
    for k in (0.6, 1.5, 2.1):
        p = pivot + d * k - Vector((0, 0, 0.045))
        cube('AwningLED', (aw - 0.5, 0.035, 0.012), p, M['led'], 0, rot=(-tilt, 0, 0))
    for s in (-1, 1):
        a = (s * (OPEN_X - 0.15), -HALF_W - 0.02, OPEN_TOP - 0.4)
        b = (s * (OPEN_X - 0.15), -(HALF_W + 1.55), ROOF + 0.15)
        rod('Strut', a, b, 0.022, M['brushed'])
    return o


def build_steps(M):
    steps = [(0.71, 1.95, 2.25), (0.47, 2.25, 2.55), (0.24, 2.55, 2.85)]
    for h, z0, z1 in steps:
        cube('Step', (OPEN_X * 2 - 0.1, z1 - z0, h), (0, -(z0 + z1) / 2, h / 2), M['oak'], 0.01)
        cube('StepLED', (OPEN_X * 2 - 0.3, 0.02, 0.012), (0, -(z1 + 0.001), h - 0.04), M['led'], 0)
    cube('StepRiser', (OPEN_X * 2 - 0.1, 0.1, F - 0.71), (0, -1.99, (F + 0.71) / 2), M['oak'], 0.01)
    for s in (-1, 1):
        x = s * (OPEN_X - 0.1)
        cube('RailPost', (0.04, 0.04, 1.0), (x, -2.82, 0.74), M['brushed'], 0.008)
        cube('RailPost', (0.04, 0.04, 1.0), (x, -1.98, F + 0.5), M['brushed'], 0.008)
        rod('Handrail', (x, -2.82, 1.24), (x, -1.98, F + 1.0), 0.022, M['brushed'])


def build_wheel(M, x, y):
    side = 1 if y > 0 else -1
    # צמיג עם פרופיל מעוגל (טורוס פחוס)
    bpy.ops.mesh.primitive_torus_add(major_radius=0.38, minor_radius=0.13, major_segments=48, minor_segments=16, location=(x, y, 0.5), rotation=(math.pi / 2, 0, 0))
    tire = bpy.context.active_object
    tire.scale = (1, 1, 1.25)
    tire.data.materials.append(M['tire'])
    for p in tire.data.polygons:
        p.use_smooth = True
    bpy.context.scene.collection.objects.unlink(tire) if tire.name in bpy.context.scene.collection.objects else None
    if tire.name not in COL.objects:
        COL.objects.link(tire)
    cyl('Rim', 0.29, 0.3, (x, y, 0.5), M['rim'], rot=(math.pi / 2, 0, 0))
    cyl('Hub', 0.1, 0.34, (x, y, 0.5), M['chrome'], rot=(math.pi / 2, 0, 0), verts=24)
    for k in range(8):  # ברגים
        a = k * math.pi / 4
        cyl('Lug', 0.018, 0.33, (x + math.cos(a) * 0.17, y, 0.5 + math.sin(a) * 0.17), M['chrome'], rot=(math.pi / 2, 0, 0), verts=8)


def build_cab(M):
    """קבינה: פרופיל צד מעוגל שמוזרק לרוחב, עם שמשה, דלתות, גריל ופנסים"""
    x0, w = X1 + 0.05, 2.5
    prof = [(0, 0), (2.5, 0), (2.56, 1.0), (2.55, 1.55), (2.25, 2.55), (2.0, 2.64), (0.15, 2.66), (0, 2.6)]
    me = bpy.data.meshes.new('Cab')
    bm = bmesh.new()
    hw = (w - 0.16) / 2
    front = [bm.verts.new((x0 + px, -hw, 0.55 + pz)) for px, pz in prof]
    back = [bm.verts.new((x0 + px, hw, 0.55 + pz)) for px, pz in prof]
    bm.faces.new(front)
    bm.faces.new(list(reversed(back)))
    n = len(prof)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((front[i], front[j], back[j], back[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me)
    bm.free()
    cab = link(bpy.data.objects.new('Cab', me))
    cab.data.materials.append(M['paint'])
    bv = cab.modifiers.new('bevel', 'BEVEL')
    bv.width = 0.09
    bv.segments = 5
    bv.limit_method = 'ANGLE'
    for p in cab.data.polygons:
        p.use_smooth = True
    # שמשה קדמית נוטה
    ws_c = Vector((x0 + 2.42, 0, 0.55 + 2.05))
    cube('Windshield', (0.02, w - 0.35, 0.92), ws_c, M['glass'], 0.02, rot=(0, -math.atan2(0.3, 1.0), 0))
    # חלונות צד, דלתות ומראות
    for s in (-1, 1):
        y = s * (w / 2 + 0.005)
        cube('SideWindow', (1.1, 0.02, 0.78), (x0 + 1.6, y, 0.55 + 2.03), M['glass'], 0.02)
        cube('DoorSeam', (0.015, 0.012, 1.7), (x0 + 0.95, y, 0.55 + 1.4), M['rubber'], 0)
        cube('DoorSeam', (0.015, 0.012, 1.7), (x0 + 2.25, y, 0.55 + 1.35), M['rubber'], 0)
        cube('Handle', (0.22, 0.04, 0.04), (x0 + 1.15, s * (w / 2 + 0.03), 0.55 + 1.6), M['chrome'], 0.01)
        cube('MirrorArm', (0.04, 0.32, 0.04), (x0 + 2.2, s * (w / 2 + 0.16), 0.55 + 2.0), M['chassis'], 0.01)
        cube('Mirror', (0.08, 0.2, 0.36), (x0 + 2.2, s * (w / 2 + 0.33), 0.55 + 2.0), M['chassis'], 0.03)
        cube('Headlight', (0.04, 0.34, 0.14), (x0 + 2.58, s * 0.85, 0.55 + 0.82), M['head'], 0.02)
        cube('Indicator', (0.04, 0.12, 0.08), (x0 + 2.58, s * 1.1, 0.55 + 0.82), mat('Amber', hexc('#ff9a1a'), 0.3, emit=hexc('#ff8a00'), emit_strength=1.5), 0.01)
        plane('DoorLogo', 1.2, 0.33, (x0 + 1.5, s * (w / 2 + 0.012), 0.55 + 1.38), (0, 0, 0 if s < 0 else math.pi), M['door'])
        cube('CabStripe', (2.3, 0.01, 0.1), (x0 + 1.25, s * (w / 2 + 0.008), 0.55 + 0.55), M['yellow'], 0)
    # גריל, פגוש ולוחית
    cube('Grille', (0.04, 1.2, 0.5), (x0 + 2.6, 0, 0.55 + 1.05), M['chassis'], 0.02)
    for i in range(6):
        cube('GrilleBar', (0.05, 1.15, 0.025), (x0 + 2.62, 0, 0.55 + 0.85 + i * 0.08), M['chrome'], 0.005)
    cube('Bumper', (0.24, w + 0.1, 0.26), (x0 + 2.62, 0, 0.55 + 0.2), M['chassis'], 0.05)
    cube('Plate', (0.01, 0.52, 0.11), (x0 + 2.75, 0, 0.55 + 0.2), mat('Plate', hexc('#f2c200'), 0.4), 0.005)
    # מגן שמש מעל השמשה
    cube('Visor', (0.25, w - 0.2, 0.05), (x0 + 2.15, 0, 0.55 + 2.68), M['paint'], 0.02, rot=(0, 0.15, 0))


def build(export=None, render=None):
    global COL
    clear()
    COL = bpy.data.collections.new('SY_Truck')
    bpy.context.scene.collection.children.link(COL)
    M = materials()
    build_body(M)
    build_awning(M)
    build_steps(M)
    for x in (-4.6, -3.5, 7.55):
        for y in (-1.55, 1.55):
            build_wheel(M, x, y)
    for s in (-1, 1):  # כנפיים מעל הגלגלים האחוריים
        cube('Fender', (2.4, 0.42, 0.05), (-4.05, s * 1.55, 1.08), M['chassis'], 0.02)
    build_cab(M)
    if render:
        render_preview(render)
    if export:
        os.makedirs(os.path.dirname(os.path.abspath(export)), exist_ok=True)
        bpy.ops.object.select_all(action='DESELECT')
        for o in COL.objects:
            o.select_set(True)
        bpy.ops.export_scene.gltf(filepath=os.path.abspath(export), export_format='GLB', use_selection=True,
                                  export_apply=True, export_image_format='WEBP', export_cameras=False, export_lights=False)
        print('exported', export)


def render_preview(path, env=None, view='front'):
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    sc.cycles.device = 'CPU'
    sc.cycles.samples = 48
    sc.cycles.use_denoising = True
    sc.render.resolution_x, sc.render.resolution_y = 1600, 900
    sc.view_settings.view_transform = 'AgX'
    w = sc.world or bpy.data.worlds.new('World')
    sc.world = w
    w.use_nodes = True
    nt = w.node_tree
    bg = nt.nodes['Background']
    env = env or os.path.join(HERE, '..', 'assets', 'sky', 'plaza-env.webp')
    if os.path.exists(env):
        et = nt.nodes.new('ShaderNodeTexEnvironment')
        et.image = bpy.data.images.load(env)
        nt.links.new(et.outputs['Color'], bg.inputs['Color'])
        bg.inputs['Strength'].default_value = 1.2
    sun = bpy.data.lights.new('Sun', 'SUN')
    sun.energy = 3.5
    so = bpy.data.objects.new('Sun', sun)
    so.rotation_euler = (math.radians(50), 0, math.radians(-35))
    sc.collection.objects.link(so)
    # רצפה
    bpy.ops.mesh.primitive_plane_add(size=60, location=(0, 0, 0))
    bpy.context.active_object.data.materials.append(mat('Ground', (0.42, 0.42, 0.42), 0.8))
    cam = bpy.data.objects.new('Cam', bpy.data.cameras.new('Cam'))
    cam.data.lens = 28
    sc.collection.objects.link(cam)
    cam.location = (7.5, -13.0, 3.0) if view == 'front' else (-9.5, 12.0, 2.6)
    d = (Vector((0.8, 0, 1.9)) if view == 'front' else Vector((-0.5, 0, 2.0))) - cam.location
    cam.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    sc.camera = cam
    sc.render.filepath = os.path.abspath(path)
    bpy.ops.render.render(write_still=True)
    print('rendered', path)


if __name__ == '__main__':
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    exp = argv[argv.index('--export') + 1] if '--export' in argv else None
    ren = argv[argv.index('--render') + 1] if '--render' in argv else None
    if '--back' in argv:
        build()
        render_preview(argv[argv.index('--back') + 1], view='back')
        sys.exit(0)
    if '--blend' in argv:
        build(export=exp)
        bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(argv[argv.index('--blend') + 1]))
    else:
        build(export=exp, render=ren)
