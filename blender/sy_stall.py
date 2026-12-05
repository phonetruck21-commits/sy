"""S.Y Mall – בסטה (דוכן שוק) עם תאורה אפויה. האתר משכפל אותה לכל הבסטות ברחבה.

הרצה: blender -b -P blender/sy_stall.py -- --export assets/models/mall/stall.glb [--size 2048 --samples 48]

מידות: רוחב 2.6, עומק 1.5. החזית (הצד של הלקוחות) ב-z=0 של האתר, המוכר עומד מאחורי הדלפק.
מה מצויר באתר לכל עסק: השלט, שוליית הסוכך בצבע המותג, המוצרים והמוכר/ת.
"""
import bpy, math, os, sys
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import sy_truck as T  # noqa: E402
import sy_interior as I  # noqa: E402

W, D = 2.6, 1.5
FRONT_H, BACK_H = 2.35, 2.7   # גובה הסוכך מקדימה ומאחור
COUNTER_H = 0.95


def by(z):
    return -z


def uv_mat(name, image, rough=0.8):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    b = nt.nodes['Principled BSDF']
    b.inputs['Roughness'].default_value = rough
    it = nt.nodes.new('ShaderNodeTexImage')
    it.image = bpy.data.images.load(os.path.join(HERE, 'textures', image), check_existing=True)
    uv = nt.nodes.new('ShaderNodeUVMap')
    uv.uv_map = 'UVMap'
    nt.links.new(uv.outputs['UV'], it.inputs['Vector'])
    nt.links.new(it.outputs['Color'], b.inputs['Base Color'])
    return m


def build():
    T.clear()
    T.COL = bpy.data.collections.new('SY_Stall')
    bpy.context.scene.collection.children.link(T.COL)
    M = dict(
        oak=I.tex_mat('SOak', 'oak_veneer_01_diff.jpg', 0.9, (0.95, 0.85, 0.75), 0.55),
        crate=I.tex_mat('SCrate', 'oak_veneer_01_diff.jpg', 0.7, (0.85, 0.72, 0.58), 0.7),
        black=T.mat('SBlack', (0.02, 0.022, 0.026), 0.4, 0.8),
        white=T.mat('SWhite', (0.85, 0.85, 0.84), 0.4),
        canvas=uv_mat('SCanvas', 'canopy_canvas.jpg'),
    )
    o = []
    add = o.append
    # דלפק מארגזי עץ: לוחות אופקיים עם רווחים, ומשטח עליון
    cz = -0.32
    for i in range(4):
        add(T.cube('Slat', (W - 0.1, 0.03, 0.19), (0, by(cz + 0.27), 0.12 + i * 0.22), M['crate'], 0.006))
    for s in (-1, 1):
        add(T.cube('CounterSide', (0.05, 0.56, COUNTER_H - 0.05), (s * (W / 2 - 0.08), by(cz), (COUNTER_H - 0.05) / 2), M['crate'], 0.006))
    add(T.cube('CounterBack', (W - 0.1, 0.03, COUNTER_H - 0.05), (0, by(cz - 0.27), (COUNTER_H - 0.05) / 2), M['crate'], 0.004))
    add(T.cube('CounterTop', (W + 0.1, 0.66, 0.05), (0, by(cz + 0.03), COUNTER_H), M['oak'], 0.01))
    # מדף אחורי עם שתי קומות
    sz = -D + 0.18
    for s in (-1, 1):
        add(T.cube('ShelfPost', (0.04, 0.3, 1.75), (s * (W / 2 - 0.2), by(sz), 0.875), M['oak'], 0.005))
    for y in (0.75, 1.15, 1.55):
        add(T.cube('Shelf', (W - 0.36, 0.32, 0.035), (0, by(sz), y), M['oak'], 0.006))
    add(T.cube('ShelfBack', (W - 0.36, 0.02, 1.0), (0, by(sz - 0.15), 1.2), M['white'], 0.004))
    # עמודים
    for s in (-1, 1):
        add(T.cube('PostFront', (0.05, 0.05, FRONT_H), (s * W / 2, by(-0.05), FRONT_H / 2), M['black'], 0.006))
        add(T.cube('PostBack', (0.05, 0.05, BACK_H), (s * W / 2, by(-D), BACK_H / 2), M['black'], 0.006))
        add(T.cube('Foot', (0.22, 0.22, 0.03), (s * W / 2, by(-0.05), 0.015), M['black'], 0.006))
        add(T.cube('Foot', (0.22, 0.22, 0.03), (s * W / 2, by(-D), 0.015), M['black'], 0.006))
    # סוכך בד משופע (מאחור גבוה, מקדימה נמוך, בולט קדימה)
    back = Vector((0, by(-D - 0.08), BACK_H + 0.02))
    front = Vector((0, by(0.4), FRONT_H - 0.08))
    length = (front - back).length
    mid = (front + back) / 2
    ang = math.atan2(front.z - back.z, -(front.y - back.y))
    cv = T.plane('Canopy', W + 0.3, length, mid, (-math.pi / 2 - ang, 0, 0), M['canvas'])  # פונה למעלה
    add(cv)
    under = T.plane('CanopyUnder', W + 0.3, length, mid - Vector((0, 0, 0.01)), (math.pi / 2 - ang, 0, 0), M['canvas'])  # פונה למטה
    add(under)
    # קורת חזית לשלט
    add(T.cube('SignBoard', (W + 0.1, 0.05, 0.36), (0, by(0.42), FRONT_H + 0.12), M['black'], 0.008))
    # שרשרת נורות לאורך קצה הסוכך
    bulb = T.mat('SBulb', (1, 0.9, 0.7), 0.3, emit=(1, 0.82, 0.55), emit_strength=25.0)
    for i in range(11):
        x = -W / 2 - 0.1 + i * (W + 0.2) / 10
        sag = 0.06 * math.sin(i / 10 * math.pi)
        add(T.cyl('Bulb', 0.028, 0.06, (x, by(0.38), FRONT_H - 0.2 - sag), bulb, verts=12))
    # אור לאפייה: מנורה חמה מתחת לסוכך, אור יום
    for x in (-0.6, 0.6):
        L = bpy.data.lights.new('Warm', 'POINT')
        L.energy = 45
        L.color = (1.0, 0.85, 0.65)
        L.shadow_soft_size = 0.3
        lo = bpy.data.objects.new('Warm', L)
        lo.location = (x, by(-0.5), FRONT_H - 0.25)
        bpy.context.scene.collection.objects.link(lo)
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
    bg.inputs['Strength'].default_value = 2.2
    T.cube('Ground', (30, 30, 0.02), (0, 0, -0.01), T.mat('SGround', (0.5, 0.5, 0.49), 0.8))
    return o


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    get = lambda k, d=None: argv[argv.index(k) + 1] if k in argv else d
    objs = build()
    obj, img = I.join_and_bake(objs, int(get('--size', 2048)), int(get('--samples', 48)))
    obj.name = 'SY_Stall'
    out_png = os.path.join(HERE, 'textures', 'stall_bake.png')
    I.finish(obj, img, out_png)
    exp = get('--export')
    if exp:
        os.makedirs(os.path.dirname(os.path.abspath(exp)), exist_ok=True)
        bpy.ops.object.select_all(action='DESELECT')
        obj.select_set(True)
        bpy.ops.export_scene.gltf(filepath=os.path.abspath(exp), export_format='GLB', use_selection=True,
                                  export_image_format='WEBP', export_cameras=False, export_lights=False)
        print('exported', exp)
    if '--blend' in argv:
        bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(get('--blend')))


if __name__ == '__main__':
    main()
