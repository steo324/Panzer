"""
Riggt "M10 GMC Wolverine + Inside" (Sankocho_DePoligonos, sketchfab.com/sankocho, CC BY 4.0) fuer PanzerSim.
Original: Echtmass, vorne = -Y, oben = Z, Kettenunterkante bei z = 0,02; jedes Teil ein benannter Knoten, mit komplettem Innenraum.
  - Innenraum (Motor, Kuehler, Getriebe, Sitze, Hebel, Munition in der Wanne ...) entfaellt - es bleibt nur, was man von aussen
    und von oben in den offenen Turm sieht (Liste unten; alles andere wird verworfen und im Log genannt)
  - Ketten entfallen (das Spiel baut eine Gliederkette)
  - radL0 = Leitrad hinten, radL1..6 = Laufrollen (VVSS, hinten zuerst), radL7 = Antriebsrad vorne (mit Zahnkranz); rollL1..3 = Stuetzrollen
  - auf 90 % verkleinert (Modell war ~10 % zu gross), Boden auf z = 0
  - Kanone (Rohr, Wiege, Ruecklauf, Blende) dreht um die Schildzapfen; Turm = offener Turm mit Gegengewicht, Optik, Granatenhaltern
  - Texturen auf 2048 verkleinert
Aufruf: blender -b -P rig_m10.py -- <m10.glb> <out.glb> [vorschau-ordner]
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
    key = o.parent.name if o.parent else o.name
    key = re.sub(r"_\d+$", "", key)
    o.data.transform(o.matrix_world)
    parts.append((key, o))
for o in list(bpy.data.objects):
    if o.type != "MESH": bpy.data.objects.remove(o)
    else: o.parent = None; o.matrix_world = Matrix.Identity(4)

def bbox_pts(pts):
    return Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts))), Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
def bbox(o): return bbox_pts([v.co for v in o.data.vertices])

tr = [o for k, o in parts if k.startswith("Track.")]
tmn_, _ = bbox_pts([v.co for o in tr for v in o.data.vertices])
S = 0.9   # Modell ist ~10 % zu gross (Breite 3,43 statt 3,05 m, Wanne 6,55 statt 5,97 m)
for k, o in parts: o.data.transform(Matrix.Scale(S, 4) @ Matrix.Translation(Vector((0, 0, -tmn_.z))))

CANNON = ("76 mm M7 gun", "76 MM rail", "Chamber", "breach", "Recoil Spring", "Recoil gun conection", "Gun conection", "Gun shield",
          "Side shield", "Gun bar", "Trigger", "Sharp Mantlet", "Elevation arm", "Elevation spring", "Elevation bar holder")
TURRET = ("Diamond turret", "Counter weight", "Gun AXis", "Inside ring", "Ammo turret holders", "Short iner box", "Periscope",
          "Periscope Sight", "Persicope arm", "Joint periscope", "Sight wall holder", "Sight", "Rotation handle", "Seats")
TURRET_PREFIX_EXTRA = ("Hull chain.019", "Hull chain.021", "Hull chain.022", "Big hex pin.001", "Big hex pin.003")
HULL = ("Sharp hull", "Hull", "Hull hatch", "Hull hatch shield", "CoDriver View", "Driver View", "Extra persicope", "Lamp", "Lamp shield",
        "Back Light", "Hull chain", "Hull hock", "Back carrie hock", "Engine bay panel", "Engine bay panel + hock", "Engine hatch",
        "Tool holder", "Axe", "Shovel", "Hammer exagonal", "Crank tool", "Long bar", "Track nest", "Big hex pin", "Outside ring",
        "Rotation gear", "Sus Arm", "Sus Holder", "Radial Spring", "Back wheel arm", "Diferencial", "Firewall", "Radio antena")

def base(k): return re.sub(r"\.\d+$", "", k)

objs = {}
road = {"L": [], "R": []}; idler = {}; sprocket = {"L": [], "R": []}; rollers = {"L": [], "R": []}
turret_parts, gun_parts, hull_parts, dropped = [], [], [], []
for k, o in parts:
    mn, mx = bbox(o); c = (mn + mx) / 2; sn = "L" if c.x < 0 else "R"
    b = base(k)
    if b == "Track": bpy.data.objects.remove(o)
    elif b == "Wheel L": road[sn].append(o)
    elif b == "Back wheel": idler[sn] = o
    elif b in ("SproketR", "Dent wheel"): sprocket[sn].append(o)
    elif b == "Suport L": rollers[sn].append(o)
    elif b in CANNON: gun_parts.append(o)
    elif k in TURRET_PREFIX_EXTRA or b in TURRET: turret_parts.append(o)
    elif b in HULL: hull_parts.append(o)
    else: dropped.append(k); bpy.data.objects.remove(o)
print("M10 verworfen:", ", ".join(sorted(set(dropped))))
def tris_of(o): return sum(len(p.vertices) - 2 for p in o.data.polygons)
kept = turret_parts + gun_parts + hull_parts + [o for d in (road, sprocket, rollers) for l in d.values() for o in l] + list(idler.values())
print("M10 schwer:", "; ".join(f"{n} {t}" for t, n in sorted(((tris_of(o), o.name) for o in kept), reverse=True)[:30]))
# Kleinteile (Federn, Handraeder, Optik, Antenne ...) sind sehr fein modelliert: auf ~35 % ausduennen. Panzerschalen bleiben unveraendert.
SHELLS = ("Sharp hull", "Diamond turret", "Sharp Mantlet", "Counter weight", "76 mm M7 gun", "Firewall")
before = sum(tris_of(o) for o in kept)
for o in kept:
    if tris_of(o) > 400 and not any(o.name.startswith(s) for s in SHELLS):
        m = o.modifiers.new("dec", "DECIMATE"); m.ratio = 0.35
        tc.select_only([o], o); bpy.ops.object.modifier_apply(modifier="dec")
print(f"M10 ausgeduennt: {before} -> {sum(tris_of(o) for o in kept)} Dreiecke")

def join(lst, name):
    tc.select_only(lst, lst[0]); bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active; o.name = name; o.data.name = name
    return o

def wheel(o, name):
    mn, mx = bbox(o); c = (mn + mx) / 2
    o.data.transform(Matrix.Translation(-c)); o.location = c
    o.name = name; objs[name] = o
    print(f"M10 {name}: x {c.x:.3f} y {c.y:.3f} z {c.z:.3f} r {(mx.z - mn.z) / 2:.3f}")

for sn in "LR":
    ws = sorted(road[sn], key=lambda o: -(bbox(o)[0].y + bbox(o)[1].y))   # hinten zuerst
    wheel(idler[sn], f"rad{sn}0")
    for i, o in enumerate(ws): wheel(o, f"rad{sn}{i + 1}")
    wheel(join(sprocket[sn], "spr"), f"rad{sn}{len(ws) + 1}")
    rs = sorted(rollers[sn], key=lambda o: -(bbox(o)[0].y + bbox(o)[1].y))
    for i, o in enumerate(rs): wheel(o, f"roll{sn}{i + 1}")

turret = join(turret_parts, "turret"); cannon = join(gun_parts, "cannon"); hull = join(hull_parts, "Wanne")
objs.update({"turret": turret, "cannon": cannon, "Wanne": hull})
tmn, tmx = bbox(turret); hmn, hmx = bbox(hull)
# Turmdrehpunkt: Mitte des Turmrings (Outside ring: x -1,10..1,14, y -1,05..1,19), Unterkante Turm
TPIV = Vector((0.02 * S, 0.07 * S, tmn.z))
GPIV = Vector((0.025 * S, -1.04 * S, (2.365 - tmn_.z) * S))      # Schildzapfen ("Gun AXis"), Hoehe der Rohrachse
gun = [v.co for v in cannon.data.vertices]; gmn, gmx = bbox_pts(gun)
print(f"M10 Wanne x {hmn.x:.2f}..{hmx.x:.2f} y {hmn.y:.2f}..{hmx.y:.2f} z {hmn.z:.2f}..{hmx.z:.2f}")
print(f"M10 Turm {tuple(round(v, 3) for v in TPIV)} bbox y {tmn.y:.2f}..{tmx.y:.2f} z {tmn.z:.2f}..{tmx.z:.2f}; Kanone {tuple(round(v, 3) for v in GPIV)} Muendung y {gmn.y:.2f}")

if preview:
    os.makedirs(preview, exist_ok=True)
    for nm, o in objs.items():
        c = (0.9, 0.2, 0.1, 1) if nm == "turret" else (1, 0.9, 0.1, 1) if nm == "cannon" else (0.4, 0.4, 0.4, 1) if nm == "Wanne" else \
            (0.9, 0.3, 0.9, 1) if nm.startswith("roll") or nm[4:] in ("0", "7") else ((0.1, 0.5, 1, 1) if int(nm[4:]) % 2 == 0 else (0.1, 0.9, 0.4, 1))
        mat = bpy.data.materials.new("v" + nm); mat.diffuse_color = c; o.data.materials.clear(); o.data.materials.append(mat)
    sc = bpy.context.scene; sc.render.engine = "BLENDER_WORKBENCH"; sc.display.shading.color_type = "MATERIAL"
    sc.render.resolution_x = 1400; sc.render.resolution_y = 800
    cd = bpy.data.cameras.new("c"); cam = bpy.data.objects.new("c", cd); sc.collection.objects.link(cam); sc.camera = cam
    for name, pos in (("seite", Vector((-14, 0, 1.2))), ("schraeg", Vector((-8, -8, 5)))):
        cam.location = pos; d = Vector((0, 0, 1.2)) - pos
        cam.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
        cd.type = "PERSP" if name == "schraeg" else "ORTHO"; cd.ortho_scale = 8.5; cd.lens = 45
        sc.render.filepath = os.path.join(preview, f"M10_{name}.png"); bpy.ops.render.render(write_still=True)
    sys.exit(0)

for img in bpy.data.images:
    if img.size[0] > 2048: img.scale(2048, 2048 * img.size[1] // img.size[0])
turret.data.transform(Matrix.Translation(-TPIV)); turret.location = TPIV
cannon.data.transform(Matrix.Translation(-GPIV)); cannon.location = GPIV
bpy.context.view_layer.update()
cannon.parent = turret; cannon.matrix_parent_inverse = turret.matrix_world.inverted()
root = bpy.data.objects.new("M10", None); bpy.context.scene.collection.objects.link(root)
for o in objs.values():
    if o.parent is None: mw = o.matrix_world.copy(); o.parent = root; o.matrix_world = mw
bpy.context.view_layer.update()
tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in objs.values() if o.type == "MESH")
print(f"M10 Dreiecke {tris}")
tc.select_only([root] + list(objs.values()))
bpy.ops.export_scene.gltf(filepath=out, export_format="GLB", export_yup=True, use_selection=True, export_image_format="JPEG", export_jpeg_quality=88)
print("M10 exportiert", out, os.path.getsize(out) // 1024, "KB")
