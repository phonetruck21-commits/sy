"""S.Y Mall – חנות פופ-אפ אחת, עם תאורה אפויה. האתר משכפל אותה ל-8 המקומות במתחם.

הרצה: blender -b -P blender/sy_popup.py -- --export assets/models/mall/popup.glb [--size 2048 --samples 64] [--preview out.png]

מידות כמו ב-js/mall3d.js: רוחב 4.2, עומק 2.6, גובה 3.1. החזית ב-z=0 של האתר (y=0 בבלנדר), הקיר האחורי מאחור.
מה נשאר בקוד ומשתנה לכל עסק: השלט עם השם, פס צבע המותג, המוצרים והפוסטר "להשכרה".
"""
import bpy, bmesh, math, os, sys
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import sy_truck as T  # noqa: E402
import sy_interior as I  # noqa: E402  (tex_mat) – הייבוא לא מריץ את האפייה של הפנים

W, D, H = 4.2, 2.6, 3.1


def by(z):
    return -z


def build():
    T.clear()
    T.COL = bpy.data.collections.new('SY_Popup')
    bpy.context.scene.collection.children.link(T.COL)
    M = dict(
        oak=I.tex_mat('POak', 'oak_veneer_01_diff.jpg', 1.0, (1.0, 0.95, 0.9), 0.5),
        wall=I.tex_mat('PWall', 'plastered_wall_04_diff.jpg', 2.0, (1.06, 1.05, 1.03), 0.9),
        white=T.mat('PWhite', (0.88, 0.88, 0.87), 0.3, coat=0.5),
        black=T.mat('PBlack', (0.02, 0.022, 0.026), 0.35, 0.8),
    )
    o = []
    add = o.append
    P = math.pi
    # במת עץ
    add(T.cube('Deck', (W + 0.3, D + 0.5, 0.12), (0, by(-D / 2 + 0.25), 0.06), M['oak'], 0.01))
    # קירות: משטח פנימי ומשטח חיצוני לכל קיר (בלי פאות נסתרות)
    add(T.plane('BackIn', W - 0.1, H - 0.12, (0, by(-D + 0.05), 0.12 + (H - 0.12) / 2), (0, 0, 0), M['wall']))
    add(T.plane('BackOut', W + 0.1, H, (0, by(-D - 0.05), H / 2), (0, 0, P), M['wall']))
    for s in (-1, 1):
        x = s * W / 2
        add(T.plane('SideIn', D - 0.05, H - 0.12, (x - s * 0.05, by(-D / 2), 0.12 + (H - 0.12) / 2), (0, 0, -s * P / 2), M['wall']))
        add(T.plane('SideOut', D + 0.1, H, (x + s * 0.05, by(-D / 2), H / 2), (0, 0, s * P / 2), M['wall']))
        add(T.cube('SideEdge', (0.1, 0.02, H), (x, by(0.0), H / 2), M['wall']))
        add(T.cube('Post', (0.05, 0.05, H + 0.02), (s * (W / 2 + 0.03), by(0.02), H / 2), M['black'], 0.006))
    # גג ותקרה
    add(T.cube('Roof', (W + 0.12, D + 0.1, 0.08), (0, by(-D / 2), H + 0.04), M['wall'], 0.01))
    add(T.plane('Ceil', W - 0.1, D - 0.05, (0, by(-D / 2), H - 0.001), (P / 2, 0, 0), M['white']))
    add(T.cube('FrontBeam', (W + 0.12, 0.05, 0.03), (0, by(0.02), H + 0.08), M['black'], 0.005))
    # לוח השלט (השם עצמו מצויר באתר)
    add(T.cube('SignBoard', (W + 0.12, 0.06, W / 7 + 0.08), (0, by(0.0), H + 0.42), M['black'], 0.01))
    # מסילת ספוטים בתקרה + 3 גופי תאורה
    add(T.cube('Track', (W - 0.6, 0.04, 0.03), (0, by(-D * 0.35), H - 0.02), M['black'], 0.004))
    spots = []
    for x in (-1.25, 0.0, 1.25):
        base = Vector((x, by(-D * 0.35), H - 0.06))
        c = T.cyl('SpotBody', 0.045, 0.16, base + Vector((0, 0.05, -0.06)), M['black'], rot=(math.radians(-35), 0, 0), verts=20)
        add(c)
        spots.append((x, base))
    # דלפק: לבן עם משטח אלון
    add(T.cube('Counter', (1.2, 0.5, 0.9), (W / 2 - 0.8, by(-0.8), 0.12 + 0.45), M['white'], 0.015))
    add(T.cube('CounterTop', (1.26, 0.56, 0.04), (W / 2 - 0.8, by(-0.8), 1.04), M['oak'], 0.008))
    # תאורה לאפייה
    led = T.mat('PLed', (1, 1, 1), 0.5, emit=(1, 0.96, 0.9), emit_strength=110.0)
    T.cube('LedStrip', (W - 0.8, 0.12, 0.01), (0, by(-D * 0.55), H - 0.012), led)
    T.cube('SignLed', (W - 0.2, 0.03, 0.02), (0, by(0.06), H + 0.1), led)
    for x, base in spots:
        L = bpy.data.lights.new('Spot', 'SPOT')
        L.energy = 700
        L.color = (1.0, 0.93, 0.82)
        L.spot_size = math.radians(55)
        L.spot_blend = 0.6
        L.shadow_soft_size = 0.05
        so = bpy.data.objects.new('Spot', L)
        so.location = base + Vector((0, 0.06, -0.12))
        tgt = Vector((x, by(-D + 0.05), 1.5))
        so.rotation_euler = (tgt - so.location).to_track_quat('-Z', 'Y').to_euler()
        bpy.context.scene.collection.objects.link(so)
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
    T.cube('Ground', (40, 40, 0.02), (0, 0, -0.01), T.mat('PGround', (0.5, 0.5, 0.49), 0.8))
    return o


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    get = lambda k, d=None: argv[argv.index(k) + 1] if k in argv else d
    size, samples = int(get('--size', 2048)), int(get('--samples', 64))
    objs = build()
    obj, img = I.join_and_bake(objs, size, samples)
    obj.name = 'SY_Popup'
    out_png = os.path.join(HERE, 'textures', 'popup_bake.png')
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


main()
