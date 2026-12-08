"""
Riggt "Cromwell Light British Tank" (4MK1LL1CK, sketchfab.com/4MK1LL1CK, CC BY 4.0) fuer PanzerSim.
Original: vorne = -Y, aber ~1,7-fach zu gross (Wanne 10,7 Einheiten statt 6,35 m) und seitlich versetzt; Teile als
"Object_N" unter benannten Knoten (MainBody, TurretBody, CannonBarrel, Cylinder.00x = Laufrollen, Cube = Ketten ...).
  - auf echte Groesse (Wannenlaenge 6,35 m) skaliert, Mitte auf x = 0, Boden auf z = 0
  - Ketten (Cube, Cube.001) entfallen: das Spiel baut eine Gliederkette
  - 5 Laufrollen je Seite -> radL1..5 / radR1..5; Antriebsrad hinten (radL0) und Leitrad vorne (radL6) gibt es im Modell
    nicht als Teil (stecken in der Kette): leere Drehpunkte an den Kettenenden, Lage aus dem Kettennetz gemessen
  - Turm: TurretBody + Luken + Antenne + Koax-MG + Winkelspiegel auf dem Dach; Kanone = CannonBarrel
  - Texturen auf 2048 verkleinert
Konvention wie die anderen Rigs: vorne = -Y, oben = Z, Boden bei z = 0.
Aufruf: blender -b -P rig_cromwell.py -- <cromwell_light_british_tank.glb> <out.glb> [vorschau-ordner]
"""
import bpy, sys, os, math
from mathutils import Vector, Matrix
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import tiger_common as tc

args = sys.argv[sys.argv.index("--") + 1:]
src, out = args[0], args[1]
preview = args[2] if len(args) > 2 else None
HULL_LEN = 6.35

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=src)

# Teile nach dem Namen ihres Elternknotens ("TurretBody_23" -> "TurretBody")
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

body = [o for k, o in parts if k == "MainBody"]
bmn, bmx = bbox_pts([v.co for o in body for v in o.data.vertices])
s = HULL_LEN / (bmx.y - bmn.y)
cx = (bmn.x + bmx.x) / 2
tracks = [o for k, o in parts if k in ("Cube", "Cube.001")]
tmn_, tmx_ = bbox_pts([v.co for o in tracks for v in o.data.vertices])
M = Matrix.Scale(s, 4) @ Matrix.Translation(Vector((-cx, 0, -tmn_.z)))
for k, o in parts: o.data.transform(M)
print(f"CROM Massstab {s:.4f}, Mitte x {cx:.3f}, Boden z {tmn_.z:.3f}")

# Kettenenden messen (vor dem Loeschen): Punkte im hintersten/vordersten halben Meter je Seite
ends = {}
for o in tracks:
    pts = [v.co.copy() for v in o.data.vertices]
    mn, mx = bbox_pts(pts)
    side = "L" if (mn.x + mx.x) / 2 < 0 else "R"
    for which, sel in (("hinten", [p for p in pts if p.y > mx.y - 0.5]), ("vorne", [p for p in pts if p.y < mn.y + 0.5])):
        a, b = bbox_pts(sel)
        r = (b.z - a.z) / 2 - 0.06                                # minus Kettenstaerke
        yc = (mx.y - r - 0.06) if which == "hinten" else (mn.y + r + 0.06)
        ends[(side, which)] = (Vector(((a.x + b.x) / 2, yc, (a.z + b.z) / 2)), r)
    print(f"CROM Kette {side}: y {mn.y:.2f}..{mx.y:.2f} z {mn.z:.2f}..{mx.z:.2f}; hinten {ends[(side, 'hinten')][0][:]} r {ends[(side, 'hinten')][1]:.3f}; vorne {ends[(side, 'vorne')][0][:]} r {ends[(side, 'vorne')][1]:.3f}")
for o in tracks: bpy.data.objects.remove(o)
parts = [(k, o) for k, o in parts if k not in ("Cube", "Cube.001")]

TURRET_KEYS = ("TurretBody", "TurretMainHatch", "SecondaryTurretHatch", "shellrelease", "RadioAntenna", "TurretMG", "driverviewport.001", "driverviewport.002", "Light.001")
objs = {}
wheels = {"L": [], "R": []}
turret_parts, gun_parts, hull_parts = [], [], []
for k, o in parts:
    mn, mx = bbox(o); c = (mn + mx) / 2
    if k.startswith("Cylinder") and (mx.z - mn.z) > 0.5:          # grosse Zylinder = Laufrollen
        wheels["L" if c.x < 0 else "R"].append(o)
    elif k == "CannonBarrel": gun_parts.append(o)
    elif k in TURRET_KEYS: turret_parts.append(o)
    else: hull_parts.append(o)

def join(lst, name):
    tc.select_only(lst, lst[0]); bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active; o.name = name; o.data.name = name
    return o

for sn in "LR":
    ws = sorted(wheels[sn], key=lambda o: -(bbox(o)[0].y + bbox(o)[1].y))   # hinten zuerst
    for i, o in enumerate(ws):
        mn, mx = bbox(o); c = (mn + mx) / 2
        o.data.transform(Matrix.Translation(-c)); o.location = c
        o.name = f"rad{sn}{i + 1}"; objs[o.name] = o
        print(f"CROM rad{sn}{i + 1}: y {c.y:.3f} z {c.z:.3f} r {(mx.z - mn.z) / 2:.3f} x {c.x:.3f}")
    n = len(ws)
    for idx, which in ((0, "hinten"), (n + 1, "vorne")):
        p, r = ends[(sn, which)]
        e = bpy.data.objects.new(f"rad{sn}{idx}", None); bpy.context.scene.collection.objects.link(e); e.location = p
        objs[e.name] = e
        print(f"CROM rad{sn}{idx} ({which}, leer): {tuple(round(v, 3) for v in p)} r {r:.3f}")

turret = join(turret_parts, "turret"); cannon = join(gun_parts, "cannon"); hull = join(hull_parts, "Wanne")
objs.update({"turret": turret, "cannon": cannon, "Wanne": hull})
tb = [o for o in [turret]]
tmn, tmx = bbox(turret); cmn, cmx = bbox(cannon); hmn, hmx = bbox(hull)
TPIV = Vector(((tmn.x + tmx.x) / 2, (tmn.y + tmx.y) / 2, tmn.z))
GPIV = Vector(((cmn.x + cmx.x) / 2, cmx.y - 0.12, (cmn.z + cmx.z) / 2))
print(f"CROM Wanne x {hmn.x:.2f}..{hmx.x:.2f} y {hmn.y:.2f}..{hmx.y:.2f} z {hmn.z:.2f}..{hmx.z:.2f}")
print(f"CROM Turm {tuple(round(v, 3) for v in TPIV)} bbox y {tmn.y:.2f}..{tmx.y:.2f} z {tmn.z:.2f}..{tmx.z:.2f}; Kanone {tuple(round(v, 3) for v in GPIV)} Muendung y {cmn.y:.2f}")

if preview:
    os.makedirs(preview, exist_ok=True)
    for nm, o in objs.items():
        if o.type != "MESH": continue
        c = (0.9, 0.2, 0.1, 1) if nm == "turret" else (1, 0.9, 0.1, 1) if nm == "cannon" else (0.4, 0.4, 0.4, 1) if nm == "Wanne" else ((0.1, 0.5, 1, 1) if int(nm[4:]) % 2 == 0 else (0.1, 0.9, 0.4, 1))
        mat = bpy.data.materials.new("v" + nm); mat.diffuse_color = c; o.data.materials.clear(); o.data.materials.append(mat)
    # leere Raeder als Kugeln zeigen
    for nm, o in objs.items():
        if o.type == "EMPTY":
            bpy.ops.mesh.primitive_uv_sphere_add(radius=0.3, location=o.location)
            sp = bpy.context.active_object; m = bpy.data.materials.new("e"); m.diffuse_color = (0.9, 0.3, 0.9, 1); sp.data.materials.append(m)
    sc = bpy.context.scene; sc.render.engine = "BLENDER_WORKBENCH"; sc.display.shading.color_type = "MATERIAL"
    sc.render.resolution_x = 1400; sc.render.resolution_y = 800
    cd = bpy.data.cameras.new("c"); cam = bpy.data.objects.new("c", cd); sc.collection.objects.link(cam); sc.camera = cam
    for name, pos in (("seite", Vector((-14, 0, 1.2))), ("schraeg", Vector((-8, -8, 5)))):
        cam.location = pos; d = Vector((0, 0, 1.2)) - pos
        cam.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
        cd.type = "PERSP" if name == "schraeg" else "ORTHO"; cd.ortho_scale = 8; cd.lens = 45
        sc.render.filepath = os.path.join(preview, f"Cromwell_{name}.png"); bpy.ops.render.render(write_still=True)
    sys.exit(0)

# Das Original hat nur Normal-Maps (Grundfarbe weiss): britisches Oliv (SCC 15) als Grundfarbe, Rohr etwas dunkler
for mat in bpy.data.materials:
    if not mat.use_nodes: continue
    for nd in mat.node_tree.nodes:
        if nd.type == "BSDF_PRINCIPLED" and not nd.inputs["Base Color"].is_linked:
            nd.inputs["Base Color"].default_value = (0.055, 0.060, 0.032, 1) if mat.name == "maingun" else (0.085, 0.090, 0.048, 1)
            nd.inputs["Roughness"].default_value = 0.75
            if "Coat Weight" in nd.inputs: nd.inputs["Coat Weight"].default_value = 0.0
for img in bpy.data.images:
    if img.size[0] > 2048: img.scale(2048, 2048 * img.size[1] // img.size[0])
turret.data.transform(Matrix.Translation(-TPIV)); turret.location = TPIV
cannon.data.transform(Matrix.Translation(-GPIV)); cannon.location = GPIV
bpy.context.view_layer.update()
cannon.parent = turret; cannon.matrix_parent_inverse = turret.matrix_world.inverted()
root = bpy.data.objects.new("Cromwell", None); bpy.context.scene.collection.objects.link(root)
for o in objs.values():
    if o.parent is None: mw = o.matrix_world.copy(); o.parent = root; o.matrix_world = mw
bpy.context.view_layer.update()
tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in objs.values() if o.type == "MESH")
print(f"CROM Dreiecke {tris}")
tc.select_only([root] + list(objs.values()))
bpy.ops.export_scene.gltf(filepath=out, export_format="GLB", export_yup=True, use_selection=True, export_image_format="JPEG", export_jpeg_quality=88)
print("CROM exportiert", out, os.path.getsize(out) // 1024, "KB")
