"""
Riggt "KV-2 heavy tank 1940" (Yury Misiyuk / Tim0, sketchfab.com/Tim0, CC BY 4.0) fuer PanzerSim.
Original: Sketchfab-Export in Millimetern, vorne = -X, Teile sauber benannt (KV-2_body, KV-2_turret, KV-2_mask,
KV-2_gun_01, KV-2_wheel_l_..., KV-2_suspension_l_top_..., KV-2_track_l/r), 4 Materialien mit PBR-Texturen (2K).
  - Kette (KV-2_track_l/r) entfaellt: das Spiel baut eine Gliederkette
  - Raeder (Material KV-2_track): je Seite Antriebsrad hinten ("back"), 6 Laufrollen, Leitrad vorne ("drive")
    -> radL0..7 / radR0..7 (0 = hinten); Stuetzrollen (KV-2_suspension_*_top_0x) -> rollL1..3 / rollR1..3
  - Turm (KV-2_turret + Luken + Kasten), Kanone = Rohr (KV-2_gun_01) + Blende (KV-2_mask)
  - Bug-MG (KV-2_gun_02) bleibt an der Wanne
  - Texturen auf 1024 verkleinert
Konvention wie die anderen Rigs: vorne = -Y, oben = Z, Boden bei z = 0.
Aufruf: blender -b -P rig_kv2.py -- <kv-2_heavy_tank_1940.glb> <out.glb> [vorschau-ordner]
"""
import bpy, sys, os, math
from mathutils import Vector, Matrix
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import tiger_common as tc

args = sys.argv[sys.argv.index("--") + 1:]
src, out = args[0], args[1]
preview = args[2] if len(args) > 2 else None

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=src)
M = Matrix.Rotation(math.radians(90), 4, "Z") @ Matrix.Scale(0.001, 4)   # mm -> m, vorne -X -> -Y

# Drehpunkte des Autors (Knoten ohne Mesh): Turm und Blende
def pivot(name):
    o = bpy.data.objects.get(name)
    return (M @ o.matrix_world.translation) if o else None
turret_piv = pivot("KV-2_turret"); mask_piv = pivot("KV-2_mask")

parts = {}
for o in list(bpy.data.objects):
    if o.type != "MESH": continue
    o.data.transform(M @ o.matrix_world)
    key = o.name.replace("_KV-2_track_0", "").replace("_KV-2_body_0", "").replace("_KV-2_turret_0", "").replace("_KV-2_gun_mask_0", "")
    parts[key] = o
for o in list(bpy.data.objects):
    if o.type != "MESH": bpy.data.objects.remove(o)
    else: o.parent = None; o.matrix_world = Matrix.Identity(4)
for k in list(parts):
    if k.startswith("KV-2_track"): bpy.data.objects.remove(parts.pop(k))

# Boden auf z = 0 (unterste Kante der Laufrollen = Kettenauflage minus Kettenstaerke)
zmin = min(min(v.co.z for v in o.data.vertices) for o in parts.values())
for o in parts.values(): o.data.transform(Matrix.Translation(Vector((0, 0, -zmin))))
shift = Vector((0, 0, -zmin))
if turret_piv: turret_piv += shift
if mask_piv: mask_piv += shift

def bbox(o):
    xs = [v.co for v in o.data.vertices]
    return Vector((min(p.x for p in xs), min(p.y for p in xs), min(p.z for p in xs))), Vector((max(p.x for p in xs), max(p.y for p in xs), max(p.z for p in xs)))

def join(names, new):
    objs = [parts[n] for n in names if n in parts]
    tc.select_only(objs, objs[0]); bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active; o.name = new; o.data.name = new
    for n in names: parts.pop(n, None)
    return o

# ---- Raeder: nach y sortiert (hinten = +y nach der Drehung? vorne = -Y, also hinten = groesstes y) ----
objs = {}
for side, sn in (("l", "L"), ("r", "R")):
    wheels = [k for k in parts if k.startswith(f"KV-2_wheel_{side}_") and "_top_" not in k]   # _top_ = Lauffläche der Stuetzrolle
    wheels.sort(key=lambda k: -(bbox(parts[k])[0].y + bbox(parts[k])[1].y))   # 0 = hinten
    for i, k in enumerate(wheels):
        o = parts.pop(k); o.name = f"rad{sn}{i}"
        mn, mx = bbox(o); c = (mn + mx) / 2
        o.data.transform(Matrix.Translation(-c)); o.location = c
        objs[o.name] = o
        print(f"KV2 rad{sn}{i}: {k} y {c.y:.3f} z {c.z:.3f} r {(mx.z - mn.z) / 2:.3f}")
    rollers = sorted([k for k in parts if k.startswith(f"KV-2_wheel_{side}_top")], key=lambda k: -(bbox(parts[k])[0].y + bbox(parts[k])[1].y))
    for i, k in enumerate(rollers):
        # Stuetzrolle = Laufflaeche + Nabe (KV-2_suspension_<s>_top_0x, gleiche Nummer)
        hub = k.replace("KV-2_wheel_", "KV-2_suspension_")
        if hub in parts:
            tc.select_only([parts[k], parts[hub]], parts[k]); bpy.ops.object.join(); parts.pop(hub)
        o = parts.pop(k); o.name = f"roll{sn}{i + 1}"
        mn, mx = bbox(o); c = (mn + mx) / 2
        o.data.transform(Matrix.Translation(-c)); o.location = c
        objs[o.name] = o
        print(f"KV2 roll{sn}{i + 1}: y {c.y:.3f} z {c.z:.3f} r {(mx.z - mn.z) / 2:.3f}")

cannon = join(["KV-2_gun_01", "KV-2_mask"], "cannon")
turret = join([k for k in list(parts) if k.startswith("KV-2_turret")], "turret")   # Luken und Kasten sitzen auf der Wanne
hull = join(list(parts), "Wanne")
objs.update({"cannon": cannon, "turret": turret, "Wanne": hull})

tmn, tmx = bbox(turret); cmn, cmx = bbox(cannon); hmn, hmx = bbox(hull)
TPIV = Vector((turret_piv.x, turret_piv.y, tmn.z)) if turret_piv else Vector(((tmn.x + tmx.x) / 2, (tmn.y + tmx.y) / 2, tmn.z))
GPIV = mask_piv if mask_piv else Vector(((cmn.x + cmx.x) / 2, cmx.y - 0.2, (cmn.z + cmx.z) / 2))
print(f"KV2 Wanne x {hmn.x:.2f}..{hmx.x:.2f} y {hmn.y:.2f}..{hmx.y:.2f} z {hmn.z:.2f}..{hmx.z:.2f}")
print(f"KV2 Turm {tuple(round(v, 3) for v in TPIV)} bbox y {tmn.y:.2f}..{tmx.y:.2f} z {tmn.z:.2f}..{tmx.z:.2f}; Kanone {tuple(round(v, 3) for v in GPIV)} Muendung y {cmn.y:.2f}")

if preview:
    os.makedirs(preview, exist_ok=True)
    for nm, o in objs.items():
        c = (0.9, 0.2, 0.1, 1) if nm == "turret" else (1, 0.9, 0.1, 1) if nm == "cannon" else (0.4, 0.4, 0.4, 1) if nm == "Wanne" else (0.9, 0.3, 0.9, 1) if nm.startswith("roll") else ((0.1, 0.5, 1, 1) if int(nm[4:]) % 2 == 0 else (0.1, 0.9, 0.4, 1))
        mat = bpy.data.materials.new("v" + nm); mat.diffuse_color = c; o.data.materials.clear(); o.data.materials.append(mat)
    sc = bpy.context.scene; sc.render.engine = "BLENDER_WORKBENCH"; sc.display.shading.color_type = "MATERIAL"
    sc.render.resolution_x = 1400; sc.render.resolution_y = 800
    cd = bpy.data.cameras.new("c"); cam = bpy.data.objects.new("c", cd); sc.collection.objects.link(cam); sc.camera = cam
    for name, pos in (("seite", Vector((-14, 0, 1.5))), ("schraeg", Vector((-8, -8, 5))), ("oben", Vector((0, 0, 15)))):
        cam.location = pos; d = Vector((0, 0, 1.5)) - pos
        cam.rotation_euler = d.to_track_quat("-Z", "Y").to_euler() if name != "oben" else (0, 0, 0)
        cd.type = "PERSP" if name == "schraeg" else "ORTHO"; cd.ortho_scale = 9; cd.lens = 45
        sc.render.filepath = os.path.join(preview, f"KV2_{name}.png"); bpy.ops.render.render(write_still=True)
    sys.exit(0)

for img in bpy.data.images:
    if img.size[0] > 1024: img.scale(1024, 1024 * img.size[1] // img.size[0])
turret.data.transform(Matrix.Translation(-TPIV)); turret.location = TPIV
cannon.data.transform(Matrix.Translation(-GPIV)); cannon.location = GPIV
bpy.context.view_layer.update()
cannon.parent = turret; cannon.matrix_parent_inverse = turret.matrix_world.inverted()
root = bpy.data.objects.new("KV2", None); bpy.context.scene.collection.objects.link(root)
for o in objs.values():
    if o.parent is None: mw = o.matrix_world.copy(); o.parent = root; o.matrix_world = mw
bpy.context.view_layer.update()
tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in objs.values())
print(f"KV2 Dreiecke {tris}")
tc.select_only([root] + list(objs.values()))
bpy.ops.export_scene.gltf(filepath=out, export_format="GLB", export_yup=True, use_selection=True, export_image_format="JPEG", export_jpeg_quality=88)
print("KV2 exportiert", out, os.path.getsize(out) // 1024, "KB")
