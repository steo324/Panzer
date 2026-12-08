using UnityEngine;

namespace PanzerSim
{
    /// <summary>
    /// Kamera hinter dem Panzer oder im Visier, plus Anzeige (HUD).
    /// Maus = zielen, Shift = Visier, Mausrad = Visier-Entfernung, R = automatische Entfernung,
    /// X = Roentgenblick (Platten ausblenden), Esc = Maus freigeben.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class TankCamera : MonoBehaviour
    {
        public TankController target;
        public float sensitivity = 2f;
        public float distance = 11f;

        float yaw, pitch = 5f;
        /// <summary>Blickrichtung setzen (Leistungstest: Bilder in andere Richtungen).</summary>
        public void SetView(float newYaw, float newPitch) { yaw = newYaw; pitch = newPitch; }
        bool sightMode;
        /// <summary>Leistungstest (-benchsight): im Zielfernrohr starten.</summary>
        public static bool BenchSight;
        /// <summary>Leistungstest (-benchthermal): Waermebild an.</summary>
        public static bool BenchThermal;
        /// <summary>Leistungstest (-bencharty): Kartenmodus an.</summary>
        public static bool BenchArty;
        /// <summary>Test (-benchcmd): Kommandantensicht mit Fernglas.</summary>
        public static bool BenchCmd;
        public static bool BenchArtyStrike;
        bool autoRange;                                     // nur Leistungstests; im Spiel stellt man die Entfernung selbst ein (Q/E) oder lasert (R)
        float laserTime = -10f, laserRange;                 // letzte Laser-Messung (nur Fahrzeuge mit Entfernungsmesser)
        TankController aimedTank;                           // Fahrzeug im Fadenkreuz (Feuerleitrechner misst seine Geschwindigkeit)
        float manualRange = 500f;
        Camera cam;
        float baseFov;
        float aimDistance;
        string aimedName;
        TankController lastTarget;
        int zoomLevel;                                      // Visier-Zoomstufe (nur wenn das echte Visier umschaltbar war)
        int ZoomCount => target.spec.sightZoomFov != null && target.spec.sightZoomFov.Length > 0 ? target.spec.sightZoomFov.Length : 1;
        float SightFov => ZoomCount > 1 ? target.spec.sightZoomFov[Mathf.Clamp(zoomLevel, 0, ZoomCount - 1)] : target.spec.sightFov;
        float SightMag => ZoomCount > 1 ? target.spec.sightZoomMag[Mathf.Clamp(zoomLevel, 0, ZoomCount - 1)] : target.spec.sightMag;

        void Start()
        {
            cam = GetComponent<Camera>();
            cam.farClipPlane = 100000f;   // 100 km: Panzer sind auf jeder Entfernung sichtbar
            baseFov = cam.fieldOfView;
            if (target != null) yaw = target.transform.eulerAngles.y;
        }

        void LateUpdate()
        {
            if (target == null) return;
            if (target != lastTarget) { lastTarget = target; yaw = target.transform.eulerAngles.y; pitch = 5f; sightMode = false; zoomLevel = 0; cmdMode = false; }
            if (BenchCmd && !cmdMode && Time.timeSinceLevelLoad > 3f) { cmdMode = true; cmdZoom = true; cmdYaw = yaw; cmdPitch = 0f; }
            // Artillerie: Kartenmodus (die Karte steuert dann die Kamera)
            // M: grosse Karte (Artillerie-Fahrzeuge koennen oben auf den Reiter "Artillerie" wechseln)
            if (Inp.Down(KeyCode.M)) TeamHud.ToggleMap(target, cam);
            if (target.spec.artillery && BenchArty && !ArtilleryMode.Active && Time.timeSinceLevelLoad > 3f) ArtilleryMode.Toggle(target, cam);
            if (ArtilleryMode.Active || TeamHud.MapOpen) return;   // Karte offen: Kamera und Zielen ruhen
            if (BenchSight && !sightMode) { sightMode = true; if (target.visual != null) target.visual.SetVisible(false); }

            // B = Kommandant: Kopf aus der Luke, freier Rundumblick, Mausrad = Fernglas 6x. Turm und Kanone bleiben stehen.
            if (Inp.Down(KeyCode.B))
            {
                cmdMode = !cmdMode;
                if (cmdMode)
                {
                    cmdYaw = yaw; cmdPitch = Mathf.Clamp(pitch - 5f, -30f, 40f); cmdZoom = false;
                    if (sightMode) { sightMode = false; if (target.visual != null) target.visual.SetVisible(TankController.ViewMode != 1); }
                }
            }
            if (Inp.Down(KeyCode.LeftShift))
            {
                cmdMode = false;
                sightMode = !sightMode;
                // Im Visier das eigene Modell ausblenden (sonst ragt die eigene Kanone ins Bild)
                if (target.visual != null) target.visual.SetVisible(!sightMode && TankController.ViewMode != 1);
            }
            // R = Laser-Entfernungsmesser: misst bis zum Punkt im Fadenkreuz und stellt das Visier darauf ein.
            // Fahrzeuge ohne Entfernungsmesser (alle Weltkriegspanzer): Entfernung schaetzen und mit Q/E einstellen.
            if (Inp.Down(KeyCode.R))
            {
                if (target.spec.hasRangefinder)
                {
                    laserRange = aimDistance; laserTime = Time.time; manualRange = Mathf.Clamp(aimDistance, 50f, 9999f);
                    // Feuerleitrechner: Geschwindigkeit des anvisierten Fahrzeugs messen -> Vorhalt (8 s gueltig, neu lasern zum Nachfuehren)
                    if (target.spec.fireControl)
                    {
                        var rb = aimedTank != null && !aimedTank.destroyed ? aimedTank.rb : null;
                        target.leadVelocity = rb != null ? rb.linearVelocity : Vector3.zero;
                        target.leadUntil = Time.time + 8f;
                    }
                }
                else RangeLog.AddLocal($"{target.spec.name}: kein Entfernungsmesser - Entfernung schaetzen und mit Q/E einstellen");
            }
            // Waermebild (nur Zielgeraete mit WBG, nur im Visier)
            bool canThermal = sightMode && target.spec.hasThermal;
            if (canThermal && Inp.Down(KeyCode.V)) ThermalVision.Set(!ThermalVision.Active);
            if (!canThermal && ThermalVision.Active) ThermalVision.Set(false);
            if (BenchThermal && canThermal && !ThermalVision.Active) ThermalVision.Set(true);
            if (Inp.Down(KeyCode.X)) SetViewMode((TankController.ViewMode + 1) % 3);
            // Mausrad = Zoom (Visier) bzw. Kameraabstand (Aussenansicht)
            float sc = Inp.Scroll;
            if (sc != 0f)
            {
                if (cmdMode) cmdZoom = sc > 0f;
                else if (sightMode) zoomLevel = Mathf.Clamp(zoomLevel + (sc > 0f ? 1 : -1), 0, ZoomCount - 1);
                else distance = Mathf.Clamp(distance - sc * 1.5f, 5f, 25f);
            }
            // Q / E = Visier-Entfernung einstellen
            if (Inp.Down(KeyCode.E)) manualRange = Mathf.Clamp(Mathf.Round(manualRange / 100f) * 100f + 100f, 100f, 4000f);
            if (Inp.Down(KeyCode.Q)) manualRange = Mathf.Clamp(Mathf.Round(manualRange / 100f) * 100f - 100f, 100f, 4000f);

            if (cmdMode)
            {
                // Kommandant: eigene Blickrichtung; Turm und Zielpunkt bleiben, wie sie sind
                if (Inp.Down(KeyCode.L) || BenchArtyStrike) { BenchArtyStrike = false; ArtyStrike.Request(target, cam); }
                if (Cursor.lockState == CursorLockMode.Locked)
                {
                    Vector2 d = Inp.MouseDelta * sensitivity * GameSettings.MouseSens * (cmdZoom ? CmdZoomFov / 60f : 1f);
                    if (GameSettings.InvertY) d.y = -d.y;
                    cmdYaw += d.x;
                    cmdPitch = Mathf.Clamp(cmdPitch - d.y, -35f, 60f);
                }
                transform.position = CommanderEye();
                transform.rotation = Quaternion.Euler(cmdPitch, cmdYaw, 0f);
                cam.fieldOfView = cmdZoom ? CmdZoomFov : GameSettings.Fov;
                Vector3 cshake = CameraShake.Sample(Time.deltaTime);
                if (cshake != Vector3.zero) transform.rotation *= Quaternion.Euler(cshake);
                return;
            }
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                Vector2 d = Inp.MouseDelta * sensitivity * GameSettings.MouseSens * (sightMode ? SightFov / 60f : 1f);
                if (GameSettings.InvertY) d.y = -d.y;
                yaw += d.x;
                pitch = Mathf.Clamp(pitch - d.y, -40f, 60f);
            }

            Quaternion aimRot = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 aimDir = aimRot * Vector3.forward;

            bool inSight = sightMode && target.parts.turret.parent != null;
            if (inSight)
            {
                // Wie im echten Panzer: das Zielfernrohr ist fest mit der Kanone verbunden.
                // Die Strichplatte zeigt also, wohin das Rohr gerade zielt (auf die eingestellte Entfernung).
                var gun = target.parts.gunPivot;
                Vector3 sightDir = Quaternion.AngleAxis(target.SuperElevation, gun.right) * gun.forward;
                transform.position = target.SightPosition;
                transform.rotation = Quaternion.LookRotation(sightDir, target.parts.turret.up);
                cam.fieldOfView = SightFov;
            }
            else
            {
                Vector3 pivot = target.transform.position + Vector3.up * 3f;
                Vector3 camPos = pivot - aimDir * distance + Vector3.up * 1f;
                // Kamera stoesst an Boden/Hindernisse an, statt hindurchzugehen
                Vector3 toCam = camPos - pivot;
                if (target.RaycastIgnoringSelf(pivot, toCam.normalized, toCam.magnitude + 0.3f, out RaycastHit camHit))
                    camPos = camHit.point - toCam.normalized * 0.3f + Vector3.up * 0.2f;
                transform.position = camPos;
                cam.fieldOfView = GameSettings.Fov;
                transform.rotation = aimRot;
            }

            // Wohin zeigt das Fadenkreuz?
            if (target.RaycastIgnoringSelf(transform.position, aimDir, 15000f, out RaycastHit hit))
            {
                target.aimPoint = hit.point;
                aimDistance = Vector3.Distance(target.parts.muzzle.position, hit.point);
                var tank = hit.collider.GetComponentInParent<TankController>();
                aimedTank = tank;
                aimedName = tank != null ? (tank.destroyed ? $"<color=#ccc>{tank.spec.name}</color> <color=#f96>(ausgeschaltet)</color>" : tank.spec.name) : null;
            }
            else
            {
                target.aimPoint = transform.position + aimDir * 2000f;
                aimDistance = 2000f;
                aimedName = null;
                aimedTank = null;
            }
            if (!target.autoFire) target.sightRange = autoRange ? aimDistance : manualRange;   // Test-Autofeuer stellt selbst ein

            // Verwackeln bei Schuss/Explosion (nach dem Zielen, damit das Fadenkreuz-Ziel ruhig bleibt)
            Vector3 shake = CameraShake.Sample(Time.deltaTime);
            if (shake != Vector3.zero) transform.rotation *= Quaternion.Euler(shake * (sightMode ? 0.35f : 1f));
            // Erschuetterung: Bild schwankt langsam (benommen / bewusstlos)
            float daze = target.PlayerDaze;
            if (daze > 0f)
            {
                float tt = Time.time;
                transform.rotation *= Quaternion.Euler(Mathf.Sin(tt * 0.9f) * 2.5f * daze, Mathf.Sin(tt * 0.6f + 1f) * 3.5f * daze, Mathf.Sin(tt * 0.45f) * 4f * daze);
            }
        }

        // ---------------- Kommandant (Taste B) ----------------
        bool cmdMode, cmdZoom;
        float cmdYaw, cmdPitch;
        const float CmdZoomFov = 8.5f;     // Fernglas 6x30: 8,5 Grad Sehfeld
        public bool CommanderView => cmdMode;
        public bool SightMode => sightMode;
        public float ManualRange => manualRange;
        /// <summary>Test: Kommandantensicht in diese Richtung (Grad, Neigung positiv = nach unten).</summary>
        public void SetCommanderView(float yawDeg, float pitchDeg) { cmdMode = true; cmdYaw = yawDeg; cmdPitch = Mathf.Clamp(pitchDeg, -35f, 60f); }

        /// <summary>Augenhoehe des Kommandanten: ueber seinem Platz, Kopf aus der Luke.</summary>
        Vector3 CommanderEye()
        {
            Transform t = null; float half = 0.4f;
            if (target.seats.TryGetValue(ModuleType.Commander, out var m) && m != null)
            {
                t = m.transform;
                var bc = m.GetComponent<BoxCollider>();
                if (bc != null) half = bc.size.y * 0.5f * t.lossyScale.y;
            }
            if (t == null) return target.SightPosition + target.transform.up * 0.8f;
            var tur = target.parts.turret;
            if (tur != null && t.IsChildOf(tur))
            {
                // Kommandant im Turm: Kopf ueber dem Turmdach (sonst steckt die Kamera in der Kuppel)
                Vector3 local = tur.InverseTransformPoint(t.position);
                return tur.TransformPoint(new Vector3(local.x, 0f, local.z)) + tur.up * (target.spec.turretHeight + 0.75f);
            }
            return t.position + target.transform.up * (half + 0.75f);
        }

        Texture2D binoMask; int binoW, binoH;
        /// <summary>Fernglas-Maske: schwarz mit zwei ueberlappenden Kreisen.</summary>
        void EnsureBinoMask()
        {
            int w = Mathf.Max(64, Screen.width / 4), h = Mathf.Max(36, Screen.height / 4);
            if (binoMask != null && binoW == w && binoH == h) return;
            if (binoMask != null) Destroy(binoMask);
            binoW = w; binoH = h;
            binoMask = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[w * h];
            float r = h * 0.47f, off = h * 0.33f, cxm = w / 2f, cym = h / 2f;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float d1 = Mathf.Sqrt((x - (cxm - off)) * (x - (cxm - off)) + (y - cym) * (y - cym));
                    float d2 = Mathf.Sqrt((x - (cxm + off)) * (x - (cxm + off)) + (y - cym) * (y - cym));
                    float edge = Mathf.Min(d1, d2) - r;                  // < 0 innen
                    byte a = (byte)(Mathf.Clamp01(edge / (h * 0.025f) + 0.5f) * 255);
                    px[y * w + x] = new Color32(0, 0, 0, a);
                }
            binoMask.SetPixels32(px); binoMask.Apply();
        }

        void DrawCommander(float cx, float cy)
        {
            if (cmdZoom)
            {
                EnsureBinoMask();
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), binoMask);
                // Strichplatte: Querlinie mit Strichen alle 10 Strich (Entfernung schaetzen: 1 Strich = 1 m auf 1000 m)
                float pxPerMil = Screen.height / CmdZoomFov * (360f / 6400f);
                Color ink = new Color(0f, 0f, 0f, 0.85f);
                GUI.color = ink;
                float L = 50f * pxPerMil;
                GUI.DrawTexture(new Rect(cx - L, cy - 0.75f, 2f * L, 1.5f), Texture2D.whiteTexture);
                for (int i = -5; i <= 5; i++)
                {
                    float x = cx + i * 10f * pxPerMil, hh = i == 0 ? 14f : (i % 2 == 0 ? 9f : 6f);
                    GUI.DrawTexture(new Rect(x - 0.75f, cy - hh, 1.5f, hh), Texture2D.whiteTexture);
                }
                for (int i = 1; i <= 4; i++)
                {
                    float y = cy + i * 5f * pxPerMil;
                    GUI.DrawTexture(new Rect(cx - 4f, y - 0.75f, 8f, 1.5f), Texture2D.whiteTexture);
                }
                GUI.color = Color.white;
            }
            float k = GameSettings.UiFactor;
            if (cmdHint == null) { cmdHint = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, richText = true }; }
            cmdHint.fontSize = Mathf.RoundToInt(15 * k);
            float hdg = Mathf.Repeat(cmdYaw, 360f);
            string txt = $"KOMMANDANT   {hdg:000} Grad   " + (cmdZoom ? "Fernglas 6x  (Mausrad zurueck: 1x)" : "Mausrad vor: Fernglas 6x") + "   L: Artillerie auf das Fadenkreuz   B: zurueck";
            Rect rr = new Rect(0, Screen.height - 46 * k, Screen.width, 30 * k);
            cmdHint.normal.textColor = new Color(0, 0, 0, 0.8f); GUI.Label(new Rect(rr.x + 1, rr.y + 1, rr.width, rr.height), txt, cmdHint);
            cmdHint.normal.textColor = new Color(1f, 0.92f, 0.7f); GUI.Label(rr, txt, cmdHint);
        }
        GUIStyle cmdHint;
        /// <summary>Boden mit Wirkung in der Panzeranzeige (nur, wenn er bremst).</summary>
        static string GroundTag(TankController t)
        {
            var g = t.Ground;
            if (g.speed > 0.9f && g.grip > 0.95f) return "";
            return $"   <color=#fc8>{g.label} (max {Mathf.RoundToInt(g.speed * 100f)} %)</color>";
        }

        void SetViewMode(int mode)
        {
            TankController.ViewMode = mode;
            foreach (var tc in FindObjectsByType<TankController>(FindObjectsSortMode.None))
                tc.ApplyXray();
            string[] names = { "Ansicht: normal", "Ansicht: Innenteile (Roentgen)", "Ansicht: Panzerplatten" };
            RangeLog.Add(names[mode]);
        }

        // ---------------- Anzeige ----------------
        GUIStyle box, small, big;

        // Meldung oben in der Mitte (z. B. "Tiger I AUSGESCHALTET"), 5 s sichtbar
        static string noticeText; static float noticeTime = -99f; static bool noticeOwn;
        public static void Notice(string text, bool own)
        {
            if (NetSync.Headless) return;
            noticeText = text; noticeTime = Time.unscaledTime; noticeOwn = own;
        }
        GUIStyle noticeStyle;
        void DrawNotice()
        {
            float age = Time.unscaledTime - noticeTime;
            if (noticeText == null || age > 5f) return;
            GUI.matrix = Matrix4x4.identity;
            if (noticeStyle == null) noticeStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, richText = true };
            float k = GameSettings.UiFactor;
            noticeStyle.fontSize = Mathf.RoundToInt(22 * k);
            float a = Mathf.Clamp01(5f - age) * Mathf.Clamp01(age * 4f);
            Color c = noticeOwn ? new Color(1f, 0.35f, 0.25f, a) : new Color(1f, 0.85f, 0.4f, a);
            Rect r = new Rect(0, 70 * k, Screen.width, 40 * k);
            noticeStyle.normal.textColor = new Color(0f, 0f, 0f, a * 0.8f);
            GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), noticeText, noticeStyle);
            noticeStyle.normal.textColor = c;
            GUI.Label(r, noticeText, noticeStyle);
        }

        void OnGUI()
        {
            if (target != null) DrawNotice();
            if (target == null || ArtilleryMode.Active) return;   // Kartenmodus zeichnet seine eigene Anzeige
            if (box == null)
            {
                box = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 14, wordWrap = true, richText = true };
                box.normal.textColor = Color.white;
                small = new GUIStyle(box) { fontSize = 11 };
                big = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 32, fontStyle = FontStyle.Bold };
                big.normal.textColor = new Color(1f, 0.3f, 0.2f);
            }

            float cx = Screen.width / 2f, cy = Screen.height / 2f;
            float k = GameSettings.UiFactor;
            var t0 = target;

            EnsureTextures();
            bool inSight = sightMode && t0.parts.turret.parent != null;
            if (cmdMode) DrawCommander(cx, cy);
            else if (inSight) DrawSight(cx, cy);
            else
            {
                // Kreis = wohin du zielst
                Draw(ring, cx, cy, 30f * k, new Color(1f, 1f, 1f, 0.9f));
                // Punkt = wohin die Kanone gerade zeigt (auf die eingestellte Entfernung)
                if (GunScreenPoint(out Vector2 g))
                {
                    Draw(dot, g.x, g.y, 9f * k, new Color(0f, 0f, 0f, 0.6f));
                    Draw(dot, g.x, g.y, 6f * k, new Color(1f, 0.6f, 0.1f, 1f));
                }
            }

            // Erschuetterung: Bild wird schwarz (bewusstlos), kommt beim Aufwachen langsam zurueck
            float daze = t0.PlayerDaze;
            if (daze > 0f)
            {
                float pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * 1.7f);
                GUI.color = new Color(0.03f, 0.0f, 0.0f, Mathf.Clamp01(daze * 0.97f * pulse));
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }

            // ab hier: Anzeigen in "virtuellen" Pixeln, die mit der Aufloesung (und der UI-Groesse) mitwachsen
            GUI.matrix = Matrix4x4.Scale(new Vector3(k, k, 1f));
            float SW = Screen.width / k, SH = Screen.height / k;
            cx = SW / 2f; cy = SH / 2f;
            if (daze > 0.3f)
            {
                t0.seats.TryGetValue(ModuleType.Commander, out var dm);
                if (dm == null || !dm.Unconscious) t0.seats.TryGetValue(ModuleType.Gunner, out dm);
                if (dm != null) GUI.Label(new Rect(cx - 300, cy - 80, 600, 50), $"{TankModule.RoleName(dm.type)} BEWUSSTLOS ({dm.stun:0} s)", big);
            }
            if (aimedName != null)
                GUI.Label(new Rect(cx + 20, cy + 15, 300, 25), aimedName, box);   // ohne Meterangabe: Entfernung kennt man nur geschaetzt oder gelasert
            if (t0.spec.hasRangefinder && Time.time - laserTime < 4f)
                GUI.Label(new Rect(cx + 20, cy + 42, 300, 25), $"<color=#f55>LASER {laserRange:0} m</color>" + (t0.spec.fireControl && t0.leadVelocity.magnitude > 0.5f && Time.time < t0.leadUntil ? $"  <color=#fd6>VORHALT {t0.leadVelocity.magnitude * 3.6f:0} km/h</color>" : ""), box);

            // Panzer-Status
            var t = target;
            var a = t.Ammo;
            Ballistics.SimulateFlat(a, Mathf.Max(t.sightRange, 10f), out float vAt, out _, out _);
            string reload = t.Reloading
                ? $"Laedt ... {t.reloadLeft * t.ReloadMultiplier():0.0} s{(t.ReloadMultiplier() > 1f ? " (ohne Ladeschuetze!)" : "")}"
                : "<color=#7f7>GELADEN</color>";
            string s = t.spec.noGun ? $"<b>{t.spec.name}</b>   {t.SpeedKmh:0} km/h\nWaffe: TOW-Lenkrakete (kommt spaeter)\n" + TrackStatus(t) + "\n<b>Besatzung</b>\n" :
                       $"<b>{t.spec.name}</b>   {t.SpeedKmh:0} km/h" + GroundTag(t) + "\n" +
                       (t.Gun2 != null ? $"Waffe: <b>{t.WeaponName}</b>   (H: umschalten)\n" : "") +
                       $"Munition [{t.AmmoSlot}/{t.AmmoLoadout.Length}]: {a.name} ({a.type}, {a.gun})" + (t.RoundsLeft >= 0 ? $"   <b>{t.RoundsLeft}</b> Schuss" : "") + "\n" +
                       AmmoStock(t) +
                       (a.IsHE ? $"Sprenggranate: Druckwelle schlaegt bis {Penetration.FlatPenetration(a, vAt):0} mm durch\n"
                        : a.IsHEAT ? $"Hohlladung: {Penetration.FlatPenetration(a, vAt):0} mm auf jede Entfernung\n"
                        : $"Durchschlag auf {t.sightRange:0} m: {Penetration.FlatPenetration(a, vAt):0} mm\n") +
                       $"Visier: {t.sightRange:0} m {(t.spec.hasRangefinder ? "(R: lasern, Q/E)" : "(geschaetzt, Q/E)")}\n" +
                       $"{reload}\n" +
                       (a.guided ? (t.activeMissile != null ? $"<color=#fd6>Rakete im Flug: {t.activeMissile.Distance:0} m - Fadenkreuz aufs Ziel halten!</color>\n" : "Lenkrakete: fliegt dahin, wohin das Fadenkreuz zeigt\n") : "") +
                       TrackStatus(t) + "\n<b>Besatzung</b>\n";
            foreach (ModuleType role in new[] { ModuleType.Commander, ModuleType.Gunner, ModuleType.Loader, ModuleType.Driver, ModuleType.RadioOperator })
            {
                if (t.spec.crew != null && System.Array.IndexOf(t.spec.crew, role) < 0) continue;   // gibt es in diesem Fahrzeug nicht
                t.seats.TryGetValue(role, out var m);
                string who = m == null ? "<color=#f66>leer</color>"
                           : m.Destroyed ? "<color=#f66>tot</color>"
                           : $"{m.label} {m.hp:0}%" + (m.type != role ? " (eingesprungen)" : "")
                             + (m.Unconscious ? $" <color=#fb4>BEWUSSTLOS {m.stun:0} s</color>" : "");
                s += $"  {TankModule.RoleName(role)}: {who}\n";
            }
            s += "\n<b>Technik</b>\n";
            foreach (var m in t.parts.modules)
            {
                if (m.IsCrew) continue;
                string st = m.Destroyed ? "<color=#f66>ZERSTOERT</color>" : m.hp < m.maxHp ? $"<color=#fd6>{m.hp / m.maxHp * 100f:0}%</color>" : "ok";
                s += $"  {m.label}: {st}\n";
            }
            if (t.burning) s += "\n<color=#f84><b>BRAND! [F] Feuerloescher</b></color>";
            GUI.Box(new Rect(10, 10, 400, box.CalcHeight(new GUIContent(s), 400) + 6), s, box);

            // Protokoll: nur die letzten 4 Treffer, kleine Schrift
            string log = "";
            for (int i = 0; i < RangeLog.Lines.Count && i < 4; i++) log += RangeLog.Lines[i] + "\n";
            if (log.Length > 0)
            {
                float w = Mathf.Min(620, SW - 20);
                float h = small.CalcHeight(new GUIContent(log), w);
                GUI.Box(new Rect(10, SH - h - 10, w, h), log.TrimEnd('\n'), small);
            }

            if (!inSight) GUI.Box(new Rect(SW - 330, 10, 320, 205),
                "W/S: fahren   A/D: lenken   Leertaste: bremsen\n" +
                "Maus: zielen   Linksklick: " + (t.Ammo.guided ? "Rakete" : t.AutoGun ? "Kanone (halten = Dauerfeuer)" : "Kanone") + (t.spec.noMg ? "" : "   Rechtsklick halten: MG") + "   M: Karte" + (t.spec.artillery ? " (+ Artillerie)" : "") + "\n" +
                "Shift: Visier an/aus" + (t.spec.hasThermal ? "   V: Waermebild (im Visier)" : "") + (t.Gun2 != null ? "   H: " + t.Gun2.gunName + " / Hauptwaffe" : "") + "\n" +
                "Mausrad: Zoom (Visier: nur wenn umschaltbar)   Q/E: Entfernung" + (t.spec.hasRangefinder ? "   R: lasern" : " (schaetzen)") + "\n" +
                "1-7: Munition wechseln\n" +
                "X: Ansicht (normal/Innenteile/Panzerung)   F: Feuer loeschen\n" +
                "K: Nebelwerfer (" + Smoke.ChargesLeft(t) + ")   L als Kommandant (B): Artillerie\n" +
                "B: Kommandant (Fernglas: Mausrad)   U: zur Rampe (Testgelaende)\n" +
                "N: neue Ziele / neuer Panzer   T: aufrichten\n" +
                "Mittlere Maustaste: Pingen (Team)   J: Besatzung steigt aus\n" +
                "Esc: Pause / Menue\nMarker: gruen = Durchschlag, rot = nein, gelb = Abpraller", small);

            if (t.destroyed)
                GUI.Label(new Rect(0, cy - 80, SW, 50), t.destroyedReason == "Besatzung ausgestiegen" ? "BESATZUNG AUSGESTIEGEN  (N: neuer Panzer)" : $"DU WURDEST ZERSTOERT: {t.destroyedReason}  (N: neuer Panzer)", big);
            GUI.matrix = Matrix4x4.identity;
        }
        // ---------------- Zielmarken und Visier ----------------
        Texture2D white, ring, dot, tri, vignette;

        void EnsureTextures()
        {
            if (white != null) return;
            white = Texture2D.whiteTexture;
            ring = MakeCircle(64, 0.80f, 1.0f);
            dot = MakeCircle(32, 0f, 1.0f);
            tri = MakeTriangle(64);
            vignette = MakeVignette(512);
        }

        /// <summary>Vorrat je Sorte der gewaehlten Waffe: "1: 40  2: 30  3: 0" (leere Sorten rot).</summary>
        static string AmmoStock(TankController t)
        {
            var list = t.AmmoLoadout; if (list.Length < 2 || t.RoundsLeft < 0) return "";
            var sb = new System.Text.StringBuilder("Vorrat: ");
            for (int i = 0; i < list.Length; i++)
            {
                int n = t.RoundsInSlot(i);
                sb.Append(n == 0 ? $"<color=#f77>{i + 1}: {AmmoLibrary.All[list[i]].name} 0</color>   " : $"{i + 1}: {AmmoLibrary.All[list[i]].name} {n}   ");
            }
            return sb.ToString().TrimEnd() + "\n";
        }

        /// <summary>Kettenzustand fuer die Anzeige: gerissen (mit Reparaturhinweis) oder Reparatur laeuft.</summary>
        static string TrackStatus(TankController t)
        {
            if (t.repairing)
                return $"<color=#fd6>Reparatur laeuft: noch {t.repairLeft:0} s{(t.SpeedKmh > 3f ? " (anhalten!)" : "")}</color>\n";
            if (!t.NeedsRepair || t.destroyed) return "";
            string s = "";
            if (t.trackBreaks.Count > 0)
            {
                bool l = t.TrackBroken(true), r = t.TrackBroken(false);
                string sides = l && r ? "Beide Ketten" : l ? "Kette links" : "Kette rechts";
                int n = t.trackBreaks.Count;
                s = $"<color=#f66><b>{sides} GERISSEN</b> ({n} Stelle{(n > 1 ? "n" : "")})</color>  ";
            }
            return s + $"<color=#fd6>[G] alles reparieren ~{t.RepairTimeNeeded():0} s</color>\n";
        }

        static Texture2D MakeCircle(int n, float inner, float outer)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float r = new Vector2(x - n / 2f + 0.5f, y - n / 2f + 0.5f).magnitude / (n / 2f);
                    float aOut = Mathf.Clamp01((outer - r) * n * 0.5f);
                    float aIn = inner <= 0f ? 1f : Mathf.Clamp01((r - inner) * n * 0.5f);
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, aOut * aIn));
                }
            t.Apply();
            return t;
        }

        /// <summary>Gefuelltes Dreieck, Spitze oben in der Mitte.</summary>
        static Texture2D MakeTriangle(int n)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float fy = 1f - (y + 0.5f) / n;              // 0 = oben (Spitze), 1 = unten
                    float half = fy * 0.5f;                     // halbe Breite an dieser Hoehe
                    float dx = Mathf.Abs((x + 0.5f) / n - 0.5f);
                    float a = Mathf.Clamp01((half - dx) * n);
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            t.Apply();
            return t;
        }

        static Texture2D MakeVignette(int n)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float r = new Vector2(x - n / 2f, y - n / 2f).magnitude / (n / 2f);
                    float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.90f, 1.0f, r));
                    a = Mathf.Max(a, Mathf.InverseLerp(0.6f, 1.0f, r) * 0.35f); // leichte Abdunklung zum Rand
                    t.SetPixel(x, y, new Color(0f, 0f, 0f, r >= 1f ? 1f : a));
                }
            t.Apply();
            return t;
        }

        void Draw(Texture2D tex, float x, float y, float size, Color c)
        {
            GUI.color = c;
            GUI.DrawTexture(new Rect(x - size / 2f, y - size / 2f, size, size), tex);
            GUI.color = Color.white;
        }

        void FillRect(float x, float y, float w, float h, Color c)
        {
            GUI.color = c;
            GUI.DrawTexture(new Rect(x, y, w, h), white);
            GUI.color = Color.white;
        }

        bool GunScreenPoint(out Vector2 p)
        {
            var gun = target.parts.gunPivot;
            Vector3 gunDir = Quaternion.AngleAxis(target.SuperElevation, gun.right) * gun.forward;
            Vector3 gunPoint = target.RaycastIgnoringSelf(target.parts.muzzle.position, gunDir, 15000f, out RaycastHit gh)
                ? gh.point : target.parts.muzzle.position + gunDir * 2000f;
            Vector3 sp = cam.WorldToScreenPoint(gunPoint);
            p = new Vector2(sp.x, Screen.height - sp.y);
            return sp.z > 0f;
        }

        GUIStyle sightText, dialText;

        // ---------------- TZF-Entfernungstrommel ----------------
        // Wie im echten Turmzielfernrohr: alle Entfernungsskalen sitzen auf EINER drehbaren Scheibe. Der Drehwinkel
        // entspricht der Rohrerhoehung - darum hat jede Munitionssorte ihre eigene Skala (Abstaende aus der Flugbahn).
        // Eingestellte Entfernung = Zahl unter dem festen Zeiger oben (Sprenggranate: unten, Skala steht auf dem Kopf).
        static readonly System.Collections.Generic.Dictionary<ShellData, float[]> elevTable = new System.Collections.Generic.Dictionary<ShellData, float[]>();

        /// <summary>Ueberhoehung in Strich (1/6400 Vollkreis) fuer diese Munition auf r Meter (Tabelle alle 100 m, bis 4 km).</summary>
        static float ElevMil(ShellData s, float r)
        {
            if (!elevTable.TryGetValue(s, out var a))
            {
                a = new float[41];
                for (int i = 1; i < a.Length; i++)
                {
                    Ballistics.SimulateFlat(s, i * 100f, out _, out float drop, out _);
                    a[i] = Mathf.Atan2(drop, i * 100f) * 6400f / (2f * Mathf.PI);
                }
                elevTable[s] = a;
            }
            float f = Mathf.Clamp(r / 100f, 0f, 40f);
            int i0 = Mathf.Min(Mathf.FloorToInt(f), 39);
            return Mathf.Lerp(a[i0], a[i0 + 1], f - i0);
        }

        static string ScaleName(ShellData s)
        {
            int cm = s.gun.IndexOf(" cm");
            int mm = s.gun.IndexOf(" mm");   // Kaliber der Kanone (bei Treibspiegeln ist caliberMm nur der Kern)
            string cal = cm > 0 ? s.gun.Substring(0, cm + 3) : mm > 0 && mm < 6 ? s.gun.Substring(0, mm + 3) : $"{s.caliberMm:0} mm";
            return $"{cal} {s.name.Replace("PzGr.", "Pzgr").Replace("Sprgr.", "Sprgr")}";
        }

        const float Window = 78f;   // jeder Bogen zeigt nur seine Haelfte der Scheibe (oben/unten)

        void DrawTzfDial(float cx, float cy, float size, float lw, Color ink)
        {
            if (dialText == null) dialText = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Normal, clipping = TextClipping.Overflow };
            dialText.normal.textColor = ink;

            // Skalen verteilen: oben bis zu zwei Panzergranaten, unten Spreng-/Hohlladungsgranate, innen MG
            ShellData upper1 = null, upper2 = null, lower = null;
            foreach (int idx in target.AmmoLoadout)
            {
                var s = AmmoLibrary.All[idx];
                if (s.IsHE || s.IsHEAT) { if (lower == null) lower = s; }
                else if (upper1 == null) upper1 = s;
                else if (upper2 == null && s != upper1) upper2 = s;
            }
            if (upper1 == null) { upper1 = lower; lower = null; }
            var cur = target.Ammo;
            float gain = 150f / Mathf.Max(ElevMil(upper1, 4000f), 1f);   // Grad Scheibendrehung pro Strich: 0-4 km = 150 Grad
            float drum = ElevMil(cur, target.sightRange);
            var pivot = new Vector2(cx, cy);

            float R1 = size * 0.31f, R2 = size * 0.262f, R3 = size * 0.225f;
            DrawScale(upper1, R1, 4000f, 0f, true, drum, gain, size, lw, ink, pivot, cur == upper1);
            if (upper2 != null) DrawScale(upper2, R2, 4000f, 0f, false, drum, gain, size, lw, ink, pivot, cur == upper2);
            DrawScale(MachineGun.RoundFor(target.spec), R3, 1200f, 0f, false, drum, gain, size, lw, ink, pivot, false, "MG");
            if (lower != null) DrawScale(lower, R1, 4000f, 180f, true, drum, gain, size, lw, ink, pivot, cur == lower);

            // fester Zeiger oben: langer schwarzer Keil von oben bis an die aeussere Skala
            float wedgeW = size * 0.022f, wedgeTop = cy - size * 0.47f, wedgeBot = cy - R1 + size * 0.004f;
            var m0 = GUI.matrix;
            GUIUtility.RotateAroundPivot(180f, new Vector2(cx, (wedgeTop + wedgeBot) / 2f));
            GUI.color = ink;
            GUI.DrawTexture(new Rect(cx - wedgeW / 2f, wedgeTop, wedgeW, wedgeBot - wedgeTop), tri);
            GUI.color = Color.white;
            GUI.matrix = m0;
            // unten: senkrechter Strich vom Zielstachel bis zur unteren Skala, kleiner Zeiger daran
            float mil = Screen.height / cam.fieldOfView * 0.05625f;
            FillRect(cx - lw * 0.35f, cy + 3f * mil, lw * 0.7f, R1 - 3f * mil - size * 0.02f, ink);
            GUI.color = ink;
            GUI.DrawTexture(new Rect(cx - size * 0.009f, cy + R1 - size * 0.024f, size * 0.018f, size * 0.016f), tri);
            GUI.color = Color.white;
        }

        /// <summary>Eine Skala auf der Trommel: Punkte alle 100 m, Strich + Zahl (in 100 m) alle 500 m, Name daneben.</summary>
        void DrawScale(ShellData s, float radius, float maxR, float baseAngle, bool outside, float drum, float gain,
                       float size, float lw, Color ink, Vector2 pivot, bool active, string label = null)
        {
            var m0 = GUI.matrix;
            float cx = pivot.x, cy = pivot.y;
            float dot = Mathf.Max(1.5f, lw * 1.1f);
            float fs = size * (outside ? 0.021f : 0.016f);
            dialText.fontSize = Mathf.RoundToInt(fs);
            dialText.fontStyle = active ? FontStyle.Bold : FontStyle.Normal;
            float lastShown = -1f;
            for (float r = 0f; r <= maxR + 1f; r += 100f)
            {
                float a = baseAngle + (ElevMil(s, r) - drum) * gain;
                if (Mathf.Abs(Mathf.DeltaAngle(baseAngle, a)) > Window) continue;   // nur der sichtbare Teil der Trommel
                lastShown = r;
                bool major = Mathf.RoundToInt(r) % 500 == 0;
                GUIUtility.RotateAroundPivot(a, pivot);
                if (major)
                {
                    float len = size * 0.014f;
                    FillRect(cx - lw / 2f, outside ? cy - radius - len : cy - radius, lw, len, ink);
                    float ly = outside ? cy - radius - len - fs * 0.9f : cy - radius + len + fs * 0.6f;
                    GUI.Label(new Rect(cx - fs * 2f, ly - fs * 0.6f, fs * 4f, fs * 1.2f), Mathf.RoundToInt(r / 100f).ToString(), dialText);
                }
                else FillRect(cx - dot / 2f, cy - radius - dot / 2f, dot, dot, ink);
                GUI.matrix = m0;
            }
            // Zwischenpunkte (gepunkteter Bogen) alle 50 m
            for (float r = 50f; r <= maxR; r += 100f)
            {
                float a = baseAngle + (ElevMil(s, r) - drum) * gain;
                if (Mathf.Abs(Mathf.DeltaAngle(baseAngle, a)) > Window) continue;
                GUIUtility.RotateAroundPivot(a, pivot);
                FillRect(cx - dot * 0.35f, cy - radius - dot * 0.35f, dot * 0.7f, dot * 0.7f, ink);
                GUI.matrix = m0;
            }
            // Name der Skala hinter dem letzten sichtbaren Wert, entlang des Bogens
            if (lastShown >= 0f)
            {
                float a = baseAngle + (ElevMil(s, Mathf.Min(lastShown, maxR)) - drum) * gain + 9f;
                if (Mathf.Abs(Mathf.DeltaAngle(baseAngle, a)) < Window + 12f)
                {
                    GUIUtility.RotateAroundPivot(a + 8f, pivot);
                    dialText.fontSize = Mathf.RoundToInt(size * 0.019f);
                    float ny = outside ? cy - radius - size * 0.03f : cy - radius + size * 0.012f;
                    GUI.Label(new Rect(cx - size * 0.15f, ny - size * 0.012f, size * 0.3f, size * 0.024f), label ?? ScaleName(s), dialText);
                    GUI.matrix = m0;
                }
            }
            dialText.fontStyle = FontStyle.Normal;
        }

        void DrawSight(float cx, float cy)
        {
            if (sightText == null)
            {
                sightText = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 15, fontStyle = FontStyle.Bold };
            }
            var spec = target.spec;
            float size = Mathf.Min(Screen.width, Screen.height) * 0.97f;
            float left = cx - size / 2f, top = cy - size / 2f;

            // Runde Optik mit schwarzem Rand
            GUI.DrawTexture(new Rect(left, top, size, size), vignette);
            FillRect(0, 0, left + 1, Screen.height, Color.black);
            FillRect(left + size - 1, 0, Screen.width - left - size + 1, Screen.height, Color.black);
            FillRect(0, 0, Screen.width, top + 1, Color.black);
            FillRect(0, top + size - 1, Screen.width, Screen.height - top - size + 1, Color.black);

            // Strich (1/6400 Vollkreis) bzw. sowjetische Tausendstel (1/6000)
            float pxPerDeg = Screen.height / cam.fieldOfView;
            float mil = pxPerDeg * (spec.sightType == SightType.Soviet ? 0.06f : 0.05625f);
            Color ink = new Color(0.04f, 0.04f, 0.04f, 0.95f);
            float lw = Mathf.Max(1.5f, Screen.height / 600f); // Strichstaerke

            switch (spec.sightType)
            {
                case SightType.German:
                    // TZF: grosses Dreieck (Spitze = Zielpunkt), daneben kleine Dreiecke im Abstand von 4 Strich
                    GUI.color = ink;
                    GUI.DrawTexture(new Rect(cx - 2f * mil, cy, 4f * mil, 3f * mil), tri);
                    for (int k = 1; k <= 3; k++)
                        for (int sgn = -1; sgn <= 1; sgn += 2)
                        {
                            float x = cx + sgn * (k * 4f) * mil;
                            GUI.DrawTexture(new Rect(x - 1f * mil, cy, 2f * mil, 1.5f * mil), tri);
                        }
                    GUI.color = Color.white;
                    DrawTzfDial(cx, cy, size, lw, ink);
                    break;

                case SightType.TOW:
                {
                    // TOW-Zielgeraet: feines Fadenkreuz mit Luecke, dicke Balken aussen (links, rechts, unten),
                    // kleines Zielquadrat in der Mitte, Strichmarken alle 5 Strich zum Vorhalten.
                    // Im Waermebild hell gezeichnet (auf dunklem Bild besser zu sehen).
                    Color rc = ThermalVision.Active ? new Color(0.92f, 0.96f, 0.92f, 0.9f) : ink;
                    float R = size * 0.5f, gap = 2.2f * mil, thin = Mathf.Max(1f, lw * 0.6f), thick = lw * 3.5f, inner = R * 0.55f;
                    FillRect(cx - R, cy - thin / 2f, R - gap, thin, rc); FillRect(cx + gap, cy - thin / 2f, R - gap, thin, rc);
                    FillRect(cx - thin / 2f, cy - R, thin, R - gap, rc); FillRect(cx - thin / 2f, cy + gap, thin, R - gap, rc);
                    FillRect(cx - R, cy - thick / 2f, R - inner, thick, rc); FillRect(cx + inner, cy - thick / 2f, R - inner, thick, rc);
                    FillRect(cx - thick / 2f, cy + inner, thick, R - inner, rc);
                    float b = 1.1f * mil;
                    FillRect(cx - b, cy - b, 2f * b, thin, rc); FillRect(cx - b, cy + b - thin, 2f * b, thin, rc);
                    FillRect(cx - b, cy - b, thin, 2f * b, rc); FillRect(cx + b - thin, cy - b, thin, 2f * b, rc);
                    for (int k = 1; k <= 8; k++)
                    {
                        float h = (k % 2 == 0 ? 1.6f : 0.9f) * mil;
                        if (k * 5f * mil > inner) break;
                        FillRect(cx + k * 5f * mil - thin / 2f, cy - h, thin, h, rc);
                        FillRect(cx - k * 5f * mil - thin / 2f, cy - h, thin, h, rc);
                    }
                    if (ThermalVision.Active)
                    {
                        sightText.normal.textColor = rc;
                        sightText.fontSize = Mathf.RoundToInt(Screen.height / 50f);
                        GUI.Label(new Rect(cx + size * 0.10f, top + size * 0.16f, size * 0.3f, 40f), "WBG  WEISS-HEISS", sightText);
                    }
                    break;
                }

                case SightType.US:
                    // M70: Fadenkreuz mit Strichskala alle 5 Strich
                    float len = 45f * mil;
                    FillRect(cx - len, cy - lw / 2f, len * 2f, lw, ink);
                    FillRect(cx - lw / 2f, cy - len * 0.6f, lw, len * 1.6f, ink);
                    for (int k = -8; k <= 8; k++)
                    {
                        if (k == 0) continue;
                        float h = (k % 2 == 0 ? 2f : 1.2f) * mil;
                        FillRect(cx + k * 5f * mil - lw / 2f, cy - h, lw, h, ink);
                    }
                    for (int k = 1; k <= 8; k++)
                        FillRect(cx - (k % 2 == 0 ? 2f : 1.2f) * mil, cy + k * 5f * mil - lw / 2f, (k % 2 == 0 ? 4f : 2.4f) * mil, lw, ink);
                    break;

                case SightType.Soviet:
                    // TSh-16: Winkelmarke (Spitze = Zielpunkt), seitliche Marken alle 4 Tausendstel
                    float arm = 4f * mil;
                    var m0 = GUI.matrix;
                    GUIUtility.RotateAroundPivot(45f, new Vector2(cx, cy));
                    FillRect(cx, cy - lw / 2f, arm, lw, ink);
                    GUI.matrix = m0;
                    GUIUtility.RotateAroundPivot(135f, new Vector2(cx, cy));
                    FillRect(cx, cy - lw / 2f, arm, lw, ink);
                    GUI.matrix = m0;
                    for (int k = 1; k <= 4; k++)
                        for (int sgn = -1; sgn <= 1; sgn += 2)
                            FillRect(cx + sgn * k * 4f * mil - lw / 2f, cy - 1f * mil, lw, 2f * mil, ink);
                    FillRect(cx - 30f * mil, cy - lw / 2f, 12f * mil, lw, ink);
                    FillRect(cx + 18f * mil, cy - lw / 2f, 12f * mil, lw, ink);
                    break;
            }

            float range = target.sightRange;
            bool t0hasRf = spec.hasRangefinder;
            if (t0hasRf && Time.time - laserTime < 4f)
            {
                sightText.normal.textColor = new Color(0.9f, 0.15f, 0.1f);
                sightText.fontSize = Mathf.RoundToInt(Screen.height / 40f);
                GUI.Label(new Rect(cx - 200f, top + size * 0.70f, 400f, size * 0.04f), $"LASER  {laserRange:0} m", sightText);
            }
            sightText.normal.textColor = ink;
            sightText.fontSize = Mathf.RoundToInt(Screen.height / 55f);
            if (spec.sightType == SightType.TOW) { }   // Lenkrakete: keine Entfernungsskala (fliegt der Visierlinie nach)
            else if (spec.sightType != SightType.German)
            {
                // Entfernungsskala oben (in 100 m), Zeiger in der Mitte = eingestellte Entfernung
                float y0 = top + size * 0.13f;
                float pxPer100 = size * 0.035f;
                for (int r = 0; r <= 3000; r += 100)
                {
                    float x = cx + (r - range) / 100f * pxPer100;
                    if (Mathf.Abs(x - cx) > size * 0.28f) continue;
                    bool major = r % 200 == 0;
                    FillRect(x - lw / 2f, y0, lw, major ? size * 0.018f : size * 0.010f, ink);
                    if (major) GUI.Label(new Rect(x - 20f, y0 - size * 0.035f, 40f, size * 0.03f), (r / 100).ToString(), sightText);
                }
                GUI.color = ink;
                GUI.DrawTexture(new Rect(cx - size * 0.008f, y0 + size * 0.022f, size * 0.016f, size * 0.014f), tri); // Zeiger
                GUI.color = Color.white;
                GUI.Label(new Rect(cx - 150f, y0 + size * 0.04f, 300f, size * 0.03f), $"{range:0} m {(t0hasRf ? "(R: lasern)" : "(Q/E)")}", sightText);
            }
            else
            {
                // Beim TZF gibt es keine Ziffernanzeige - klein am Rand, damit man es trotzdem weiss
                sightText.normal.textColor = new Color(0f, 0f, 0f, 0.5f);
                GUI.Label(new Rect(cx - 200f, top + size * 0.79f, 400f, size * 0.03f), $"{range:0} m (Q/E)", sightText);
                sightText.normal.textColor = ink;
            }

            // Wohin du mit der Maus willst (der Turm dreht hinterher)
            Vector3 ap = cam.WorldToScreenPoint(target.aimPoint);
            if (ap.z > 0f) Draw(ring, ap.x, Screen.height - ap.y, size * 0.03f, new Color(1f, 0.55f, 0.1f, 0.85f));

            // Unten: Name des Visiers und Ladezustand
            var msl = target.activeMissile;
            string state = msl != null ? (msl.Guided ? $"RAKETE {msl.Distance:0} m  {msl.flightTime:0.0} s - ZIEL HALTEN" : "DRAHT GERISSEN - Rakete ungelenkt")
                         : target.RoundsLeft == 0 ? "LEER" : target.Reloading ? $"Laedt {target.reloadLeft * target.ReloadMultiplier():0.0} s" : "GELADEN";
            sightText.normal.textColor = msl != null ? new Color(0.75f, 0.45f, 0.05f) : target.RoundsLeft == 0 || target.Reloading ? new Color(0.6f, 0.1f, 0.05f) : new Color(0.05f, 0.35f, 0.05f);
            if (ThermalVision.Active) sightText.normal.textColor = Color.Lerp(sightText.normal.textColor, Color.white, 0.6f);
            GUI.Label(new Rect(cx - 400f, top + size * 0.83f, 800f, size * 0.03f), state, sightText);
            sightText.normal.textColor = new Color(0f, 0f, 0f, 0.55f);
            GUI.Label(new Rect(cx - 200f, top + size * 0.87f, 400f, size * 0.03f), $"{spec.sightName}   {SightMag:0.#}x", sightText);
        }
    }
}
