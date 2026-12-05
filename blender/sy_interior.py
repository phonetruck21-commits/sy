"""S.Y Phone Truck – פנים החנות עם תאורה "אפויה" (Baked lighting).

Blender מחשב את האור האמיתי (פסי לד בתקרה, אור יום מהפתח, החזרות בין הקירות, צללים רכים)
וצורב אותו לתוך טקסטורה אחת. באתר המשטחים מוצגים עם הטקסטורה הזו – נראה כמו צילום, בלי עלות ביצועים.

הרצה:  blender -b -P blender/sy_interior.py -- --export assets/models/truck/sy-interior.glb [--samples 128] [--size 2048] [--preview out.png]
המידות זהות ל-buildInterior ב-js/truck.js (שם המדפים, השולחן והדלפק נשארים במקומם).
"""
import bpy, bmesh, math, os, sys
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import sy_truck as T  # noqa: E402  (בונה את המעטפת החיצונית – היא חוסמת את האור כמו במציאות)

F, CEIL = 0.95, 3.68
X0, X1, Z0, Z1 = -6.1, 6.1, -1.95, 1.95
OPEN_X, OPEN_TOP = 3.9, 3.42
SHELVES = [F + 1.0, F + 1.48]
TABLE_X0, TABLE_X1, TABLE_Z = -2.95, 0.95, 0.25


def by(z):  # ציר z של האתר → ציר y של בלנדר
    return -z


def tex_mat(name, image, scale, tint=(1, 1, 1), rough=0.5):
    """חומר עם טקסטורה בהקרנת קופסה (לא צריך UV) – הצבע נצרב בתוך האפייה"""
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    b = nt.nodes['Principled BSDF']
    b.inputs['Roughness'].default_value = rough
    tc = nt.nodes.new('ShaderNodeTexCoord')
    mp = nt.nodes.new('ShaderNodeMapping')
    mp.inputs['Scale'].default_value = (1 / scale, 1 / scale, 1 / scale)
    it = nt.nodes.new('ShaderNodeTexImage')
    it.image = bpy.data.images.load(os.path.join(HERE, 'textures', image), check_existing=True)
    it.projection = 'BOX'
    it.projection_blend = 0.2
    mix = nt.nodes.new('ShaderNodeMix')
    mix.data_type = 'RGBA'
    mix.blend_type = 'MULTIPLY'
    mix.inputs['Factor'].default_value = 1.0
    mix.inputs['B'].default_value = (*tint, 1)
    nt.links.new(tc.outputs['Object'], mp.inputs['Vector'])
    nt.links.new(mp.outputs['Vector'], it.inputs['Vector'])
    nt.links.new(it.outputs['Color'], mix.inputs['A'])
    nt.links.new(mix.outputs['Result'], b.inputs['Base Color'])
    return m


def build_interior():
    M = dict(
        floor=tex_mat('IFloor', 'concrete_floor_02_diff.jpg', 2.0, (0.62, 0.6, 0.58), 0.35),
        wall=tex_mat('IWall', 'plastered_wall_04_diff.jpg', 2.5, (1.05, 1.03, 1.0), 0.9),
        oak=tex_mat('IOak', 'oak_veneer_01_diff.jpg', 1.2, (1.0, 0.95, 0.9), 0.5),
        white=T.mat('IWhite', (0.86, 0.86, 0.85), 0.25, coat=0.6),
        charcoal=T.mat('ICharcoal', (0.03, 0.032, 0.036), 0.8),
    )
    objs = []
    add = objs.append
    L, W = X1 - X0 - 0.16, Z1 - Z0 - 0.16
    H = CEIL - F
    # רצפה, תקרה וקירות: משטחים שפונים פנימה בלבד (כל הטקסטורה הולכת למה שרואים)
    P = math.pi
    add(T.plane('IFloor', L, W, (0, 0, F + 0.001), (-P / 2, 0, 0), M['floor']))
    add(T.plane('ICeil', L, W, (0, 0, CEIL), (P / 2, 0, 0), M['wall']))
    add(T.plane('IBack', L, H, (0, by(Z0 + 0.095), F + H / 2), (0, 0, 0), M['wall']))
    add(T.plane('IEndL', W, H, (X0 + 0.095, 0, F + H / 2), (0, 0, P / 2), M['wall']))
    add(T.plane('IEndR', W, H, (X1 - 0.095, 0, F + H / 2), (0, 0, -P / 2), M['wall']))
    side_w = X1 - 0.08 - OPEN_X
    for s in (-1, 1):
        add(T.plane('IFront', side_w, H, (s * (OPEN_X + side_w / 2), by(Z1 - 0.095), F + H / 2), (0, 0, P), M['wall']))
    add(T.plane('IHeader', OPEN_X * 2, CEIL - OPEN_TOP, (0, by(Z1 - 0.095), (CEIL + OPEN_TOP) / 2), (0, 0, P), M['wall']))
    # קיר אביזרים
    wx0, wx1 = -3.0, 1.6
    wl, wc = wx1 - wx0, (wx0 + wx1) / 2
    add(T.cube('IAccPanel', (wl + 0.3, 0.03, H - 0.1), (wc, by(Z0 + 0.105), F + (H - 0.1) / 2), M['charcoal'], 0.005))
    add(T.cube('IAccOak', (wl, 0.02, 1.55), (wc, by(Z0 + 0.125), F + 1.25), M['oak'], 0.003))
    for y in SHELVES:
        add(T.cube('IShelf', (wl - 0.15, 0.3, 0.03), (wc, by(Z0 + 0.27), y - 0.015), M['white'], 0.006))
    # שולחן התצוגה
    tl, tc = TABLE_X1 - TABLE_X0, (TABLE_X0 + TABLE_X1) / 2
    add(T.cube('ITableBase', (tl - 0.2, 0.72, 0.86), (tc, by(TABLE_Z), F + 0.43), M['white'], 0.02))
    add(T.cube('ITableTop', (tl, 0.9, 0.04), (tc, by(TABLE_Z), F + 0.88), M['oak'], 0.01))
    # דלפק קופה
    add(T.cube('ICounter', (0.6, 1.55, 1.0), (4.8, by(-0.55), F + 0.5), M['white'], 0.02))
    add(T.cube('ICounterTop', (0.66, 1.6, 0.04), (4.8, by(-0.55), F + 1.02), M['oak'], 0.01))
    return objs


def add_lights():
    """אותם מקורות אור כמו באתר: 3 פסי לד בתקרה ושתי מנורות; אור יום נכנס מהפתח"""
    led = T.mat('LEDBake', (1, 1, 1), 0.5, emit=(1.0, 0.95, 0.86), emit_strength=140.0)
    L = X1 - X0 - 0.16
    for z in (-1.0, 0.0, 1.0):
        T.cube('LEDStrip', (L - 0.6, 0.045, 0.012), (0, by(z), CEIL - 0.007), led)
    for y in SHELVES:  # לד חם מתחת למדפים
        T.cube('LEDShelf', (4.35, 0.02, 0.008), (-0.7, by(Z0 + 0.38), y - 0.034), T.mat('LEDWarm', (1, 1, 1), 0.5, emit=(1, 0.9, 0.75), emit_strength=40.0))
    for x in (-2.6, 2.6):
        l = bpy.data.lights.new('Lamp', 'POINT')
        l.energy = 450
        l.color = (1.0, 0.95, 0.88)
        l.shadow_soft_size = 0.4
        o = bpy.data.objects.new('Lamp', l)
        o.location = (x, by(-0.2), CEIL - 0.3)
        bpy.context.scene.collection.objects.link(o)
    sc = bpy.context.scene
    w = sc.world or bpy.data.worlds.new('World')
    sc.world = w
    w.use_nodes = True
    nt = w.node_tree
    bg = nt.nodes['Background']
    env = os.path.join(HERE, '..', 'assets', 'sky', 'plaza-env.webp')
    if os.path.exists(env):
        et = nt.nodes.new('ShaderNodeTexEnvironment')
        et.image = bpy.data.images.load(env)
        nt.links.new(et.outputs['Color'], bg.inputs['Color'])
    bg.inputs['Strength'].default_value = 1.0
    # קרקע מחוץ למשאית – מחזירה אור יום פנימה
    T.cube('Ground', (60, 60, 0.02), (0, 0, -0.01), T.mat('GroundBake', (0.45, 0.45, 0.44), 0.8))


def join_and_bake(objs, size, samples):
    # מחיקת פאות תחתונות של רהיטים (צמודות לרצפה – אף אחד לא רואה אותן)
    for o in objs:
        if o.name.startswith(('ITableBase', 'ICounter')) and not o.name.startswith('ICounterTop'):
            bm = bmesh.new(); bm.from_mesh(o.data)
            bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.normal.z < -0.9], context='FACES')
            bm.to_mesh(o.data); bm.free()
    # מחילים את ה-bevel ומאחדים לאובייקט אחד
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.convert(target='MESH')
    bpy.ops.object.join()
    obj = bpy.context.view_layer.objects.active
    obj.name = 'SY_Interior'
    # מעבירים את המיקום לתוך המש (מרכז בראשית) – הקואורדינטות של החומרים הופכות לקואורדינטות עולם
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    # UV לאפייה
    me = obj.data
    bake_uv = me.uv_layers.new(name='Bake')
    me.uv_layers.active = bake_uv
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.004, area_weight=0.0, scale_to_bounds=True)
    bpy.ops.object.mode_set(mode='OBJECT')
    img = bpy.data.images.new('InteriorBake', size, size, float_buffer=True)
    for m in me.materials:
        n = m.node_tree.nodes.new('ShaderNodeTexImage')
        n.image = img
        m.node_tree.nodes.active = n
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    sc.cycles.device = 'CPU'
    sc.cycles.samples = samples
    sc.render.bake.margin = 6
    sc.view_settings.view_transform = 'AgX'
    sc.view_settings.exposure = 0.6
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    print('baking…', size, samples)
    bpy.ops.object.bake(type='COMBINED', pass_filter={'DIRECT', 'INDIRECT', 'DIFFUSE', 'EMIT'}, use_clear=True)
    return obj, img


def finish(obj, img, out_png):
    img.filepath_raw = out_png
    img.file_format = 'PNG'
    # שומרים כתמונה רגילה (sRGB) אחרי המרת הצבע של הסצנה
    img.save_render(out_png, scene=bpy.context.scene)
    # חומר אחד: הטקסטורה האפויה, בלי תאורה נוספת (באתר: MeshBasicMaterial)
    baked = bpy.data.materials.new('BakedInterior')
    baked.use_nodes = True
    nt = baked.node_tree
    b = nt.nodes['Principled BSDF']
    it = nt.nodes.new('ShaderNodeTexImage')
    it.image = bpy.data.images.load(out_png)
    uv = nt.nodes.new('ShaderNodeUVMap')
    uv.uv_map = 'Bake'
    nt.links.new(uv.outputs['UV'], it.inputs['Vector'])
    nt.links.new(it.outputs['Color'], b.inputs['Base Color'])
    b.inputs['Roughness'].default_value = 1.0
    me = obj.data
    me.materials.clear()
    me.materials.append(baked)
    for p in me.polygons:
        p.material_index = 0
    # רק ה-UV של האפייה יוצא
    for u in list(me.uv_layers):
        if u.name != 'Bake':
            me.uv_layers.remove(u)


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    get = lambda k, d=None: argv[argv.index(k) + 1] if k in argv else d
    size, samples = int(get('--size', 2048)), int(get('--samples', 128))
    export = get('--export')
    T.build()                       # המעטפת החיצונית
    objs = build_interior()
    add_lights()
    obj, img = join_and_bake(objs, size, samples)
    out_png = os.path.join(HERE, 'textures', 'interior_bake.png')
    finish(obj, img, out_png)
    if export:
        bpy.ops.object.select_all(action='DESELECT')
        obj.select_set(True)
        bpy.ops.export_scene.gltf(filepath=os.path.abspath(export), export_format='GLB', use_selection=True,
                                  export_image_format='WEBP', export_cameras=False, export_lights=False)
        print('exported', export)
    if '--blend' in argv:
        bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(get('--blend')))


if __name__ == '__main__':
    main()
