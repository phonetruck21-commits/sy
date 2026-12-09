"""S.Y Galleria – Blockout (שלב 1 בתהליך: נפחים בלבד, קנה מידה אמיתי במטרים).
מידות זהות ל-js/galleria.js ול-slotPose ב-js/mall3d.js, כדי לבדוק התמצאות ומעבר בין כל הבסטות.
הרצה:  blender -b -P blender/sy_galleria_blockout.py   (או python עם חבילת bpy)
פלט:   assets/models/mall/galleria_blockout.glb   – נטען בדפדפן עם ?world=galleria&blockout=1
ציר: Blender Z למעלה; ה-GLB מייצא Y למעלה, ו-y של בלנדר הופך ל- -z בדפדפן.
"""
import math, os, bpy

X, Z0, Z1, DECK, EAVE, RISE, BAY, EDGE = 10.5, -6.0, 34.0, 4.8, 9.2, 3.4, 4.0, 8.7
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'assets', 'models', 'mall', 'galleria_blockout.glb')

bpy.ops.wm.read_factory_settings(use_empty=True)
def mat(name, rgb):
    m = bpy.data.materials.new(name); m.use_nodes = True
    m.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (*rgb, 1); return m
MAT = {k: mat(k, c) for k, c in {'floor': (.85, .8, .72), 'wall': (.92, .9, .86), 'steel': (.2, .22, .25), 'stall': (.75, .55, .35),
                                   'flag': (.95, .8, .1), 'truck': (.9, .9, .9), 'walk': (.4, .7, .4), 'pod': (.12, .42, 1)}.items()}
def box(name, w, d, h, x, z, y0=0.0, m='wall', rot=0.0):
    """w: רוחב ב-x, d: עומק ב-z של הדפדפן, h: גובה; x,z בקואורדינטות הדפדפן"""
    bpy.ops.mesh.primitive_cube_add(size=1, location=(x, -z, y0 + h / 2))
    o = bpy.context.object; o.name = name; o.scale = (w, d, h); o.rotation_euler[2] = -rot
    o.data.materials.append(MAT[m]); return o

LZ, CZ = Z1 - Z0, (Z0 + Z1) / 2
box('floor', 2 * X, LZ, 0.02, 0, CZ, -0.02, 'floor')
box('walk_lane', 7.8, 28, 0.005, 0, 18, 0, 'walk')          # נתיב ההליכה (לבדיקת התמצאות)
for s in (-1, 1):
    box(f'wall{s}', 0.3, LZ, EAVE, s * X, CZ)
    box(f'deck{s}', X - EDGE, LZ, 0.42, s * (EDGE + (X - EDGE) / 2), CZ, DECK - 0.42)
    for z in range(int(Z0) + 4, int(Z1) - 1, 8):
        box(f'col{s}_{z}', 0.32, 0.32, DECK - 0.42, s * (EDGE + 0.35), z, 0, 'steel')
box('flagship_wall', 2 * X, 0.3, EAVE, 0, Z0 - 0.15, 0, 'flag')
box('truck', 14.8, 3.9, 3.85, 1.3, 0, 0, 'truck')
# בסטות: L/R לאורך השדרה, F = עמדות הדגמה של חנות הדגל (2.6 רוחב × 1.95 עומק)
GZ = {1: 12.2, 2: 15.6, 3: 19.0, 4: 22.4}
for i, z in GZ.items():
    box(f'L{i}', 1.95, 2.6, 2.35, -7 - 0.53, z, 0, 'stall')
    box(f'R{i}', 1.95, 2.6, 2.35, 7 + 0.53, z, 0, 'stall')
for n, (x, z) in {'F1': (-7, 4.8), 'F2': (7, 4.8), 'F3': (-7, 8.2)}.items():
    box(n, 1.95, 2.6, 2.35, x + (0.53 if x > 0 else -0.53), z, 0, 'pod')
box('lift', 2.0, 2.0, 3.0, 8.7 + 0.6, 8.4, 0, 'steel')
# קשתות הגג
R = (X * X + RISE * RISE) / (2 * RISE); cy = EAVE + RISE - R; A = math.asin(X / R); N = 14
z = Z0
while z <= Z1 + 0.01:
    for i in range(N):
        f0, f1 = -A + 2 * A * i / N, -A + 2 * A * (i + 1) / N
        x0, y0, x1, y1 = R * math.sin(f0), cy + R * math.cos(f0), R * math.sin(f1), cy + R * math.cos(f1)
        o = box(f'arch{z}_{i}', math.hypot(x1 - x0, y1 - y0), 0.14, 0.34, (x0 + x1) / 2, z, (y0 + y1) / 2 - 0.17, 'steel')
        o.rotation_euler = (0, -math.atan2(y1 - y0, x1 - x0), 0)
    z += BAY
os.makedirs(os.path.dirname(OUT), exist_ok=True)
bpy.ops.export_scene.gltf(filepath=OUT, export_format='GLB', export_yup=True)
print('blockout ->', os.path.relpath(OUT))
