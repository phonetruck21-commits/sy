"""S.Y Mall – קומה 1: אולם קניות סגור עם תאורה אפויה. הבסטות מוצבות בו מהאתר.

הרצה: blender -b -P blender/sy_floor1.py -- --export assets/models/mall/floor1.glb [--size 2048 --samples 48]

האולם: 30 × 12 מטר, גובה 5. באתר הוא ממוקם ב-(0, 0, -60).
צירי האתר: x לאורך האולם, z לרוחבו. המעליות בקצה x=-15, קיר עץ עם שלט הקומה בקצה x=+15.
שורות הבסטות: A ב-z=-3 (פונה ל-+z), B ב-z=+3 (פונה ל-‎-z), מעבר באמצע.
"""
import bpy, math, os, sys
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import sy_truck as T  # noqa: E402
import sy_interior as I  # noqa: E402

LX, LZ, H = 15.0, 6.0, 5.0  # חצי אורך, חצי רוחב, גובה


def by(z):
    return -z


def build():
    T.clear()
    T.COL = bpy.data.collections.new('SY_Floor1')
    bpy.context.scene.collection.children.link(T.COL)
    M = dict(
        floor=I.tex_mat('FFloor', 'concrete_floor_02_diff.jpg', 3.0, (0.95, 0.93, 0.9), 0.25),
        wall=I.tex_mat('FWall', 'plastered_wall_04_diff.jpg', 3.0, (1.08, 1.07, 1.05), 0.9),
        oak=I.tex_mat('FOak', 'oak_veneer_01_diff.jpg', 1.2, (1.0, 0.92, 0.82), 0.5),
        white=T.mat('FWhite', (0.9, 0.9, 0.89), 0.4),
        steel=T.mat('FSteel', (0.62, 0.63, 0.65), 0.25, 1.0),
        black=T.mat('FBlack', (0.02, 0.022, 0.026), 0.4, 0.6),
        green=T.mat('FGreen', (0.07, 0.2, 0.06), 0.8),
        pot=T.mat('FPot', (0.12, 0.12, 0.13), 0.5),
    )
    sky = T.mat('FSky', (1, 1, 1), 0.5, emit=(0.95, 0.97, 1.0), emit_strength=22.0)
    o = []
    add = o.append
    P = math.pi
    # רצפה, תקרה וקירות (פונים פנימה)
    add(T.plane('Floor', 2 * LX, 2 * LZ, (0, 0, 0.001), (-P / 2, 0, 0), M['floor']))
    add(T.plane('Ceil', 2 * LX, 2 * LZ, (0, 0, H), (P / 2, 0, 0), M['white']))
    add(T.plane('WallN', 2 * LX, H, (0, by(-LZ), H / 2), (0, 0, 0), M['wall']))
    add(T.plane('WallS', 2 * LX, H, (0, by(LZ), H / 2), (0, 0, P), M['wall']))
    add(T.plane('WallW', 2 * LZ, H, (-LX, 0, H / 2), (0, 0, P / 2), M['wall']))
    add(T.plane('WallE', 2 * LZ, H, (LX, 0, H / 2), (0, 0, -P / 2), M['wall']))
    # פס עץ תחתון לאורך הקירות הארוכים
    for z in (-LZ + 0.03, LZ - 0.03):
        add(T.cube('Wainscot', (2 * LX - 0.2, 0.04, 1.1), (0, by(z), 0.55), M['oak'], 0.005))
    # קיר עץ (רפפות) בקצה המזרחי – רקע לשלט הקומה
    for i in range(24):
        zz = -LZ + 0.6 + i * ((2 * LZ - 1.2) / 23)
        add(T.cube('Slat', (0.08, 0.07, H - 0.4), (LX - 0.06, by(zz), (H - 0.4) / 2 + 0.2), M['oak'], 0.006))
    # עמודים לאורך הקירות
    for x in (-11.5, -4.0, 4.0, 11.5):
        for z in (-LZ + 0.45, LZ - 0.45):
            add(T.cube('Column', (0.55, 0.55, H), (x, by(z), H / 2), M['white'], 0.02))
            add(T.cube('ColBase', (0.6, 0.6, 0.12), (x, by(z), 0.06), M['black'], 0.01))
    # תקרה: פסי אור (סקיילייט) לאורך האולם וקורות
    for z in (-3.0, 0.0, 3.0):
        T.cube('Skylight', (2 * LX - 3, 0.7, 0.02), (0, by(z), H - 0.015), sky)
    for x in range(-14, 15, 2):
        add(T.cube('Beam', (0.12, 2 * LZ - 0.2, 0.25), (x, 0, H - 0.13), M['white'], 0.01))
    # מעליות בקצה המערבי
    for z in (-1.4, 1.4):
        add(T.cube('LiftFrame', (0.12, 1.6, 2.6), (-LX + 0.06, by(z), 1.3), M['black'], 0.01))
        for s in (-1, 1):
            add(T.cube('LiftDoor', (0.04, 0.68, 2.3), (-LX + 0.14, by(z + s * 0.35), 1.17), M['steel'], 0.004))
        add(T.cube('LiftBtn', (0.04, 0.12, 0.2), (-LX + 0.13, by(z + 0.95), 1.15), M['steel'], 0.01))
    # עציצים וספסלים בקצוות המעבר
    for x in (-12.6, 12.0):
        for z in (-1.3, 1.3):
            add(T.cyl('Pot', 0.38, 0.6, (x, by(z), 0.3), M['pot'], verts=24))
            bush = bpy.data.meshes.new('Bush')
            import bmesh
            bm = bmesh.new()
            bmesh.ops.create_icosphere(bm, subdivisions=2, radius=0.5)
            bm.to_mesh(bush)
            bm.free()
            bo = T.link(bpy.data.objects.new('Bush', bush))
            bo.location = (x, by(z), 0.95)
            bo.scale = (1, 1, 1.25)
            bo.data.materials.append(M['green'])
            add(bo)
    for x in (-6.4, 6.4):
        add(T.cube('Bench', (1.8, 0.5, 0.06), (x, 0, 0.45), M['oak'], 0.01))
        for s in (-1, 1):
            add(T.cube('BenchLeg', (0.06, 0.45, 0.42), (x + s * 0.75, 0, 0.21), M['black'], 0.005))
    # אור לאפייה
    for x in (-10, 0, 10):
        L = bpy.data.lights.new('Area', 'AREA')
        L.energy = 900
        L.size = 4
        L.color = (1.0, 0.97, 0.92)
        lo = bpy.data.objects.new('Area', L)
        lo.location = (x, 0, H - 0.3)
        bpy.context.scene.collection.objects.link(lo)
    sc = bpy.context.scene
    w = sc.world or bpy.data.worlds.new('World')
    sc.world = w
    w.use_nodes = True
    w.node_tree.nodes['Background'].inputs['Strength'].default_value = 0.3
    return o


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    get = lambda k, d=None: argv[argv.index(k) + 1] if k in argv else d
    objs = build()
    obj, img = I.join_and_bake(objs, int(get('--size', 2048)), int(get('--samples', 48)))
    obj.name = 'SY_Floor1'
    out_png = os.path.join(HERE, 'textures', 'floor1_bake.png')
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
