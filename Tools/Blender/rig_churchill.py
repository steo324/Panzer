"""
Riggt "low-poly Churchill Mk. VII" (D_U, sketchfab.com/DU1701, CC BY 4.0) fuer PanzerSim.
Original: Echtmass, vorne = -X, oben = Z, Kettenunterkante bei z = -1,25. Teile als "Object_N" unter Knoten mit Nummern:
  1_5 = Turm, 1.1-1.4 = Turmluken, 2_3 = Kanone, 3_13 = Wanne, 3.x = Fahrerluken, 4_38/4.014 = Ketten,
  4.N = Drehgestell-Halter, 4.N-N(.001) = Laufrollen (11 je Seite), 4.12/4.016 = Antriebsrad hinten, 4.13/4.015 = Leitrad vorne,
  engine = Motor im Inneren, 57x441/shell/case = lose Granaten neben dem Turm.
  - um +90 Grad um Z gedreht (vorne = -Y), Boden auf z = 0
  - Ketten entfallen (das Spiel baut eine Gliederkette), Motor und lose Granaten entfallen
  - radL0 = Antriebsrad hinten, radL1..11 = Laufrollen (hinten zuerst), radL12 = Leitrad vorne
  - Texturen auf 2048 verkleinert
Aufruf: blender -b -P rig_churchill.py -- <churchill.glb> <out.glb> [vorschau-ordner]
"""
import bpy, sys, os, re
from mathutils import Vector, Matrix
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import tiger_common as tc

args = sys.argv[sys.argv.index("--") + 1:]
src, out = args[0], args[1]
preview = args[2] if len(args) > 2 else None

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=src)

parts = []
for o in list(bpy.data.objects):
    if o.type != "MESH": continue
    key = o.parent.name.rsplit("_", 1)[0] if o.parent else o.name
    o.data.transform(o.matrix_world)
    parts.append((key, o))
for o in list(bpy.data.objects):
    if o.type != "MESH": bpy.data.objects.remove(o)
    else: o.parent = None; o.matrix_world = Matrix.Identity(4)

def bbox_pts(pts):
    return Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts))), Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
def bbox(o): return bbox_pts([v.co for v in o.data.vertices])

TRACKS = ("4", "4.014")
tr = [o for k, o in parts if k in TRACKS]
tmn_, _ = bbox_pts([v.co for o in tr for v in o.data.vertices])
M = Matrix.Translation(Vector((0, 0, -tmn_.z))) @ Matrix.Rotation(1.5707963, 4, "Z")
for k, o in parts: o.data.transform(M)

DROP = TRACKS + ("engine", "57x441", "shell", "case")
for k, o in parts:
    if k in DROP: bpy.data.objects.remove(o)
parts = [(k, o) for k, o in parts if k not in DROP]

objs = {}
road = {"L": [], "R": []}; ends = {"L": [], "R": []}
turret_parts, gun_parts, hull_parts = [], [], []
for k, o in parts:
    mn, mx = bbox(o); c = (mn + mx) / 2
    if re.fullmatch(r"4\.\d+-\d+(\.001)?", k): road["L" if c.x < 0 else "R"].append(o)
    elif k in ("4.12", "4.13", "4.015", "4.016"): ends["L" if c.x < 0 else "R"].append(o)
    elif k == "2": gun_parts.append(o)
    elif k == "1" or re.fullmatch(r"1\.\d", k): turret_parts.append(o)
    else: hull_parts.append(o)

def join(lst, name):
    tc.select_only(lst, lst[0]); bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active; o.name = name; o.data.name = name
    return o

def wheel(o, name, centre=None):
    mn, mx = bbox(o)
    c = centre if centre is not None else (mn + mx) / 2
    o.data.transform(Matrix.Translation(-c)); o.location = c
    o.name = name; objs[name] = o
    print(f"CHUR {name}: x {c.x:.3f} y {c.y:.3f} z {c.z:.3f} r {(mx.z - mn.z) / 2:.3f}")

for sn in "LR":
    ws = sorted(road[sn], key=lambda o: -(bbox(o)[0].y + bbox(o)[1].y))   # hinten zuerst
    for i, o in enumerate(ws): wheel(o, f"rad{sn}{i + 1}")
    es = sorted(ends[sn], key=lambda o: -(bbox(o)[0].y + bbox(o)[1].y))   # Antriebsrad (hinten), Leitrad (vorne)
    for idx, o in ((0, es[0]), (len(ws) + 1, es[1])):
        mn, mx = bbox(o)
        # Rad-Mitte aus y/z, x aus dem aeusseren Teil (bbox reicht wegen der Achse bis zur Wannenmitte)
        outer = [v.co for v in o.data.vertices if abs(v.co.x) > 0.6]
        omn, omx = bbox_pts(outer)
        wheel(o, f"rad{sn}{idx}", Vector(((omn.x + omx.x) / 2, (mn.y + mx.y) / 2, (mn.z + mx.z) / 2)))

turret = join(turret_parts, "turret"); cannon = join(gun_parts, "cannon"); hull = join(hull_parts, "Wanne")
objs.update({"turret": turret, "cannon": cannon, "Wanne": hull})
tmn, tmx = bbox(turret); cmn, cmx = bbox(cannon); hmn, hmx = bbox(hull)
# Turmdrehpunkt: unter der Mitte der Turmluken (der Turm-Umriss reicht hinten ueber den Staukasten)
TPIV = Vector(((tmn.x + tmx.x) / 2, 0.33, tmn.z))
GPIV = Vector(((cmn.x + cmx.x) / 2, -0.80, (cmn.z + cmx.z) / 2))   # Schildzapfen 20 cm hinter der Turmfront (y = -1,0)
print(f"CHUR Wanne x {hmn.x:.2f}..{hmx.x:.2f} y {hmn.y:.2f}..{hmx.y:.2f} z {hmn.z:.2f}..{hmx.z:.2f}")
print(f"CHUR Turm {tuple(round(v, 3) for v in TPIV)} bbox y {tmn.y:.2f}..{tmx.y:.2f} z {tmn.z:.2f}..{tmx.z:.2f}; Kanone {tuple(round(v, 3) for v in GPIV)} Muendung y {cmn.y:.2f}")

if preview:
    os.makedirs(preview, exist_ok=True)
    for nm, o in objs.items():
        c = (0.9, 0.2, 0.1, 1) if nm == "turret" else (1, 0.9, 0.1, 1) if nm == "cannon" else (0.4, 0.4, 0.4, 1) if nm == "Wanne" else \
            (0.9, 0.3, 0.9, 1) if nm[4:] in ("0", "12") else ((0.1, 0.5, 1, 1) if int(nm[4:]) % 2 == 0 else (0.1, 0.9, 0.4, 1))
        mat = bpy.data.materials.new("v" + nm); mat.diffuse_color = c; o.data.materials.clear(); o.data.materials.append(mat)
    sc = bpy.context.scene; sc.render.engine = "BLENDER_WORKBENCH"; sc.display.shading.color_type = "MATERIAL"
    sc.render.resolution_x = 1400; sc.render.resolution_y = 800
    cd = bpy.data.cameras.new("c"); cam = bpy.data.objects.new("c", cd); sc.collection.objects.link(cam); sc.camera = cam
    for name, pos in (("seite", Vector((-14, 0, 1.2))), ("schraeg", Vector((-8, -8, 5)))):
        cam.location = pos; d = Vector((0, 0, 1.2)) - pos
        cam.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
        cd.type = "PERSP" if name == "schraeg" else "ORTHO"; cd.ortho_scale = 8.5; cd.lens = 45
        sc.render.filepath = os.path.join(preview, f"Churchill_{name}.png"); bpy.ops.render.render(write_still=True)
    sys.exit(0)

for img in bpy.data.images:
    if img.size[0] > 2048: img.scale(2048, 2048 * img.size[1] // img.size[0])
turret.data.transform(Matrix.Translation(-TPIV)); turret.location = TPIV
cannon.data.transform(Matrix.Translation(-GPIV)); cannon.location = GPIV
bpy.context.view_layer.update()
cannon.parent = turret; cannon.matrix_parent_inverse = turret.matrix_world.inverted()
root = bpy.data.objects.new("Churchill", None); bpy.context.scene.collection.objects.link(root)
for o in objs.values():
    if o.parent is None: mw = o.matrix_world.copy(); o.parent = root; o.matrix_world = mw
bpy.context.view_layer.update()
tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in objs.values() if o.type == "MESH")
print(f"CHUR Dreiecke {tris}")
tc.select_only([root] + list(objs.values()))
bpy.ops.export_scene.gltf(filepath=out, export_format="GLB", export_yup=True, use_selection=True, export_image_format="JPEG", export_jpeg_quality=88)
print("CHUR exportiert", out, os.path.getsize(out) // 1024, "KB")
