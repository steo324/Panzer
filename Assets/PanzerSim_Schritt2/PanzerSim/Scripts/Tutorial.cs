using UnityEngine;

namespace PanzerSim
{
    /// <summary>
    /// Tutorial fuer Einsteiger (Testgelaende): Schritt fuer Schritt durch die wichtigsten Tasten. Jeder Schritt erklaert,
    /// was zu tun ist, und geht weiter, sobald es geschafft ist (bei Bedarf mit Enter ueberspringen).
    /// </summary>
    public static class Tutorial
    {
        public static bool On { get; private set; }
        public static int Step { get; private set; }
        public static bool Done => On && Step >= Steps.Length;
        static System.Func<TankController> getPlayer;
        static TankController target;
        static Vector3 goal;
        static float stepStart, doneFlash;
        static Transform root;
        static Runner runner;
        static int startAmmo;
        static bool trackBroken;

        struct S { public string title, text, hint; }
        static readonly S[] Steps =
        {
            new S { title = "Fahren", text = "W = vorwaerts, S = rueckwaerts, A/D = lenken, Leertaste = bremsen.\nFahre in den gelben Kreis vor dir.", hint = "Schwere Panzer beschleunigen langsam - Geduld." },
            new S { title = "Zielen", text = "Bewege die Maus: Turm und Kanone folgen dem Fadenkreuz.\nRichte die Kanone auf den rot markierten Zielpanzer.", hint = "Der Turm dreht so schnell, wie der echte Turmantrieb kann." },
            new S { title = "Visier", text = "Druecke Shift: Du schaust durch das Zielfernrohr des Richtschuetzen.", hint = "Mausrad: Vergroesserung (wenn das Visier umschaltbar ist)." },
            new S { title = "Entfernung", text = "Weltkriegspanzer haben keinen Laser: Schaetze die Entfernung und stelle sie mit Q/E ein.\nStelle das Visier auf die Entfernung zum Ziel ein (auf 100 m genau).", hint = "Die Entfernung zum Ziel steht oben. Moderne Panzer: R = lasern." },
            new S { title = "Feuer", text = "Linke Maustaste: Feuer! Triff den Zielpanzer.", hint = "Nach dem Schuss zeigt die Trefferkamera, was die Granate angerichtet hat." },
            new S { title = "Munition", text = "Mit den Zifferntasten waehlst du die Granatsorte: 1 Panzergranate, 2 Sprenggranate ...\nLade die zweite Sorte (Taste 2).", hint = "Wechseln heisst neu laden - das dauert." },
            new S { title = "Reparieren", text = "Deine linke Kette ist gerissen! Druecke G: die Besatzung repariert.", hint = "Waehrend der Reparatur stehst du still." },
            new S { title = "Nebel", text = "Druecke K: Der Nebelwerfer wirft eine Nebelwand in Turmrichtung.\nGegner koennen dich darin nicht anvisieren.", hint = "Zwei Ladungen, dann 25 s nachladen." },
            new S { title = "Kommandant", text = "Druecke B: Der Kommandant schaut aus der Luke. Mausrad vor = Fernglas.", hint = "In dieser Sicht: L = Artillerie auf das Fadenkreuz anfordern." },
            new S { title = "Karte", text = "Druecke M: die grosse Karte. Mit M oder Esc wieder schliessen.", hint = "Klick auf die Karte: Ping fuer dein Team (Mehrspieler)." },
        };

        public static void Begin(GameMap map, System.Func<TankController> player)
        {
            Stop();
            getPlayer = player; On = true; Step = 0; stepStart = Time.time;
            if (runner == null) { var go = new GameObject("Tutorial"); Object.DontDestroyOnLoad(go); runner = go.AddComponent<Runner>(); }
            root = new GameObject("Tutorial-Marken").transform;
            var pl = player();
            if (pl != null)
            {
                Vector3 f = pl.transform.forward; f.y = 0f; f.Normalize();
                goal = pl.transform.position + f * 45f;
                goal.y = map.GroundY(goal.x, goal.z);
                if (!NetSync.Headless) ModeKit.Ring(root, map, goal, 7f, new Color(1f, 0.85f, 0.2f), 0.7f);
                // Ziel: Zielpanzer 120-900 m vor dem Spieler (moeglichst gerade voraus; die Fahrzeugreihe neben dem Start zaehlt nicht)
                float bs = 1e9f; target = null;
                foreach (var t in Object.FindObjectsByType<TankController>(FindObjectsSortMode.None))
                {
                    if (t == pl || t.destroyed) continue;
                    Vector3 to = t.transform.position - pl.transform.position; to.y = 0f;
                    float d = to.magnitude, ang = Vector3.Angle(f, to);
                    if (d < 120f || d > 900f || ang > 45f) continue;
                    float score = ang * 10f + d * 0.1f;
                    if (score < bs) { bs = score; target = t; }
                }
                if (target == null)   // Ersatz: irgendein Panzer ab 120 m
                    foreach (var t in Object.FindObjectsByType<TankController>(FindObjectsSortMode.None))
                        if (t != pl && !t.destroyed && Vector3.Distance(t.transform.position, pl.transform.position) > 120f) { target = t; break; }
            }
            RangeLog.AddLocal("TUTORIAL: Folge den Anweisungen oben. Enter = Schritt ueberspringen.");
        }

        public static void Stop() { if (root != null) Object.Destroy(root.gameObject); root = null; On = false; }

        static void Next()
        {
            Step++; stepStart = Time.time; doneFlash = Time.time;
            var pl = getPlayer();
            if (pl == null) return;
            if (Step == 5) startAmmo = pl.ammoIndex;
            if (Step == 6 && !pl.TrackBroken(true))
            {
                // Kette reissen lassen (Treffer an der linken Kette)
                Vector3 p = pl.transform.TransformPoint(-pl.spec.hullWidth * 0.45f, 0.3f, 0f);
                pl.DamageTrack(p, 400f, p - pl.transform.right, false);
                trackBroken = true;
            }
            if (Step >= Steps.Length)
            {
                TankCamera.Notice("TUTORIAL GESCHAFFT!  Jetzt bist du bereit fuer Gefechte - Esc: Hauptmenue", true);
                RangeLog.AddLocal("Tutorial geschafft! Probiere die Spielmodi: Wellen, Eroberung, Duell, Verteidigung.");
                if (root != null) Object.Destroy(root.gameObject);
            }
        }

        static bool Check(TankController pl)
        {
            var cam = Camera.main != null ? Camera.main.GetComponent<TankCamera>() : null;
            switch (Step)
            {
                case 0: { Vector3 d = pl.transform.position - goal; d.y = 0f; return d.magnitude < 7f; }
                case 1:
                {
                    if (target == null || pl.parts.gunPivot == null) return true;
                    Vector3 to = target.transform.position + Vector3.up * 1.5f - pl.parts.gunPivot.position;
                    Vector3 g = pl.parts.gunPivot.forward; to.y = 0f; g.y = 0f;
                    return Vector3.Angle(g, to) < 2.5f;
                }
                case 2: return cam != null && cam.SightMode;
                case 3: return target == null || cam == null || Mathf.Abs(cam.ManualRange - Vector3.Distance(pl.transform.position, target.transform.position)) <= 100f || pl.spec.hasRangefinder;
                case 4: return target == null || target.lastPlayerHit > stepStart || target.destroyed;
                case 5: { var l = pl.AmmoLoadout; return l.Length < 2 || pl.ammoIndex == l[1]; }
                case 6: return !trackBroken || (!pl.TrackBroken(true) && !pl.TrackBroken(false));
                case 7: return Smoke.ChargesLeft(pl) < Smoke.Charges;
                case 8: return cam != null && cam.CommanderView;
                case 9: return TeamHud.MapOpen;
            }
            return false;
        }

        class Runner : MonoBehaviour
        {
            GUIStyle head, body, hint;
            void Update()
            {
                if (!On || Done) return;
                var pl = getPlayer != null ? getPlayer() : null;
                if (pl == null || pl.destroyed) return;
                if (Inp.Down(KeyCode.Return) || Inp.Down(KeyCode.KeypadEnter)) { Next(); return; }
                if (Time.time - stepStart > 0.6f && Check(pl)) Next();
            }

            void OnGUI()
            {
                if (!On || NetSync.Headless) return;
                var gm = GameManager.Instance;
                if (gm == null || !gm.InGame || TeamHud.MapOpen && Step != 9) return;
                float k = GameSettings.UiFactor;
                if (head == null)
                {
                    head = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, richText = true };
                    body = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = true };
                    hint = new GUIStyle(body) { fontStyle = FontStyle.Italic };
                    head.normal.textColor = new Color(1f, 0.75f, 0.3f); body.normal.textColor = Color.white; hint.normal.textColor = new Color(0.8f, 0.8f, 0.8f);
                }
                head.fontSize = Mathf.RoundToInt(22 * k); body.fontSize = Mathf.RoundToInt(17 * k); hint.fontSize = Mathf.RoundToInt(14 * k);
                float w = 760f * k, h = 150f * k, x = Screen.width / 2f - w / 2f, y = 60f * k;
                GUI.color = new Color(0f, 0f, 0f, 0.72f); GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture);
                // Fortschritt
                float pw = w * Mathf.Clamp01(Step / (float)Steps.Length);
                GUI.color = new Color(1f, 0.6f, 0.15f); GUI.DrawTexture(new Rect(x, y + h - 5f * k, pw, 5f * k), Texture2D.whiteTexture);
                GUI.color = Color.white;
                if (Done)
                {
                    GUI.Label(new Rect(x + 18 * k, y + 14 * k, w - 36 * k, 34 * k), "TUTORIAL GESCHAFFT!", head);
                    GUI.Label(new Rect(x + 18 * k, y + 54 * k, w - 36 * k, 80 * k), "Du kennst jetzt die wichtigsten Tasten. Im Hauptmenue (Esc) findest du die Spielmodi:\nWellen, Eroberung, Duell, Verteidigung - und den Mehrspieler.", body);
                    return;
                }
                var s = Steps[Step];
                bool flash = Time.time - doneFlash < 0.8f && Step > 0;
                GUI.Label(new Rect(x + 18 * k, y + 10 * k, w - 36 * k, 32 * k), $"TUTORIAL  {Step + 1}/{Steps.Length}:  {s.title}{(flash ? "   <color=#6f6>✓ geschafft</color>" : "")}", head);
                GUI.Label(new Rect(x + 18 * k, y + 44 * k, w - 36 * k, 60 * k), s.text, body);
                var pl = getPlayer != null ? getPlayer() : null;
                string extra = "";
                if (Step == 3 && pl != null && target != null) extra = $"   Ziel: {Vector3.Distance(pl.transform.position, target.transform.position):0} m";
                GUI.Label(new Rect(x + 18 * k, y + 104 * k, w - 36 * k, 40 * k), s.hint + extra + "   (Enter: ueberspringen)", hint);
                // Zielpanzer markieren
                var cam = Camera.main;
                if (target != null && cam != null && (Step == 1 || Step == 3 || Step == 4))
                {
                    Vector3 sp = cam.WorldToScreenPoint(target.transform.position + Vector3.up * 4f);
                    if (sp.z > 0f) { GUI.color = new Color(1f, 0.3f, 0.25f); GUI.Label(new Rect(sp.x - 60 * k, Screen.height - sp.y - 30 * k, 120 * k, 30 * k), "▼ ZIEL", head); GUI.color = Color.white; }
                }
            }
        }

        public static TankController Target => target;
        public static string BenchText => On ? (Done ? "fertig" : $"Schritt {Step + 1}/{Steps.Length} ({Steps[Step].title})") : "aus";
        /// <summary>Test: aktuellen Schritt automatisch erledigen lassen (wie mit Enter).</summary>
        public static void BenchNext() => Next();
        public static int StepCount => Steps.Length;
    }
}
