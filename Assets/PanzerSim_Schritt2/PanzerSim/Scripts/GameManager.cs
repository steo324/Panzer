using System.Collections.Generic;
using UnityEngine;

namespace PanzerSim
{
    /// <summary>
    /// Hauptmenue (Panzer + Karte waehlen, 3D-Vorschau), Spielstart, Pausemenue (Esc).
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        enum State { Menu, Playing, Paused }
        State state;

        /// <summary>Alle waehlbaren Panzer (Testgelaende: Aufreihung).</summary>
        public static TankSpec[] AllSpecs() { var l = new List<TankSpec>(); foreach (var f in Tanks) { var s = f(); if (!s.devOnly || GameSettings.DevMode) l.Add(s); } return l.ToArray(); }
        static readonly System.Func<TankSpec>[] Tanks =
            { () => TankLibrary.Tiger, () => TankLibrary.PanzerIV, () => TankLibrary.Sherman, () => TankLibrary.T34_85, () => TankLibrary.Wiesel, () => TankLibrary.PzH2000, () => TankLibrary.TigerII, () => TankLibrary.PanzerIII, () => TankLibrary.Panther,
              () => TankLibrary.KV1, () => TankLibrary.IS1, () => TankLibrary.IS2, () => TankLibrary.IS3, () => TankLibrary.T10, () => TankLibrary.T10M,
              () => TankLibrary.T34, () => TankLibrary.T34_85_44, () => TankLibrary.T44, () => TankLibrary.T44_100, () => TankLibrary.T54, () => TankLibrary.T55A,
              () => TankLibrary.Firefly, () => TankLibrary.Leopard2A6, () => TankLibrary.Leopard2_140, () => TankLibrary.Challenger2, () => TankLibrary.Hetzer, () => TankLibrary.Grant, () => TankLibrary.Gepard, () => TankLibrary.KV2, () => TankLibrary.Cromwell, () => TankLibrary.Churchill, () => TankLibrary.M10 };   // Reihenfolge = Panzernummer im Netz, nur hinten anfuegen
        readonly GameMap[] maps = { new PlainsMap(), new TestRangeMap(), new HillsMap(),   // Reihenfolge = Kartennummer (-map), nicht umsortieren
            new RealMap("HornBadMeinberg", "Horn-Bad Meinberg",
                "Echte Gegend, 5 x 5 km: Horn und Bad Meinberg mit Externsteinen am Teutoburger Wald. Gelaende aus dem amtlichen Hoehenmodell NRW (1 m genau), Strassen, Gebaeude, Waelder und Felder aus OpenStreetMap.",
                ("Externsteine", -2254f, -1358f)).WithProp("Modelle/GolfR32", 28f, -319f, 117f),   // Easter Egg: silberner Golf hinter der Werkstatt
            new TallandMap(), new FlandernMap() };   // 4 Talland, 5 Flandern

        int tankIndex, mapIndex;
        int nationTab = -1;   // Reiter in der Panzerauswahl (-1 = Nation des gewaehlten Panzers)
        // Spielmodus im Einzelspieler: 0 frei, 1 Wellen, 2 Eroberung (auch beim Hosten), 3 Duell, 4 Verteidigung, 5 Testflug
        int spMode;
        bool waveMode { get => spMode == 1; set => SetMode(1, value); }
        bool conquestMode { get => spMode == 2; set => SetMode(2, value); }
        bool duelMode { get => spMode == 3; set => SetMode(3, value); }
        bool defenseMode { get => spMode == 4; set => SetMode(4, value); }
        bool jetMode { get => spMode == 5; set => SetMode(5, value); }
        bool tutorialMode { get => spMode == 6; set => SetMode(6, value); }
        void SetMode(int m, bool on) { if (on) spMode = m; else if (spMode == m) spMode = 0; }
        /// <summary>Luftangriffe: KI-Flugzeuge greifen an (Einzelspieler, alle Modi ausser Testflug; gespeichert).</summary>
        bool airRaids { get => PlayerPrefs.GetInt("luftangriffe", 0) == 1; set { PlayerPrefs.SetInt("luftangriffe", value ? 1 : 0); PlayerPrefs.Save(); } }
        bool airRaidsBench;
        /// <summary>Bodenabwehr: Pak, Panzerfaust-Trupps, Minenfelder (Einzelspieler; gespeichert).</summary>
        bool groundThreats { get => PlayerPrefs.GetInt("bodenabwehr", 0) == 1; set { PlayerPrefs.SetInt("bodenabwehr", value ? 1 : 0); PlayerPrefs.Save(); } }
        bool groundBench;
        JetController jet;
        static readonly string[] NationNames = { "Deutschland", "USA", "UdSSR", "UK" };
        GameMap map;
        public GameMap CurrentMap => map;
        public bool InGame => state != State.Menu;
        Transform mapRoot;
        TankController player;
        public TankController Player => player;
        readonly List<TankController> targets = new List<TankController>();

        Camera cam;
        TankCamera tankCam;
        TankController preview;
        Transform stage;
        float orbit;
        static readonly Vector3 StagePos = new Vector3(0f, -2000f, 0f);

        public static GameManager Instance { get; private set; }
        public static TankSpec TankSpecByIndex(int i) => Tanks[Mathf.Clamp(i, 0, Tanks.Length - 1)]();
        public static int IndexOfSpec(TankSpec s) { for (int i = 0; i < Tanks.Length; i++) if (Tanks[i]().name == s.name) return i; return 0; }

        // ---- Mehrspieler ----
        bool netGame, connecting, autoFire;
        float connectStart, statusTimer;
        NetTank localNet;
        string ipText = "127.0.0.1", portText = NetSync.DefaultPort.ToString(), netMessage = "";
        bool relayBusy, viaRelay;
        string hostCode = "", codeText = "";

        void Awake() { Instance = this; }
        void ApplyTitleLate() => WindowTitle.Apply();

        void Start()
        {
            Time.fixedDeltaTime = 0.01f;
            Application.runInBackground = true;   // Mehrspieler: auch ohne Fokus weiterrechnen
            WindowTitle.Apply(); Invoke(nameof(ApplyTitleLate), 1.5f);   // Spielname im Fenstertitel
            if (!NetSync.Headless) Chat.Ensure();   // Chat im Mehrspieler (Enter)
            cam = Camera.main;
            tankCam = cam.GetComponent<TankCamera>();
            if (tankCam == null) tankCam = cam.gameObject.AddComponent<TankCamera>();
            if (cam.GetComponent<TeamHud>() == null) cam.gameObject.AddComponent<TeamHud>();   // Minikarte, Namen, Pings
            GameSettings.EnsureLoaded();
            if (Accounts.Required) { loginUser = PlayerPrefs.GetString("konto.name", ""); Accounts.TryRestore(); }   // Konto: letzte Sitzung wiederherstellen
            GameSettings.ApplyCamera(cam);

            // Startparameter: -server / -host / -connect <IP>  [-map n] [-tank n] [-port n] [-autofire]
            var args = System.Environment.GetCommandLineArgs();
            string Arg(string name) { int i = System.Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
            bool Has(string name) => System.Array.IndexOf(args, name) >= 0;
            if (int.TryParse(Arg("-map"), out int m)) mapIndex = Mathf.Clamp(m, 0, maps.Length - 1);
            if (int.TryParse(Arg("-tank"), out int t)) tankIndex = Mathf.Clamp(t, 0, Tanks.Length - 1);
            if (float.TryParse(Arg("-trackoutset"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float tro)) TankVisual.DebugTrackOutset = tro;
            if (ushort.TryParse(Arg("-port"), out ushort p)) portText = p.ToString();
            autoFire = Has("-autofire");
            ammoTestPending = Has("-ammodialog");   // Test: Munitionsfenster des gewaehlten Panzers oeffnen
            menuShot = Arg("-menushot");            // Test: Bild vom Menue (Unity-eigene Aufnahme)
            netShot = Arg("-netshot");              // Test: im Mehrspieler nach 15/35 s Bilder, nach 40 s beenden
            friendsOpen = Has("-openfriends");      // Test: Freunde-Fenster (Bild mit -menushot)
            if (Arg("-playername") != null) GameSettings.NameOverride = Arg("-playername");
            if (int.TryParse(Arg("-team"), out int tmo)) GameSettings.TeamOverride = Mathf.Clamp(tmo, 0, 1);
            NetSync.ServerName = Arg("-name") ?? $"Ballistik-Server ({System.Environment.MachineName})";
            if (Has("-server") || NetSync.Headless) { StartDedicatedServer(); return; }
            gameObject.AddComponent<GameUpdater>();   // neue Version auf GitHub? -> laden, neu starten
            LoadServerList();
            ShowMenu();
            if (Arg("-bench") != null)
            {
                var b = gameObject.AddComponent<Benchmark>();
                PlayerStats.TestMode = true;   // Tests veraendern die echte Statistik nicht
                if (int.TryParse(Arg("-tarn"), out int tarn)) Camo.Override = tarn;   // Test: Anstrich nur fuer diesen Start
                b.outDir = Arg("-bench");
                b.preset = int.TryParse(Arg("-preset"), out int bp) ? Mathf.Clamp(bp, 0, 3) : -1;
                TankController.BenchDrive = Has("-benchdrive");
                TankController.BenchMg = Has("-benchmg");
                TankCamera.BenchCmd = Has("-benchcmd");
                if (Has("-waves")) waveMode = true;   // Test: Wellen-Modus
                if (Has("-jet")) jetMode = true;      // Test: Testflug
                if (Has("-conquest")) conquestMode = true;   // Test: Eroberung
                if (Has("-duel")) duelMode = true;           // Test: Duell
                if (Has("-defense")) defenseMode = true;     // Test: Verteidigung
                if (Has("-air")) airRaidsBench = true;       // Test: Luftangriffe
                if (Has("-tutorial")) { tutorialMode = true; mapIndex = 1; }   // Test: Tutorial
                if (Has("-ground")) groundBench = true;       // Test: Bodenabwehr
                if (int.TryParse(Arg("-tageszeit"), out int tod)) GameSettings.TimeOfDay = Mathf.Clamp(tod, 0, 4);   // Test: Tageszeit fuer Bilder
                if (int.TryParse(Arg("-wetter"), out int wet)) Weather.Override = wet;   // Test: Wetter 0-3
                TankCamera.BenchSight = Has("-benchsight");
                TankCamera.BenchThermal = Has("-benchthermal");
                TankCamera.BenchArty = Has("-bencharty");
                if (float.TryParse(Arg("-benchyaw"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float by)) BenchYaw = by;
                return;
            }
            if (Has("-host")) StartHostGame();
            else if (Arg("-code") != null) StartJoinCode(Arg("-code"));
            else if (Arg("-lobbyjoin") != null) LobbyJoin(Arg("-lobbyjoin"));
            else if (Arg("-connect") != null) { ipText = Arg("-connect"); StartJoin(); }
        }

        ushort Port => ushort.TryParse(portText, out ushort p) ? p : NetSync.DefaultPort;

        /// <summary>Karte bauen (bei jedem Spieler gleich, feste Zufallszahl).</summary>
        void BuildMap(int index)
        {
            if (preview != null) Destroy(preview.gameObject);
            if (stage != null) stage.gameObject.SetActive(false);
            if (mapRoot != null) Destroy(mapRoot.gameObject);
            mapIndex = index;
            map = maps[index];
            mapRoot = new GameObject("Karte: " + map.Name).transform;
            Ruins.Clear();
            map.Build(mapRoot);
            GroundTracks.Create(mapRoot, map);   // Kettenspuren je nach Untergrund
            GroundEffect.OnMapBuilt(map, mapRoot);   // Wasserflaechen fuer Furten
            RenderSettings.fog = map.Fog && !NetSync.Headless;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.72f, 0.78f, 0.84f);
            RenderSettings.fogStartDistance = map.FogStart;
            RenderSettings.fogEndDistance = map.FogEnd;
            if (!NetSync.Headless) Visuals.OnMapBuilt(map.GroundY(0f, 0f), map.Fog ? 1f : 0.4f);   // Hoehennebel, Spiegelung
            Weather.Apply(Weather.Setting);   // Wetter der Runde (Optik, Sichtweite)
        }

        void EnterPlaying()
        {
            PlayerStats.OnRound();
            RangeLog.Lines.Clear();
            TankController.ViewMode = 0;
            state = State.Playing;
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        // ================= Mehrspieler-Ablauf =================
        /// <summary>Hosten: zuerst ueber Unity Relay (Beitrittscode, geht ohne Portfreigabe), sonst klassisch ueber Port 7777.</summary>
        async void StartHostGame()
        {
            if (relayBusy) return;
            netMessage = ""; hostCode = ""; relayBusy = true;
            string code = null, relayError = null;
            try { code = await RelayConnect.Host(NetSync.MaxPlayers - 1); }
            catch (System.Exception e) { relayError = RelayConnect.Explain(e); }
            relayBusy = false;
            if (this == null || state != State.Menu) return;
            BuildMap(mapIndex);
            NetSync.GameMode = conquestMode ? NetSync.ModeConquest : NetSync.ModeFree;
            if (conquestMode) Conquest.BeginServer(map);
            bool ok = code != null ? NetSync.StartHostRelay(tankIndex, mapIndex) : NetSync.StartHost(tankIndex, mapIndex, Port);
            if (!ok) { netMessage = NetSync.LastError; ShowMenu(); return; }
            netGame = true;
            EnterPlaying();
            if (code != null)
            {
                hostCode = code;
                Debug.Log("[Netz] Beitrittscode: " + code);
                RangeLog.AddLocal($"Spiel gehostet. Beitrittscode: {code}  (steht oben im Bild; Freunde: Serverliste -> Code eingeben)");
            }
            else
                RangeLog.AddLocal($"{relayError} Gehostet auf Port {Port} - nur Heimnetz/Tailscale koennen beitreten.");
        }

        void StartJoin()
        {
            netMessage = ""; viaRelay = false;
            if (!NetSync.StartClient(tankIndex, ipText.Trim(), Port)) { netMessage = NetSync.LastError; return; }
            netGame = true;
            connecting = true;
            connectStart = Time.unscaledTime;
        }

        /// <summary>Beitreten mit Beitrittscode (Unity Relay).</summary>
        async void StartJoinCode(string code)
        {
            code = (code ?? "").Trim().ToUpperInvariant();
            if (relayBusy || code.Length == 0) return;
            netMessage = ""; relayBusy = true; listOpen = false;
            try { await RelayConnect.Join(code); }
            catch (System.Exception e) { relayBusy = false; netMessage = RelayConnect.Explain(e); return; }
            relayBusy = false;
            if (this == null || state != State.Menu) return;
            viaRelay = true; ipText = code;
            if (!NetSync.StartClientRelay(tankIndex)) { netMessage = NetSync.LastError; return; }
            netGame = true;
            connecting = true;
            connectStart = Time.unscaledTime;
        }

        /// <summary>Test (-lobbyjoin Name): Server mit diesem Namen in der Internetliste suchen und beitreten.</summary>
        async void LobbyJoin(string serverName)
        {
            for (int i = 0; i < 10; i++)
            {
                var list = await LobbyListing.Query();
                if (list != null)
                    foreach (var e in list)
                        if (e.info.name == serverName) { Debug.Log($"[Netz] Internetliste: '{e.info.name}' gefunden ({list.Count} Server)"); StartJoinCode(e.info.code); return; }
                await System.Threading.Tasks.Task.Delay(3000);
            }
            Debug.LogWarning("[Netz] Internetliste: Server nicht gefunden: " + serverName);
        }

        string ConnectTarget => viaRelay ? $"Code {ipText}" : $"{ipText}:{Port}";

        /// <summary>Client: Server hat die Spielrunde geschickt -> Karte bauen und los.</summary>
        public void BeginClientGame(int mapIdx, int mode = 0)
        {
            connecting = false;
            BuildMap(Mathf.Clamp(mapIdx, 0, maps.Length - 1));
            if (mode == NetSync.ModeConquest) Conquest.BeginClient(map);
            EnterPlaying();
            RangeLog.AddLocal($"Verbunden mit {ConnectTarget}");
        }

        bool serverRunning;

        /// <summary>
        /// Dedizierter Server: zuerst ueber Unity Relay + oeffentlicher Eintrag (Unity Lobby) - dann finden ihn alle
        /// in der Serverliste, ohne Tailscale/Portfreigabe. Klappt das nicht (offline, -norelay): direkt ueber Port.
        /// </summary>
        async void StartDedicatedServer()
        {
            Application.targetFrameRate = 60;   // sonst rechnet der Server ohne Pause mit voller CPU-Last
            BuildMap(mapIndex);
            // -mode eroberung (oder 1): Eroberung mit KI-Auffuellung statt freiem Spiel
            string modeArg = null; { var a = System.Environment.GetCommandLineArgs(); int mi = System.Array.IndexOf(a, "-mode"); if (mi >= 0 && mi + 1 < a.Length) modeArg = a[mi + 1].ToLowerInvariant(); }
            NetSync.GameMode = modeArg == "eroberung" || modeArg == "conquest" || modeArg == "1" ? NetSync.ModeConquest : NetSync.ModeFree;
            if (NetSync.GameMode == NetSync.ModeConquest) Conquest.BeginServer(map);
            string code = null;
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-norelay") < 0)
            {
                try { code = await RelayConnect.Host(NetSync.MaxPlayers); }
                catch (System.Exception e) { Debug.LogWarning("[Server] Relay nicht verfuegbar, starte direkt ueber Port: " + RelayConnect.Explain(e)); }
            }
            bool ok = code != null ? NetSync.StartServerRelay(mapIndex, code) : NetSync.StartServer(mapIndex, Port);
            if (!ok) { Debug.LogError("[Server] " + NetSync.LastError); Application.Quit(1); return; }
            netGame = true;
            state = State.Playing;
            serverRunning = true;
            Debug.Log(code != null
                ? $"[Server] laeuft ueber Unity Relay (Code {code}): Karte '{map.Name}', Version {GameVersion.Current}. Beenden mit Strg+C."
                : $"[Server] laeuft: Karte '{map.Name}', Port {Port}, Version {GameVersion.Current}. Beenden mit Strg+C.");
            if (code != null) await LobbyListing.Publish(NetSync.ServerName, map.Name, code, NetSync.MaxPlayers);
            gameObject.AddComponent<ServerUpdater>();   // neue Version auf GitHub -> neu starten, sobald leer
        }

        public void ServerSpawnTargets()
        {
            if (map == null) return;
            foreach (var s in map.Targets())
                NetSync.SpawnTargetTank(IndexOfSpec(s.spec), new Vector3(s.x, map.GroundY(s.x, s.z) + 0.4f, s.z), s.yaw);
        }

        /// <summary>Spawnpunkte nebeneinander (14 m Abstand) am Startpunkt der Karte.</summary>
        public void SpawnPoint(int i, int team, out Vector3 pos, out float yaw)
        {
            if (Conquest.On) { Conquest.SpawnPoint(team, i, out pos, out yaw); return; }
            TeamStart(team, out Vector2 p, out yaw);
            Vector3 side = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            int slot = i % 8;
            float off = (slot % 2 == 0 ? 1 : -1) * ((slot + 1) / 2) * 14f;
            Vector3 xz = new Vector3(p.x, 0f, p.y) + side * off;
            pos = new Vector3(xz.x, (map != null ? map.GroundY(xz.x, xz.z) : 0f) + 0.4f, xz.z);
        }

        /// <summary>Startplatz je Team: Blau am Startpunkt der Karte, Rot gegenueber (bzw. am letzten Startpunkt der Karte).</summary>
        public void TeamStart(int team, out Vector2 p, out float yaw)
        {
            yaw = map != null ? map.PlayerYaw : 0f;
            p = map != null ? map.PlayerXZ : Vector2.zero;
            if (team != 1 || map == null) return;
            var sp = map.SpawnPoints;
            if (sp != null && sp.Count > 1) { p = sp[sp.Count - 1].xz; yaw = sp[sp.Count - 1].yaw; }
            else { p = -p; yaw += 180f; }
        }

        public void OnNetTankSpawned(NetTank nt)
        {
            if (!nt.IsLocalPlayer) return;
            localNet = nt;
            player = nt.tc;
            player.autoFire = autoFire;
            tankCam.target = player;
            if (map != null && map.SpawnSelect) OpenSpawnSelect();
        }

        /// <summary>Startpunkt auf der Karte waehlen (grosse Karten). Einzelspieler: Welt steht so lange.</summary>
        void OpenSpawnSelect()
        {
            if (map == null || !map.SpawnSelect || map.Overview == null) return;
            if (!benchSpawnSelect && System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-bench") >= 0) return;   // Leistungstest: keine Auswahl
            if (!netGame) Time.timeScale = 0f;
            SpawnSelect.Show(map, (p, yaw) =>
            {
                Time.timeScale = 1f;
                if (player != null && !player.destroyed) player.Teleport(new Vector3(p.x, map.GroundY(p.x, p.y) + 0.6f, p.y), yaw);
                RangeLog.AddLocal($"Start: {p.x / 1000f:0.0} / {p.y / 1000f:0.0} km");
            });
        }

        public void OnNetTankDespawned(NetTank nt)
        {
            if (nt != localNet) return;
            localNet = null;
            player = null;
            if (tankCam != null) tankCam.target = null;
        }

        /// <summary>Verbindung weg (Server beendet, Netzwerkfehler): zurueck ins Menue.</summary>
        public void OnNetworkEnded()
        {
            if (!netGame) return;
            netMessage = NetSync.LastError;
            ShowMenu();
        }

        // ================= Ablauf =================
        void ShowMenu()
        {
            PlayerStats.SaveSoon(true);
            if (netGame || NetSync.Active)
            {
                NetSync.Stop();
                netGame = false; connecting = false; localNet = null; hostCode = "";
            }
            ClearGame();
            state = State.Menu;
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            BuildPreview();
        }

        void BuildPreview()
        {
            Visuals.MenuMode();   // kein Hoehennebel am Podest
            Weather.Apply(Weather.Clear);   // Podest: kein Regen/Schnee
            if (stage == null)
            {
                stage = new GameObject("Menue-Vorschau").transform;
                stage.position = StagePos;
                var floor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                floor.name = "Podest";
                floor.transform.SetParent(stage, false);
                floor.transform.localPosition = new Vector3(0f, -0.05f, 0f);
                floor.transform.localScale = new Vector3(16f, 0.05f, 16f);
                floor.GetComponent<Renderer>().sharedMaterial = GameMap.Mat(new Color(0.18f, 0.18f, 0.17f));
                // Der Zylinder bekommt von Unity einen Kapsel-Collider - so flach wird daraus eine Kugel mit 8 m Radius:
                // die Bodenstrahlen der Laufrollen starten darin, finden nichts und die Ketten sinken ins Podest. Flache Kiste statt dessen.
                Destroy(floor.GetComponent<Collider>());
                floor.AddComponent<BoxCollider>().size = new Vector3(1f, 2f, 1f);
            }
            stage.gameObject.SetActive(true);
            if (preview != null) Destroy(preview.gameObject);
            preview = TankBuilder.Build(Tanks[tankIndex](), StagePos, Quaternion.Euler(0f, 210f, 0f), false);
            Camo.Apply(preview, Camo.For(preview.spec));
            preview.rb.isKinematic = true;
        }

        public void BenchStart() => StartGame();
        /// <summary>Test: zurueck ins Menue und Statistik/Rangliste oeffnen.</summary>
        public void BenchOpenStats() { ShowMenu(); statsOpen = true; PlayerStats.LoadRanking(); }
        /// <summary>Leistungstest (-benchrestart): Runde verlassen und neu starten (wie Menue -> Spielen).</summary>
        public void BenchRestart() { ClearGame(); state = State.Menu; StartGame(); }
        bool benchSpawnSelect;
        /// <summary>Leistungstest (-benchspawn): Startpunkt-Auswahl oeffnen (fuer ein Bild).</summary>
        public void BenchSpawnSelect() { benchSpawnSelect = true; OpenSpawnSelect(); benchSpawnSelect = false; }
        public TankController BenchPlayer => player;
        /// <summary>Leistungstest: Panzer um diesen Winkel gedreht starten (-benchyaw), fuer andere Blickrichtungen.</summary>
        public static float BenchYaw;

        void StartGame()
        {
            if (jetMode && !netGame) { StartJetGame(); return; }
            if (tutorialMode && !netGame)
            {
                BuildMap(mapIndex);
                AirRaid.Stop(); GroundThreats.Stop(); WaveMode.Stop(); Conquest.Stop();
                SpawnPlayer(); SpawnTargets();
                Tutorial.Begin(map, () => player);
                EnterPlaying();
                return;
            }
            Tutorial.Stop();
            BuildMap(mapIndex);
            if ((airRaids || airRaidsBench) && !netGame) AirRaid.Begin(map, () => player); else AirRaid.Stop();
            if ((groundThreats || groundBench) && !netGame && !duelMode) { TeamStart(GameSettings.Team, out Vector2 gs, out float gy); TeamStart(1 - GameSettings.Team, out Vector2 go2, out _); if ((go2 - gs).magnitude > 300f) gy = Mathf.Atan2(go2.x - gs.x, go2.y - gs.y) * Mathf.Rad2Deg; else if (gs.magnitude > 300f) gy = Mathf.Atan2(-gs.x, -gs.y) * Mathf.Rad2Deg; GroundThreats.Begin(map, gs, gy, GameSettings.Team == 0 ? 1 : 0); } else GroundThreats.Stop();
            if (conquestMode)
            {
                foreach (var t in targets) if (t != null) Destroy(t.gameObject);
                targets.Clear(); WaveMode.Stop();
                Conquest.BeginOffline(map, () => player);   // zuerst: legt die Startplaetze fest
                SpawnPlayer();
                EnterPlaying();
                return;
            }
            Conquest.Stop(); DuelMode.Stop(); DefenseMode.Stop();
            if (duelMode)
            {
                foreach (var t in targets) if (t != null) Destroy(t.gameObject);
                targets.Clear(); WaveMode.Stop();
                DuelMode.Begin(map, () => Tanks[tankIndex](), PlacePlayer);   // setzt Spieler und Gegner selbst
                EnterPlaying();
                return;
            }
            SpawnPlayer();
            if (defenseMode) { foreach (var t in targets) if (t != null) Destroy(t.gameObject); targets.Clear(); WaveMode.Stop(); StartDefense(); EnterPlaying(); return; }
            if (waveMode) { foreach (var t in targets) if (t != null) Destroy(t.gameObject); targets.Clear(); WaveMode.Begin(map, () => player); }
            else { WaveMode.Stop(); SpawnTargets(); }
            EnterPlaying();
            OpenSpawnSelect();
        }

        /// <summary>Testflug: Karte, Zielpanzer, Jet in der Luft; die Panzer-Kamera ruht (der Jet fuehrt die Kamera selbst).</summary>
        void StartJetGame()
        {
            BuildMap(mapIndex);
            WaveMode.Stop();
            if (player != null) Destroy(player.gameObject);
            player = null;
            SpawnTargets();
            if (tankCam != null) { tankCam.target = null; tankCam.enabled = false; }
            if (jet != null) Destroy(jet.gameObject);
            jet = JetController.Spawn(map);
            EnterPlaying();
        }

        void SpawnPlayer()
        {
            TeamStart(GameSettings.Team, out Vector2 p, out float yaw0);
            var pos = new Vector3(p.x, map.GroundY(p.x, p.y) + 0.4f, p.y);
            if (Conquest.On) Conquest.SpawnPoint(GameSettings.Team, 0, out pos, out yaw0);
            PlacePlayer(pos, yaw0 + BenchYaw);
        }

        /// <summary>Verteidigung (neu) starten, eigener Panzer in die Stellung.</summary>
        void StartDefense()
        {
            DefenseMode.Begin(map, () => player);
            DefenseMode.RespawnPoint(out Vector3 rp, out float ry);
            PlacePlayer(rp, ry);
        }

        /// <summary>Eigenen Panzer (neu) an diese Stelle setzen (Spielmodi: Duell-Runde, Neustart in der Stellung).</summary>
        public TankController PlacePlayer(Vector3 pos, float yaw)
        {
            if (player != null) Destroy(player.gameObject);
            player = TankBuilder.Build(Tanks[tankIndex](), pos, Quaternion.Euler(0f, yaw, 0f), true);
            Camo.Apply(player, Camo.For(player.spec));
            player.team = GameSettings.Team; player.playerName = GameSettings.PlayerName;
            TankController.LocalTeam = player.team;
            player.autoFire = autoFire;
            tankCam.target = player;
            return player;
        }

        void SpawnTargets()
        {
            foreach (var t in targets) if (t != null) Destroy(t.gameObject);
            targets.Clear();
            foreach (var s in map.Targets())
            {
                var pos = new Vector3(s.x, map.GroundY(s.x, s.z) + 0.4f, s.z);
                targets.Add(TankBuilder.Build(s.spec, pos, Quaternion.Euler(0f, s.yaw, 0f), false));
            }
        }

        void ClearGame()
        {
            // Netzwerk-Objekte raeumt Netcode beim Trennen selbst ab; hier nur die gebauten Panzer entfernen
            foreach (var nt in FindObjectsByType<NetTank>(FindObjectsSortMode.None))
                if (nt.tc != null) { Destroy(nt.tc.gameObject); nt.tc = null; }
            if (player != null) Destroy(player.gameObject);
            foreach (var t in targets) if (t != null) Destroy(t.gameObject);
            targets.Clear();
            if (mapRoot != null) Destroy(mapRoot.gameObject);
            if (jet != null) { Destroy(jet.gameObject); jet = null; }
            if (tankCam != null) tankCam.enabled = true;
            if (tankCam != null) tankCam.target = null;
            foreach (var sh in FindObjectsByType<Shell>(FindObjectsSortMode.None)) Destroy(sh.gameObject);
            foreach (var go in FindObjectsByType<GameObject>(FindObjectsSortMode.None))
                if (go.name == "Treffer" || go.name == "Splitter") Destroy(go);
            RenderSettings.fog = false;
            RangeLog.Lines.Clear();
            WaveMode.Stop();
            Conquest.Stop();
            DuelMode.Stop();
            DefenseMode.Stop();
            AirRaid.Stop();
            GroundThreats.Stop();
            Smoke.Clear();
            Tutorial.Stop();
            Chat.Clear();
            ArtyStrike.Reset();
        }

        // ================= Eingabe =================
        void Update()
        {
            if (ammoTestPending && Time.realtimeSinceStartup > 4f) { ammoTestPending = false; OpenAmmoTest(); }
            if (menuShot != null && Time.realtimeSinceStartup > 6f) { ScreenCapture.CaptureScreenshot(menuShot); menuShot = null; }
            if (!NetSync.Headless)
            {
                // Statistik: Fahrzeit je Panzer, regelmaessig speichern
                PlayerStats.Tick(Time.unscaledDeltaTime);
                Friends.Tick(Time.unscaledDeltaTime, CurrentJoinCode, map != null ? map.Name : "Mehrspieler");
                if (state == State.Playing && player != null && !player.destroyed) { statDrive += Time.deltaTime; if (statDrive >= 5f) { PlayerStats.Drive(player.spec.name, statDrive); statDrive = 0f; } }
            }
            if (netShot != null && state != State.Menu)
            {
                float t0 = netShotT; netShotT += Time.unscaledDeltaTime;
                if (t0 < 10f && netShotT >= 10f) Chat.BenchSend("Hallo aus dem Test (" + GameSettings.PlayerName + ")");
                if (t0 < 30f && netShotT >= 30f) Debug.Log("NETSHOT-CHAT: " + Chat.Count + " Nachrichten, letzte: " + Chat.LastText);
                if (t0 < 15f && netShotT >= 15f) { System.IO.Directory.CreateDirectory(netShot); ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(netShot, "netz_1.png")); }
                if (t0 < 25f && netShotT >= 25f && player != null) TeamHud.ToggleMap(player, cam);
                if (t0 < 27f && netShotT >= 27f) ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(netShot, "netz_karte.png"));
                if (t0 < 28f && netShotT >= 28f) TeamHud.CloseMap();
                if (t0 < 35f && netShotT >= 35f) ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(netShot, "netz_2.png"));
                if (t0 < 36f && netShotT >= 36f) Debug.Log("NETSHOT: Eroberung " + (Conquest.On ? Conquest.BenchText : "aus") + ", Panzer " + FindObjectsByType<TankController>(FindObjectsSortMode.None).Length);
                if (netShotT >= 40f) Application.Quit();
            }
            // Konto: gesperrt / Timeout mitten im Spiel -> zurueck zur Anmeldung
            if (Accounts.Required)
            {
                Accounts.Tick(Time.unscaledDeltaTime);
                if (Accounts.Kicked) { Accounts.Kicked = false; accountsOpen = false; settingsOpen = false; if (state != State.Menu) ShowMenu(); }
            }
            // Server/Host: Angaben fuer die Serverliste aktuell halten
            if (NetSync.IsServer && map != null)
            {
                queryTimer -= Time.unscaledDeltaTime;
                if (queryTimer <= 0f) { queryTimer = 1f; NetSync.UpdateQueryInfo(Conquest.On ? map.Name + " (Eroberung)" : map.Name, Port); }
                LobbyListing.Tick();
            }
            // Dedizierter Server: Netzwerk weg (z. B. Relay-Verbindung abgerissen) -> beenden, systemd startet neu
            if (serverRunning && !NetSync.Active)
            {
                serverRunning = false;
                Debug.LogError("[Server] Netzwerk beendet - Neustart.");
                Application.Quit(2);
            }
            if (listOpen) UpdateServerList();
            if (NetSync.Headless)
            {
                // Dedizierter Server: alle 30 s Status ins Log
                statusTimer -= Time.unscaledDeltaTime;
                if (statusTimer <= 0f && NetSync.NM != null)
                {
                    statusTimer = 30f;
                    Debug.Log($"[Server] {NetSync.NM.ConnectedClientsIds.Count} Spieler verbunden, {FindObjectsByType<NetTank>(FindObjectsSortMode.None).Length} Panzer" + (Conquest.On ? ", Eroberung: " + Conquest.BenchText : ""));
                }
                return;
            }
            if (connecting && Time.unscaledTime - connectStart > 15f)
            {
                NetSync.LastError = $"Keine Antwort von {ipText}:{Port} (Server an? Firewall/Port 7777 UDP offen?)";
                OnNetworkEnded();
            }
            if (state == State.Menu)
            {
                // Kamera kreist langsam um den Vorschau-Panzer
                orbit += Time.unscaledDeltaTime * 12f;
                Vector3 c = StagePos + Vector3.up * 1.4f;
                Quaternion q = Quaternion.Euler(12f, orbit, 0f);
                cam.transform.position = c - q * Vector3.forward * 10.5f;
                cam.transform.rotation = q;
                cam.fieldOfView = 50f;
                if (settingsOpen && Inp.Down(KeyCode.Escape)) CloseSettings();
                return;
            }

            if (SpawnSelect.IsOpen)
            {
                if (Inp.Down(KeyCode.Escape)) { SpawnSelect.Cancel(); Time.timeScale = 1f; }
                return;
            }
            if (quitAsk) { if (Inp.Down(KeyCode.Escape)) quitAsk = false; }   // Rueckfrage offen: Esc = Nein, sonst nichts
            else if (Inp.Down(KeyCode.Escape))
            {
                if (settingsOpen) CloseSettings();
                else if (state == State.Playing && (TeamHud.MapOpen || ArtilleryMode.Active)) { ArtilleryMode.Close(); TeamHud.CloseMap(); }   // Karte zu statt Pause
                else if (state == State.Playing) Pause(true);
                else if (state == State.Paused) Pause(false);
            }
            if (state != State.Playing) return;

            if (Inp.Down(KeyCode.N) && jet != null)
            {
                // Testflug: neuer Jet und neue Ziele
                Destroy(jet.gameObject);
                jet = JetController.Spawn(map);
                SpawnTargets();
                RangeLog.Lines.Clear();
            }
            else if (Inp.Down(KeyCode.N) && netGame)
            {
                // Mehrspieler: neuer Panzer nur, wenn der eigene zerstoert ist (Server erzeugt ihn)
                if (localNet != null && (player == null || player.destroyed)) localNet.RequestRespawn();
            }
            else if (Inp.Down(KeyCode.N) && DuelMode.On)
            {
                if (DuelMode.MatchOver) { DuelMode.Restart(); RangeLog.Lines.Clear(); }   // sonst laufen die Runden von selbst
            }
            else if (Inp.Down(KeyCode.N) && DefenseMode.On)
            {
                if (DefenseMode.Over) { StartDefense(); RangeLog.Lines.Clear(); }
                else if ((player == null || player.destroyed) && DefenseMode.CanRespawn) { DefenseMode.RespawnPoint(out Vector3 rp, out float ry); PlacePlayer(rp, ry); }
            }
            else if (Inp.Down(KeyCode.N) && Conquest.On)
            {
                // Eroberung: nach Rundenende neue Runde, sonst neuer Panzer am Startplatz (kostet ein Ticket, das der Abschuss schon gekostet hat)
                if (Conquest.Winner >= 0) { Conquest.RestartOffline(); SpawnPlayer(); RangeLog.Lines.Clear(); }
                else if ((player == null || player.destroyed) && Conquest.Tickets[GameSettings.Team] > 0) SpawnPlayer();
            }
            else if (Inp.Down(KeyCode.N) && WaveMode.On)
            {
                // Wellen-Modus: N nur nach dem Ende (eigener Panzer ausgeschaltet) - dann neues Spiel ab Welle 1
                if (player == null || player.destroyed)
                {
                    SpawnPlayer();
                    WaveMode.Restart();
                    RangeLog.Lines.Clear();
                    OpenSpawnSelect();
                }
            }
            else if (Inp.Down(KeyCode.N))
            {
                bool fresh = player == null || player.destroyed;
                if (fresh) SpawnPlayer();
                SpawnTargets();
                RangeLog.Lines.Clear();
                if (fresh) OpenSpawnSelect();
                foreach (var go in FindObjectsByType<GameObject>(FindObjectsSortMode.None))
                    if (go.name == "Treffer") Destroy(go);
            }
            if (Inp.Down(KeyCode.T) && player != null) player.ResetUpright();
            if (Inp.Down(KeyCode.U) && player != null && map.RampSpawn.HasValue) player.Teleport(map.RampSpawn.Value, 0f);
        }

        void Pause(bool on)
        {
            state = on ? State.Paused : State.Playing;
            Time.timeScale = on && !netGame ? 0f : 1f;   // im Mehrspieler laeuft die Welt weiter
            Cursor.lockState = on ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = on;
        }

        // ================= Oberflaeche =================
        GUIStyle title, sub, panel, head, text, btn, btnSel, big, small;
        Texture2D texPanel, texBtn, texBtnHover, texSel, texBig, texBigHover, texShade;

        static Texture2D Tex(Color c)
        {
            var t = new Texture2D(1, 1);
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        void InitStyles()
        {
            if (title != null) return;
            Color orange = new Color(1f, 0.55f, 0.15f);
            texPanel = Tex(new Color(0.08f, 0.09f, 0.10f, 0.88f));
            texBtn = Tex(new Color(0.18f, 0.19f, 0.20f, 0.95f));
            texBtnHover = Tex(new Color(0.26f, 0.27f, 0.28f, 0.95f));
            texSel = Tex(new Color(0.75f, 0.38f, 0.08f, 0.95f));
            texBig = Tex(new Color(0.85f, 0.42f, 0.08f, 1f));
            texBigHover = Tex(new Color(1f, 0.55f, 0.15f, 1f));
            texShade = Tex(new Color(0f, 0f, 0f, 0.55f));

            title = new GUIStyle(GUI.skin.label) { fontSize = 46, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            title.normal.textColor = Color.white;
            sub = new GUIStyle(title) { fontSize = 18, fontStyle = FontStyle.Normal };
            sub.normal.textColor = orange;
            panel = new GUIStyle(GUI.skin.box) { padding = new RectOffset(18, 18, 14, 14) };
            panel.normal.background = texPanel;
            head = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
            head.normal.textColor = orange;
            text = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true, richText = true };
            text.normal.textColor = new Color(0.88f, 0.88f, 0.86f);
            small = new GUIStyle(text) { fontSize = 13 };
            small.normal.textColor = new Color(0.65f, 0.65f, 0.63f);
            btn = new GUIStyle(GUI.skin.button) { fontSize = 17, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(14, 10, 6, 6), richText = true };
            btn.normal.background = texBtn; btn.hover.background = texBtnHover; btn.active.background = texSel;
            btn.normal.textColor = btn.hover.textColor = btn.active.textColor = Color.white;
            btnSel = new GUIStyle(btn) { fontStyle = FontStyle.Bold };
            btnSel.normal.background = btnSel.hover.background = texSel;
            big = new GUIStyle(btn) { fontSize = 26, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            big.normal.background = texBig; big.hover.background = texBigHover;
        }

        void OnGUI()
        {
            if (NetSync.Headless) return;
            if (connecting)
            {
                InitStyles();
                float sc = Screen.height / 1080f;
                GUI.matrix = Matrix4x4.Scale(new Vector3(sc, sc, 1f));
                float w = Screen.width / sc;
                GUI.Box(new Rect(w / 2f - 260, 460, 520, 160), GUIContent.none, panel);
                GUI.Label(new Rect(w / 2f - 230, 480, 460, 40), $"Verbinde mit {ConnectTarget} ...", head);
                if (GUI.Button(new Rect(w / 2f - 120, 550, 240, 50), "Abbrechen", btn)) { NetSync.LastError = ""; netMessage = ""; ShowMenu(); }
                GUI.matrix = Matrix4x4.identity;
                return;
            }
            if (relayBusy)
            {
                InitStyles();
                float sc = Screen.height / 1080f;
                GUI.matrix = Matrix4x4.Scale(new Vector3(sc, sc, 1f));
                float w = Screen.width / sc;
                GUI.Box(new Rect(w / 2f - 260, 470, 520, 100), GUIContent.none, panel);
                GUI.Label(new Rect(w / 2f - 230, 495, 460, 40), "Online-Verbindung wird aufgebaut ...", head);
                GUI.matrix = Matrix4x4.identity;
                return;
            }
            if (netGame && hostCode.Length > 0)
            {
                // Beitrittscode fuer Freunde immer oben sichtbar
                InitStyles();
                float sc = Screen.height / 1080f;
                GUI.matrix = Matrix4x4.Scale(new Vector3(sc, sc, 1f));
                float w = Screen.width / sc;
                GUI.Box(new Rect(w / 2f - 170, 8, 340, 40), GUIContent.none, panel);
                GUI.Label(new Rect(w / 2f - 160, 12, 320, 32), $"Beitrittscode:  <b><color=#fd6>{hostCode}</color></b>", text);
                GUI.matrix = Matrix4x4.identity;
            }
            if (state == State.Playing) return;
            InitStyles();
            // Alles fuer 1920x1080 auslegen und skalieren
            float scale = Screen.height / 1080f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float W = Screen.width / scale, H = 1080f;

            if (quitAsk) DrawQuitAsk(W, H);   // "Wirklich beenden?" liegt ueber allem
            else if (Accounts.Required && !Accounts.LoggedIn && state == State.Menu) DrawLogin(W, H);   // ohne Konto kein Spiel
            else if (accountsOpen) DrawAccountList(W, H);
            else if (statsOpen && state == State.Menu) DrawStats(W, H);
            else if (friendsOpen && state == State.Menu) DrawFriends(W, H);
            else if (ammoOpen && state == State.Menu) DrawAmmo(W, H);
            else if (settingsOpen) DrawSettings(W, H);
            else if (state == State.Menu) DrawMenu(W, H);
            else DrawPause(W, H);
            GUI.matrix = Matrix4x4.identity;
        }

        void DrawMenu(float W, float H)
        {
            if (listOpen) { DrawServerList(W, H); return; }   // sonst nimmt das Menue darunter die Klicks
            GUI.Label(new Rect(60, 40, 1100, 60), "BALLISTIK TANK FRONTS", title);
            GUI.Label(new Rect(64, 100, 1100, 30), "von Ballistik Studios  ·  Panzer im Zweiten Weltkrieg und danach  ·  Echte Ballistik", sub);

            // ---- Panzer ----
            var left = new Rect(60, 160, 430, 760);
            GUI.Box(left, GUIContent.none, panel);
            GUILayout.BeginArea(new Rect(left.x + 18, left.y + 14, left.width - 36, left.height - 28));
            GUILayout.Label("PANZER", head);
            // Nationen-Reiter: nur die Panzer dieser Nation zeigen
            if (nationTab < 0) nationTab = (int)Tanks[tankIndex]().nation;
            GUILayout.BeginHorizontal();
            for (int n = 0; n < NationNames.Length; n++)
                if (GUILayout.Button(NationNames[n], n == nationTab ? btnSel : btn, GUILayout.Height(36)) && n != nationTab)
                {
                    nationTab = n;
                    if ((int)Tanks[tankIndex]().nation != n)
                        for (int i = 0; i < Tanks.Length; i++)
                        {
                            var s = Tanks[i]();
                            if ((int)s.nation == n && (!s.devOnly || GameSettings.DevMode)) { tankIndex = i; BuildPreview(); break; }
                        }
                }
            GUILayout.EndHorizontal();
            GUILayout.Space(6);
            // zwei Spalten, damit alle Panzer Platz haben
            var shown = new System.Collections.Generic.List<int>();
            for (int i = 0; i < Tanks.Length; i++)
            {
                var s = Tanks[i]();
                if ((int)s.nation == nationTab && (!s.devOnly || GameSettings.DevMode)) shown.Add(i);   // Test-Fahrzeuge nur im Entwickler-Modus
            }
            for (int k = 0; k < shown.Count; k += 2)
            {
                GUILayout.BeginHorizontal();
                for (int j = k; j < Mathf.Min(k + 2, shown.Count); j++)
                {
                    int i = shown[j];
                    if (GUILayout.Button(Tanks[i]().name, i == tankIndex ? btnSel : btn, GUILayout.Height(38), GUILayout.Width(190)) && i != tankIndex)
                    {
                        tankIndex = i;
                        BuildPreview();
                    }
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.Space(10);
            var ts = Tanks[tankIndex]();
            if (!ts.noGun && GUILayout.Button($"Munition einstellen  ({Loadouts.Capacity(ts)} Granaten an Bord)", btn, GUILayout.Height(38))) OpenAmmo(ts);
            GUILayout.BeginHorizontal();
            int camoIdx = Camo.For(ts);
            if (GUILayout.Button($"Tarnanstrich: <b>{Camo.Names[camoIdx]}</b>", btn, GUILayout.Height(34))) { Camo.Set(ts, (camoIdx + 1) % Camo.Names.Length); Camo.Apply(preview, Camo.For(ts)); }
            if (GUILayout.Button("Statistik / Rangliste", btn, GUILayout.Height(34), GUILayout.Width(180))) { statsOpen = true; PlayerStats.LoadRanking(); }
            GUILayout.EndHorizontal();
            GUILayout.Space(8);
            GUILayout.Label(TankInfo(ts), text);
            GUILayout.EndArea();

            // ---- Karte ----
            var right = new Rect(W - 490, 160, 430, 580);
            GUI.Box(right, GUIContent.none, panel);
            GUILayout.BeginArea(new Rect(right.x + 18, right.y + 14, right.width - 36, right.height - 28));
            GUILayout.Label("KARTE", head);
            // zwei Spalten, damit unten noch Platz fuer Spielmodus und Mehrspieler bleibt
            for (int i = 0; i < maps.Length; i += 2)
            {
                GUILayout.BeginHorizontal();
                for (int j = i; j < Mathf.Min(i + 2, maps.Length); j++)
                    if (GUILayout.Button(maps[j].Name, j == mapIndex ? btnSel : btn, GUILayout.Height(40), GUILayout.Width(190))) mapIndex = j;
                GUILayout.EndHorizontal();
            }
            GUILayout.Space(14);
            GUILayout.Label(maps[mapIndex].Description, text);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button($"Wetter: <b>{Weather.Names[Weather.Setting]}</b>", btn, GUILayout.Height(34))) Weather.Setting = (Weather.Setting + 1) % Weather.Names.Length;
            if (GUILayout.Button($"Tageszeit: <b>{Visuals.TimeNames[Mathf.Clamp(GameSettings.TimeOfDay, 0, Visuals.TimeNames.Length - 1)]}</b>", btn, GUILayout.Height(34))) { GameSettings.TimeOfDay = (GameSettings.TimeOfDay + 1) % Visuals.TimeNames.Length; GameSettings.Save(); GameSettings.Apply(false); }
            GUILayout.EndHorizontal();

            // ---- Spielmodus (Einzelspieler) ----
            GUILayout.Space(10);
            string[] modeNames = { "Frei", "Wellen", "Eroberung", "Duell", "Verteidigung", "Testflug", "Tutorial (Einsteiger)" };
            for (int row = 0; row < 3; row++)
            {
                GUILayout.BeginHorizontal();
                for (int mi = row * 3; mi < Mathf.Min(row * 3 + 3, modeNames.Length); mi++)
                    if (GUILayout.Button(modeNames[mi], spMode == mi ? btnSel : btn, GUILayout.Height(36)) && spMode != mi)
                    {
                        if (mi == 5) mapIndex = 2;   // Testflug: Huegelland, 10 km, genug Platz zum Fliegen
                        if (mi == 6) mapIndex = 1;   // Tutorial: Testgelaende
                        spMode = mi;
                    }
                GUILayout.EndHorizontal();
            }
            if (duelMode) GUILayout.Label("1 gegen 1 gegen den gleichen Panzer als KI, in einer kleinen Kampfflaeche. 3 Rundensiege gewinnen.", text);
            if (defenseMode) GUILayout.Label("Gruene Stellung gegen 10 KI-Wellen aus mehreren Richtungen halten. 2 Verbuendete, 3 Leben.", text);
            if (tutorialMode) GUILayout.Label("Schritt fuer Schritt: Fahren, Zielen, Visier, Entfernung, Schiessen, Munition, Reparieren, Nebel, Kommandant, Karte.", text);
            if (!jetMode)
            {
                bool ar = airRaids;
                if (GUILayout.Button(ar ? "Luftangriffe: AN  (KI-Flugzeuge, Ziel fuer Flakpanzer)" : "Luftangriffe: aus", ar ? btnSel : btn, GUILayout.Height(34))) airRaids = !ar;
                bool gt = groundThreats;
                if (!duelMode && GUILayout.Button(gt ? "Bodenabwehr: AN  (Pak, Panzerfaeuste, Minen)" : "Bodenabwehr: aus", gt ? btnSel : btn, GUILayout.Height(34))) groundThreats = !gt;
            }
            if (conquestMode) GUILayout.Label("Flaggen A, B, C einnehmen, 6 gegen 6 (KI fuellt auf). 0 Tickets = verloren. Gilt auch beim Hosten.", text);
            if (waveMode) GUILayout.Label("KI-Panzer greifen in Wellen an, jede Welle mehr und staerker. Zwischen den Wellen wird repariert.", text);
            if (jetMode) GUILayout.Label("Jet (Test): ueber die Zielpanzer fliegen, 5-t-Bomben werfen (rotes X = Einschlag), 20-mm-Kanone. Shift/Strg Schub, W/S, A/D, Q/E.", text);

            // ---- Mehrspieler ----
            GUILayout.Space(16);
            GUILayout.Label("MEHRSPIELER", head);
            GUI.enabled = !GameUpdater.Busy && !relayBusy;
            if (GUILayout.Button("Serverliste / Mit Code beitreten", btnSel, GUILayout.Height(44))) OpenServerList();
            if (GUILayout.Button("Selbst hosten (Freunde treten mit Code bei)", btn, GUILayout.Height(40))) StartHostGame();
            if (GUILayout.Button("Freunde", btn, GUILayout.Height(36))) { friendsOpen = true; Friends.Refresh(); }
            GUI.enabled = true;
            if (!string.IsNullOrEmpty(netMessage)) GUILayout.Label($"<color=#f77>{netMessage}</color>", text);
            GUILayout.EndArea();

            // ---- Spieler: Name und Team ----
            var mid = new Rect(520, 760, Mathf.Max(420f, W - 1040f), 110);
            GUI.Box(mid, GUIContent.none, panel);
            GUILayout.BeginArea(new Rect(mid.x + 18, mid.y + 10, mid.width - 36, mid.height - 20));
            GUILayout.BeginHorizontal();
            GUILayout.Label("SPIELER", head, GUILayout.Width(150));
            if (Accounts.LoggedIn)
            {
                // Name = Kontoname (fest)
                GUILayout.Label($"Konto: <b>{Accounts.Username}</b>", text, GUILayout.MinWidth(180), GUILayout.Height(36));
                if (Accounts.IsDevAccount && GUILayout.Button("Konten (Dev)", btn, GUILayout.Width(150), GUILayout.Height(36))) { accountsOpen = true; Accounts.LoadList(); }
                if (GUILayout.Button("Abmelden", btn, GUILayout.Width(120), GUILayout.Height(36))) { Accounts.Logout(); loginPw = ""; }
            }
            else
            {
                GUILayout.Label("Name:", text, GUILayout.Width(70));
                string nn = GUILayout.TextField(GameSettings.PlayerName, 20, GUILayout.Height(36), GUILayout.MinWidth(180));
                if (nn != GameSettings.PlayerName) GameSettings.PlayerName = nn;
            }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("", GUILayout.Width(150));
            for (int tm = 0; tm < 2; tm++)
            {
                string col = tm == 0 ? "#6af" : "#f66";
                if (GUILayout.Button($"<color={col}>{GameSettings.TeamNames[tm]}</color>", tm == GameSettings.Team ? btnSel : btn, GUILayout.Height(38))) GameSettings.Team = tm;
            }
            GUILayout.EndHorizontal();
            GUILayout.EndArea();

            // Update-Hinweis und Version
            if (!string.IsNullOrEmpty(GameUpdater.Status))
                GUI.Label(new Rect(W - 490, 720, 430, 26), $"<color=#fd6>{GameUpdater.Status}</color>", small);
            GUI.Label(new Rect(W - 490, 916, 430, 22), GameVersion.Display, small);

            // ---- Start ----
            if (GUI.Button(new Rect(W - 490, 750, 430, 90), "LOS GEHT'S", big)) StartGame();
            if (GUI.Button(new Rect(W - 490, 856, 212, 50), "Einstellungen", btn)) settingsOpen = true;
            if (GUI.Button(new Rect(W - 272, 856, 212, 50), "Beenden", btn)) quitAsk = true;   // erst nachfragen (versehentlich geschlossen)

            GUI.Label(new Rect(60, H - 128, 1600, 26),
                "Modelle (CC BY 4.0): Tiger I, Panzer III, Panther von Joanthan To (sketchfab.com/jonathanto99)  ·  Panzer IV von Greg McKechnie (sketchfab.com/mckechniegreg6)  ·  M4A1E9 Sherman von Sem (sketchfab.com/Sem-Hofstede)  ·  Sherman Firefly von barking_dogo (sketchfab.com/barking_dogo) ·  Leopard 2A6 und Challenger 2 von buh (sketchfab.com/buh-late)  ·  T-34-85 von DedRam (sketchfab.com/heirohindrima)  ·  Hetzer von Pechacek (sketchfab.com/pechy.v)  ·  M3 Grant von Joanthan To (sketchfab.com/Toshueyi)  ·  Gepard von xFORTUNAx (sketchfab.com/xFORTUNAx)", small);
            GUI.Label(new Rect(60, H - 102, 1600, 26),
                "Tiger II von maximus0075550 (sketchfab.com/maximus0075550)  ·  KV-1, IS-1/2/3, T-10(M), T-34, T-34-85 (1944), T-44(-100), T-54, T-55A von snrnsrk5 (sketchfab.com/snrnsrk5)  ·  Panzerhaubitze 2000 von gogiart (sketchfab.com/agt14032013)  ·  KV-2 von Yury Misiyuk (sketchfab.com/Tim0)  ·  Cromwell von 4MK1LL1CK (sketchfab.com/4MK1LL1CK)  ·  Churchill VII von D_U (sketchfab.com/DU1701)  ·  M10 von Sankocho_DePoligonos (sketchfab.com/sankocho)  ·  Golf IV R32 von ddiaz-design (sketchfab.com/ddiaz-design, CC BY-NC-SA 4.0)  ·  Weizenbueschel von ebmclachlan (sketchfab.com/ebmclachlan)  ·  alle fuer das Spiel angepasst (gerigged, Kette ersetzt, Tiger bemalt)  ·  Lizenz: creativecommons.org/licenses/by/4.0  ·  Details: CREDITS.md", small);
            GUI.Label(new Rect(60, H - 76, 1400, 26),
                "CC0: Weizenhalme ffish.asia / floraZia.com  ·  Bodentexturen ambientCG.com  ·  Haustexturen Poly Haven  ·  Kartendaten (c) OpenStreetMap-Mitwirkende (ODbL)  ·  Gelaende: Geobasis NRW (dl-de/zero-2-0)", small);
            GUI.Label(new Rect(60, H - 50, 900, 30),
                "Im Spiel: Esc = Pause  ·  W/A/S/D fahren  ·  Maus zielen  ·  Linksklick Kanone  ·  Rechtsklick MG  ·  Shift Visier  ·  X Ansicht  ·  G reparieren  ·  F3 Dev-Anzeige", small);
        }

        // ================= Konto: Anmelden / Registrieren =================
        string loginUser = "", loginPw = "", loginPw2 = "";
        bool registerMode, accountsOpen;
        Vector2 accountsScroll;

        void DrawLogin(float W, float H)
        {
            GUI.Label(new Rect(60, 40, 1100, 60), "BALLISTIK TANK FRONTS", title);
            GUI.Label(new Rect(64, 100, 1100, 30), "von Ballistik Studios", sub);
            var r = new Rect(W / 2f - 300, 250, 600, registerMode ? 560 : 490);
            GUI.Box(r, GUIContent.none, panel);
            GUILayout.BeginArea(new Rect(r.x + 30, r.y + 22, r.width - 60, r.height - 44));
            GUILayout.Label(registerMode ? "KONTO ERSTELLEN" : "ANMELDEN", head);
            GUILayout.Label(registerMode ? "Benutzername und Passwort waehlen, keine E-Mail noetig." : "Zum Spielen brauchst du ein Konto.", text);
            GUILayout.Space(10);
            bool busy = Accounts.Busy || GameUpdater.Busy;
            GUI.enabled = !busy;
            GUILayout.Label("Benutzername", text);
            GUI.SetNextControlName("kuser");
            loginUser = GUILayout.TextField(loginUser, 20, GUILayout.Height(40));
            GUILayout.Label("Passwort", text);
            loginPw = GUILayout.PasswordField(loginPw, '*', Accounts.MaxPw, GUILayout.Height(40));
            if (registerMode)
            {
                GUILayout.Label("Passwort wiederholen", text);
                loginPw2 = GUILayout.PasswordField(loginPw2, '*', Accounts.MaxPw, GUILayout.Height(40));
            }
            GUILayout.Space(14);
            bool enter = Event.current.type == EventType.KeyDown && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter);
            if (GUILayout.Button(registerMode ? "Konto erstellen" : "Anmelden", btnSel, GUILayout.Height(50)) || (enter && !busy))
            {
                if (registerMode && loginPw != loginPw2) Accounts.Message = "Die Passwoerter sind verschieden.";
                else if (registerMode) Accounts.Register(loginUser, loginPw);
                else Accounts.Login(loginUser, loginPw);
            }
            if (GUILayout.Button(registerMode ? "Ich habe schon ein Konto" : "Neues Konto erstellen", btn, GUILayout.Height(42)))
            { registerMode = !registerMode; Accounts.Message = ""; loginPw2 = ""; }
            GUI.enabled = true;
            if (GUILayout.Button("Beenden", btn, GUILayout.Height(42))) quitAsk = true;
            GUILayout.Space(8);
            string msg = Accounts.Busy ? "<color=#fd6>Bitte warten ...</color>"
                : !string.IsNullOrEmpty(GameUpdater.Status) ? $"<color=#fd6>{GameUpdater.Status}</color>"
                : !string.IsNullOrEmpty(Accounts.Message) ? $"<color=#f77>{Accounts.Message}</color>" : "";
            if (msg.Length > 0) GUILayout.Label(msg, text);
            GUILayout.EndArea();
            GUI.Label(new Rect(W - 490, 1040, 430, 22), GameVersion.Display, small);
        }

        string timeoutFor = "";   // Konto, bei dem gerade die Timeout-Auswahl offen ist

        void DrawAccountList(float W, float H)
        {
            GUI.DrawTexture(new Rect(0, 0, W, H), texShade);
            var r = new Rect(W / 2f - 620, 80, 1240, 920);
            GUI.Box(r, GUIContent.none, panel);
            GUILayout.BeginArea(new Rect(r.x + 28, r.y + 22, r.width - 56, r.height - 44));
            GUILayout.Label("KONTEN (nur Entwickler)", head);
            GUILayout.Label(Accounts.ListMessage + "   ·   Passwoerter sind nicht einsehbar." + (Accounts.IsOwner ? "" : "   ·   Bannen/Timeout/Dev darf nur steo."), small);
            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            GUILayout.Label("<b>Name</b>", text, GUILayout.Width(200));
            GUILayout.Label("<b>Status</b>", text, GUILayout.Width(230));
            GUILayout.Label("<b>Erstellt (UTC)</b>", text, GUILayout.Width(170));
            GUILayout.Label("<b>Zuletzt (UTC)</b>", text, GUILayout.Width(170));
            GUILayout.EndHorizontal();
            accountsScroll = GUILayout.BeginScrollView(accountsScroll, GUILayout.Height(660));
            var list = new List<Accounts.Entry>(Accounts.List);
            list.Sort((a, b) => string.CompareOrdinal(b.zuletzt, a.zuletzt));
            foreach (var e in list)
            {
                bool owner = e.id == Accounts.OwnerId;
                bool banned = Accounts.IsBanned(e.id), dev = Accounts.IsDevId(e.id);
                var to = Accounts.TimeoutUntil(e.id);
                string status = owner ? "<color=#fd6>Besitzer</color>"
                    : banned ? "<color=#f66>gesperrt</color>"
                    : to.HasValue ? $"<color=#fa6>Timeout bis {to.Value.ToLocalTime():dd.MM. HH:mm}</color>"
                    : dev ? "<color=#6cf>Dev</color>" : "Spieler";
                if (!owner && dev && (banned || to.HasValue)) status += " <color=#6cf>(Dev)</color>";
                GUILayout.BeginHorizontal();
                GUILayout.Label(e.name, text, GUILayout.Width(200), GUILayout.Height(36));
                GUILayout.Label(status, text, GUILayout.Width(230), GUILayout.Height(36));
                GUILayout.Label(e.seit, small, GUILayout.Width(170), GUILayout.Height(36));
                GUILayout.Label(e.zuletzt, small, GUILayout.Width(170), GUILayout.Height(36));
                if (Accounts.IsOwner && !owner)
                {
                    if (GUILayout.Button(banned ? "Entbannen" : "Bannen", banned ? btnSel : btn, GUILayout.Width(120), GUILayout.Height(36))) Accounts.SetBan(e.id, !banned);
                    if (GUILayout.Button(to.HasValue ? "Timeout weg" : "Timeout", to.HasValue || timeoutFor == e.id ? btnSel : btn, GUILayout.Width(120), GUILayout.Height(36)))
                    {
                        if (to.HasValue) { Accounts.SetTimeout(e.id, 0); timeoutFor = ""; }
                        else timeoutFor = timeoutFor == e.id ? "" : e.id;
                    }
                    if (GUILayout.Button(dev ? "Dev weg" : "Dev machen", dev ? btnSel : btn, GUILayout.Width(120), GUILayout.Height(36))) Accounts.SetDev(e.id, !dev);
                }
                GUILayout.EndHorizontal();
                if (timeoutFor == e.id && Accounts.IsOwner && !owner)
                {
                    // Dauer waehlen
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("Timeout fuer " + e.name + ":", small, GUILayout.Width(200), GUILayout.Height(32));
                    int[] mins = { 10, 60, 1440, 10080 };
                    string[] names = { "10 Minuten", "1 Stunde", "1 Tag", "7 Tage" };
                    for (int i = 0; i < mins.Length; i++)
                        if (GUILayout.Button(names[i], btn, GUILayout.Width(140), GUILayout.Height(32))) { Accounts.SetTimeout(e.id, mins[i]); timeoutFor = ""; }
                    if (GUILayout.Button("Abbrechen", btn, GUILayout.Width(120), GUILayout.Height(32))) timeoutFor = "";
                    GUILayout.EndHorizontal();
                }
            }
            GUILayout.EndScrollView();
            GUILayout.Label("Gesperrte Spieler werden innerhalb von 2 Minuten abgemeldet und koennen sich nicht mehr anmelden.", small);
            GUILayout.BeginHorizontal();
            GUI.enabled = !Accounts.ListBusy;
            if (GUILayout.Button("Aktualisieren", btn, GUILayout.Height(46))) Accounts.LoadList();
            GUI.enabled = true;
            if (GUILayout.Button("Schliessen", btnSel, GUILayout.Height(46))) { accountsOpen = false; timeoutFor = ""; }
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        // ================= Freunde =================
        Vector2 friendScroll;
        void DrawFriends(float W, float H)
        {
            GUI.DrawTexture(new Rect(0, 0, W, H), texShade);
            var r = new Rect(W / 2f - 520, 130, 1040, 820);
            GUI.Box(r, GUIContent.none, panel);
            GUILayout.BeginArea(new Rect(r.x + 28, r.y + 22, r.width - 56, r.height - 44));
            GUILayout.Label("FREUNDE", head);
            if (!Accounts.LoggedIn) GUILayout.Label("Freunde gibt es nur mit Konto - bitte anmelden.", text);
            GUILayout.Label("Online = in den letzten Minuten im Spiel gesehen. Spielt ein Freund in einem Mehrspieler-Spiel mit Code, kannst du direkt beitreten.", small);
            GUILayout.Space(8);
            friendScroll = GUILayout.BeginScrollView(friendScroll, GUILayout.Height(520));
            string remove = null;
            foreach (var f in Friends.List)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label($"<b>{f.name}</b>", text, GUILayout.Width(260), GUILayout.Height(40));
                GUILayout.Label(Friends.StatusText(f), text, GUILayout.Width(420), GUILayout.Height(40));
                GUI.enabled = !string.IsNullOrEmpty(f.playingCode) && !relayBusy && !GameUpdater.Busy;
                if (GUILayout.Button("Beitreten", btnSel, GUILayout.Width(150), GUILayout.Height(38))) { friendsOpen = false; StartJoinCode(f.playingCode); }
                GUI.enabled = true;
                if (GUILayout.Button("Entfernen", btn, GUILayout.Width(130), GUILayout.Height(38))) remove = f.name;
                GUILayout.EndHorizontal();
            }
            if (Friends.List.Count == 0) GUILayout.Label(Friends.Busy ? "Lade ..." : "Noch keine Freunde in der Liste.", text);
            GUILayout.EndScrollView();
            if (remove != null) Friends.Remove(remove);
            GUILayout.Space(8);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Kontoname:", text, GUILayout.Width(120), GUILayout.Height(36));
            friendAdd = GUILayout.TextField(friendAdd, 20, GUILayout.Width(280), GUILayout.Height(36));
            GUI.enabled = Accounts.LoggedIn && !Friends.Busy;
            if (GUILayout.Button("Hinzufuegen", btnSel, GUILayout.Width(180), GUILayout.Height(38))) { Friends.Add(friendAdd); friendAdd = ""; }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            if (Friends.Message.Length > 0) GUILayout.Label($"<color=#fd6>{Friends.Message}</color>", small);
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            GUI.enabled = !Friends.Busy;
            if (GUILayout.Button("Aktualisieren", btn, GUILayout.Height(46))) Friends.Refresh();
            GUI.enabled = true;
            if (GUILayout.Button("Schliessen", btnSel, GUILayout.Height(46))) friendsOpen = false;
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        // ================= Statistik und Rangliste =================
        Vector2 rankScroll;
        void DrawStats(float W, float H)
        {
            GUI.DrawTexture(new Rect(0, 0, W, H), texShade);
            var r = new Rect(W / 2f - 560, 110, 1120, 860);
            GUI.Box(r, GUIContent.none, panel);
            GUILayout.BeginArea(new Rect(r.x + 28, r.y + 22, r.width - 56, r.height - 44));
            GUILayout.Label("STATISTIK" + (Accounts.LoggedIn ? $"  -  {Accounts.Username}" : "  (lokal, ohne Konto)"), head);
            GUILayout.Label(PlayerStats.Summary, text);
            if (PlayerStats.Status.Length > 0) GUILayout.Label($"<color=#f77>{PlayerStats.Status}</color>", small);
            GUILayout.Space(16);
            GUILayout.Label("RANGLISTE WELLEN-MODUS", head);
            GUILayout.Label(PlayerStats.RankMessage, small);
            GUILayout.BeginHorizontal();
            GUILayout.Label("<b>Platz</b>", text, GUILayout.Width(80)); GUILayout.Label("<b>Spieler</b>", text, GUILayout.Width(360));
            GUILayout.Label("<b>Welle</b>", text, GUILayout.Width(120)); GUILayout.Label("<b>Abschuesse</b>", text, GUILayout.Width(160));
            GUILayout.EndHorizontal();
            rankScroll = GUILayout.BeginScrollView(rankScroll, GUILayout.Height(480));
            for (int i = 0; i < PlayerStats.Ranking.Count; i++)
            {
                var e = PlayerStats.Ranking[i];
                bool me = Accounts.LoggedIn && string.Equals(e.name, Accounts.Username, System.StringComparison.OrdinalIgnoreCase);
                string c0 = me ? "<color=#fd6>" : "", c1 = me ? "</color>" : "";
                GUILayout.BeginHorizontal();
                GUILayout.Label($"{c0}{i + 1}.{c1}", text, GUILayout.Width(80)); GUILayout.Label($"{c0}{e.name}{c1}", text, GUILayout.Width(360));
                GUILayout.Label($"{c0}{e.wave}{c1}", text, GUILayout.Width(120)); GUILayout.Label($"{c0}{e.kills}{c1}", text, GUILayout.Width(160));
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            GUI.enabled = !PlayerStats.RankBusy;
            if (GUILayout.Button("Aktualisieren", btn, GUILayout.Height(46))) { PlayerStats.SaveSoon(true); PlayerStats.LoadRanking(); }
            GUI.enabled = true;
            if (GUILayout.Button("Schliessen", btnSel, GUILayout.Height(46))) statsOpen = false;
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        // ================= Munition einstellen =================
        bool ammoOpen;
        TankSpec ammoSpec;
        int[] ammoEdit, ammoEdit2;

        bool ammoTestPending;
        string menuShot, netShot;
        float statDrive;
        bool statsOpen;
        bool friendsOpen;
        string friendAdd = "";
        /// <summary>Beitrittscode des laufenden Mehrspieler-Spiels (fuer Freunde), sonst leer.</summary>
        string CurrentJoinCode => netGame && !connecting ? (hostCode.Length > 0 ? hostCode : viaRelay ? ipText : "") : "";
        float netShotT;
        void OpenAmmoTest() => OpenAmmo(Tanks[tankIndex]());
        void OpenAmmo(TankSpec s)
        {
            ammoSpec = s; ammoEdit = Loadouts.Main(s); ammoEdit2 = Loadouts.Gun2Load(s); ammoOpen = true;
        }

        /// <summary>Eine Kanone: je Sorte - / + Knoepfe, zusammen hoechstens cap.</summary>
        void AmmoRows(string title, int[] ammo, int[] edit, int cap)
        {
            int sum = 0; foreach (int n in edit) sum += n;
            GUILayout.Label($"{title}   <b>{sum} / {cap}</b> Granaten" + (sum < cap ? $"   <color=#fd6>({cap - sum} Plaetze frei)</color>" : ""), text);
            int step = cap >= 300 ? 20 : 5;
            for (int i = 0; i < ammo.Length; i++)
            {
                var d = AmmoLibrary.All[ammo[i]];
                GUILayout.BeginHorizontal();
                GUILayout.Label($"<b>{i + 1}</b>  {d.name}  <color=#aaa>({d.type})</color>", text, GUILayout.Width(330), GUILayout.Height(34));
                if (GUILayout.Button("0", btn, GUILayout.Width(44), GUILayout.Height(34))) edit[i] = 0;
                if (GUILayout.Button("-" + step, btn, GUILayout.Width(60), GUILayout.Height(34))) edit[i] = Mathf.Max(0, edit[i] - step);
                if (GUILayout.Button("-1", btn, GUILayout.Width(50), GUILayout.Height(34))) edit[i] = Mathf.Max(0, edit[i] - 1);
                GUILayout.Label($"<b>{edit[i]}</b>", valueLabel ?? text, GUILayout.Width(70), GUILayout.Height(34));
                int free = cap - sum;
                if (GUILayout.Button("+1", btn, GUILayout.Width(50), GUILayout.Height(34)) && free > 0) edit[i] += 1;
                if (GUILayout.Button("+" + step, btn, GUILayout.Width(60), GUILayout.Height(34)) && free > 0) edit[i] += Mathf.Min(step, free);
                if (GUILayout.Button("Rest", btn, GUILayout.Width(70), GUILayout.Height(34)) && free > 0) edit[i] += free;
                if (GUILayout.Button("Nur diese", btn, GUILayout.Width(110), GUILayout.Height(34))) { for (int k = 0; k < edit.Length; k++) edit[k] = 0; edit[i] = cap; }
                GUILayout.EndHorizontal();
                sum = 0; foreach (int n in edit) sum += n;
            }
        }

        void DrawAmmo(float W, float H)
        {
            if (valueLabel == null) valueLabel = new GUIStyle(text) { fontSize = 17, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            GUI.DrawTexture(new Rect(0, 0, W, H), texShade);
            var s = ammoSpec;
            var g2 = Loadouts.Gun2(s);
            float h = 300 + (s.ammo != null ? s.ammo.Length : 1) * 40 + (g2 != null ? 90 + g2.gunAmmo.Length * 40 : 0);
            var r = new Rect(W / 2f - 520, 540 - h / 2f, 1040, h);
            GUI.Box(r, GUIContent.none, panel);
            GUILayout.BeginArea(new Rect(r.x + 28, r.y + 22, r.width - 56, r.height - 44));
            GUILayout.Label("MUNITION: " + s.name, head);
            GUILayout.Label("So viele Granaten nimmst du jeder Sorte mit (echter Vorrat). Im Spiel waehlst du mit 1, 2 ... die Sorte; ist sie verschossen, ist sie weg.", small);
            GUILayout.Space(8);
            AmmoRows(g2 != null ? "Hauptwaffe" : "Kanone", s.ammo ?? new[] { s.ammoIndex }, ammoEdit, Loadouts.Capacity(s));
            if (g2 != null && ammoEdit2 != null)
            {
                GUILayout.Space(12);
                AmmoRows(g2.gunName + " (Taste H)", g2.gunAmmo, ammoEdit2, Loadouts.Capacity2(s));
            }
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Standard", btn, GUILayout.Height(46))) { ammoEdit = Loadouts.DefaultMain(s); ammoEdit2 = Loadouts.DefaultGun2(s); }
            if (GUILayout.Button("Fertig", btnSel, GUILayout.Height(46))) { Loadouts.Save(s, ammoEdit, ammoEdit2); ammoOpen = false; }
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        // ================= Serverliste =================
        bool listOpen;
        float probeTimer, queryTimer;
        Vector2 listScroll;
        string addText = "";
        readonly Dictionary<string, ServerQuery.Entry> servers = new Dictionary<string, ServerQuery.Entry>();
        readonly List<string> savedServers = new List<string>();     // vom Spieler eingetragen (lokal gespeichert)
        readonly List<string> listedServers = new List<string>();    // aus servers.txt im GitHub-Repo

        void LoadServerList()
        {
            savedServers.Clear();
            foreach (var s in PlayerPrefs.GetString("servers", "").Split('\n'))
                if (!string.IsNullOrWhiteSpace(s)) savedServers.Add(s.Trim());
            StartCoroutine(FetchListedServers());
        }

        void SaveServerList() { PlayerPrefs.SetString("servers", string.Join("\n", savedServers)); PlayerPrefs.Save(); }

        /// <summary>Optionale oeffentliche Liste: servers.txt im Repo (je Zeile eine Adresse, # = Kommentar).</summary>
        System.Collections.IEnumerator FetchListedServers()
        {
            using (var req = UnityEngine.Networking.UnityWebRequest.Get($"https://raw.githubusercontent.com/{GameUpdater.Repo}/main/servers.txt"))
            {
                req.timeout = 8;
                yield return req.SendWebRequest();
                if (req.result != UnityEngine.Networking.UnityWebRequest.Result.Success) yield break;
                listedServers.Clear();
                foreach (var line in req.downloadHandler.text.Split('\n'))
                {
                    string l = line.Split('#')[0].Trim();
                    if (l.Length > 0) listedServers.Add(l);
                }
            }
        }

        void OpenServerList() { listOpen = true; probeTimer = 0f; netMessage = ""; }

        void UpdateServerList()
        {
            probeTimer -= Time.unscaledDeltaTime;
            if (probeTimer <= 0f)
            {
                probeTimer = 2f;
                var targets = new List<string>(savedServers);
                targets.AddRange(listedServers);
                ServerQuery.Probe(targets);
                foreach (var s in targets)
                    if (!servers.ContainsKey(s)) servers[s] = new ServerQuery.Entry { address = s, manual = true };
            }
            ServerQuery.Collect(servers);
            // oeffentliche Internet-Server (Unity Lobby) alle 6 s abfragen
            lobbyTimer -= Time.unscaledDeltaTime;
            if (lobbyTimer <= 0f) { lobbyTimer = 6f; QueryInternet(); }
        }

        float lobbyTimer;
        List<ServerQuery.Entry> internetServers = new List<ServerQuery.Entry>();
        async void QueryInternet()
        {
            var list = await LobbyListing.Query();
            if (list != null) internetServers = list;
        }

        static bool IsOnline(ServerQuery.Entry e) => e.info != null && Time.unscaledTime - e.lastSeen < (e.internet ? 20f : 7f);

        void DrawServerList(float W, float H)
        {
            GUI.DrawTexture(new Rect(0, 0, W, H), texShade);
            var r = new Rect(W / 2f - 560, 120, 1120, 820);
            GUI.Box(r, GUIContent.none, panel);
            GUILayout.BeginArea(new Rect(r.x + 24, r.y + 18, r.width - 48, r.height - 36));
            GUILayout.Label("SERVERLISTE", head);
            GUILayout.Label($"Internet-Server und Server im Heimnetz erscheinen von selbst. Server ueber Tailscale: IP unten eintragen.   Deine Version: {GameVersion.Current}   ·   Dein Panzer: {Tanks[tankIndex]().name}", small);
            GUILayout.Space(8);
            GUILayout.BeginHorizontal();
            GUILayout.Label("<b>Name</b>", text, GUILayout.Width(330));
            GUILayout.Label("<b>Karte</b>", text, GUILayout.Width(160));
            GUILayout.Label("<b>Spieler</b>", text, GUILayout.Width(80));
            GUILayout.Label("<b>Ping</b>", text, GUILayout.Width(80));
            GUILayout.Label("<b>Version</b>", text, GUILayout.Width(190));
            GUILayout.EndHorizontal();
            listScroll = GUILayout.BeginScrollView(listScroll, GUILayout.Height(440));
            var entries = new List<ServerQuery.Entry>(servers.Values);
            // Internet-Server dazu, ausser sie sind schon ueber Heimnetz/Tailscale in der Liste (gleicher Code)
            foreach (var ie in internetServers)
            {
                bool dup = false;
                foreach (var le in servers.Values) if (IsOnline(le) && !string.IsNullOrEmpty(le.info.code) && le.info.code == ie.info.code) dup = true;
                if (!dup) entries.Add(ie);
            }
            entries.Sort((a, b) => (b.info != null).CompareTo(a.info != null));
            string remove = null;
            foreach (var e in entries)
            {
                bool online = IsOnline(e);
                bool sameVer = online && (e.info.version == GameVersion.Current || GameVersion.IsDev);
                GUILayout.BeginHorizontal();
                string name = online ? e.info.name : e.address;
                string where = e.internet ? "Internet (Unity Relay)" : $"{e.address}{(online ? ":" + e.info.port : "")}";
                GUILayout.Label($"{name}\n<color=#999>{where}</color>", text, GUILayout.Width(330), GUILayout.Height(46));
                GUILayout.Label(online ? e.info.map : "<color=#f77>keine Antwort</color>", text, GUILayout.Width(160));
                GUILayout.Label(online ? $"{e.info.players}/{e.info.max}" : "-", text, GUILayout.Width(80));
                GUILayout.Label(online && e.pingMs >= 0f ? $"{e.pingMs:0} ms" : "-", text, GUILayout.Width(80));
                GUILayout.Label(online ? (sameVer ? e.info.version : $"<color=#f77>{e.info.version}</color>") : "-", text, GUILayout.Width(190));
                GUI.enabled = online && sameVer && e.info.players < e.info.max;
                if (GUILayout.Button("Beitreten", btnSel, GUILayout.Width(130), GUILayout.Height(40)))
                {
                    listOpen = false;
                    if (!string.IsNullOrEmpty(e.info.code)) StartJoinCode(e.info.code);   // Server laeuft ueber Unity Relay
                    else { ipText = e.address; portText = e.info.port.ToString(); StartJoin(); }
                }
                GUI.enabled = true;
                if (e.manual && savedServers.Contains(e.address) && GUILayout.Button("X", btn, GUILayout.Width(40), GUILayout.Height(40))) remove = e.address;
                GUILayout.EndHorizontal();
            }
            if (entries.Count == 0) GUILayout.Label("Suche ... (noch kein Server gefunden)", text);
            GUILayout.EndScrollView();
            if (remove != null) { savedServers.Remove(remove); servers.Remove(remove); SaveServerList(); }

            GUILayout.Space(10);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Beitrittscode:", text, GUILayout.Width(130));
            codeText = GUILayout.TextField(codeText, 12, GUILayout.Width(160), GUILayout.Height(34)).ToUpperInvariant();
            if (GUILayout.Button("Mit Code beitreten", btnSel, GUILayout.Width(220), GUILayout.Height(38)) && codeText.Trim().Length > 0)
                StartJoinCode(codeText);
            GUILayout.Label("<color=#999>(Code bekommt, wer \"Selbst hosten\" klickt)</color>", small);
            GUILayout.EndHorizontal();
            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            GUILayout.Label("IP / Name:", text, GUILayout.Width(90));
            addText = GUILayout.TextField(addText, 64, GUILayout.Width(300), GUILayout.Height(34));
            if (GUILayout.Button("Zur Liste hinzufuegen", btn, GUILayout.Width(220), GUILayout.Height(38)) && addText.Trim().Length > 0)
            {
                if (!savedServers.Contains(addText.Trim())) { savedServers.Add(addText.Trim()); SaveServerList(); }
                probeTimer = 0f;
            }
            if (GUILayout.Button("Direkt verbinden", btn, GUILayout.Width(200), GUILayout.Height(38)) && addText.Trim().Length > 0)
            {
                listOpen = false;
                // laeuft der Server ueber Relay, kennt die Abfrage seinen Code
                if (servers.TryGetValue(addText.Trim(), out var known) && IsOnline(known) && !string.IsNullOrEmpty(known.info.code)) StartJoinCode(known.info.code);
                else { ipText = addText.Trim(); portText = NetSync.DefaultPort.ToString(); StartJoin(); }
            }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Schliessen", btn, GUILayout.Width(160), GUILayout.Height(38))) { listOpen = false; ServerQuery.StopSearch(); }
            GUILayout.EndHorizontal();
            GUILayout.Label("Kein Server sichtbar? Auf dem Server-PC muessen UDP-Port 7777 (Spiel) und 7778 (Serverliste) offen sein.", small);
            GUILayout.EndArea();
        }

        void DrawPause(float W, float H)
        {
            GUI.DrawTexture(new Rect(0, 0, W, H), texShade);
            var r = new Rect(W / 2f - 230, H / 2f - 220, 460, 440);
            GUI.Box(r, GUIContent.none, panel);
            GUILayout.BeginArea(new Rect(r.x + 24, r.y + 20, r.width - 48, r.height - 40));
            GUILayout.Label("PAUSE", head);
            GUILayout.Label($"{player?.spec.name}  ·  {map?.Name}", text);
            GUILayout.Space(16);
            if (GUILayout.Button("Weiter", btn, GUILayout.Height(52))) Pause(false);
            GUILayout.Space(6);
            if (netGame)
            {
                GUI.enabled = localNet != null && (player == null || player.destroyed);
                if (GUILayout.Button("Neuer Panzer (N, wenn zerstoert)", btn, GUILayout.Height(52))) { Pause(false); localNet.RequestRespawn(); }
                GUI.enabled = true;
                GUILayout.Space(6);
                if (GUILayout.Button("Spiel verlassen", btn, GUILayout.Height(52))) ShowMenu();
            }
            else
            {
                if (GUILayout.Button("Neu starten (N)", btn, GUILayout.Height(52)))
                {
                    Pause(false);
                    if (Conquest.On) { Conquest.RestartOffline(); SpawnPlayer(); RangeLog.Lines.Clear(); }
                    else if (DuelMode.On) { DuelMode.Restart(); RangeLog.Lines.Clear(); }
                    else if (DefenseMode.On) { StartDefense(); RangeLog.Lines.Clear(); }
                    else { SpawnPlayer(); SpawnTargets(); RangeLog.Lines.Clear(); OpenSpawnSelect(); }
                }
                if (map != null && map.SpawnSelect)
                {
                    GUILayout.Space(6);
                    if (GUILayout.Button("Startpunkt waehlen", btn, GUILayout.Height(52))) { Pause(false); OpenSpawnSelect(); }
                }
                GUILayout.Space(6);
                if (GUILayout.Button("Hauptmenue (Panzer/Karte wechseln)", btn, GUILayout.Height(52))) ShowMenu();
            }
            GUILayout.Space(6);
            if (GUILayout.Button("Einstellungen", btn, GUILayout.Height(52))) settingsOpen = true;
            GUILayout.Space(6);
            if (GUILayout.Button("Beenden", btn, GUILayout.Height(52))) quitAsk = true;
            GUILayout.EndArea();
        }

        // ================= Einstellungen =================
        bool settingsOpen;
        int settingsTab;

        // ---- Entwickler-Modus: nur mit Code. Gespeichert ist nur die SHA-256-Pruefsumme (Repo ist oeffentlich).
        // Neuen Code setzen: Pruefsumme des neuen Codes (kleingeschrieben, ohne Leerzeichen) hier eintragen.
        const string DevCodeHash = "e5f61398529f62857f1237dea1b7f293a1102d202cd724ea5804bee9f1644e86";
        string devCode = "", devCodeMsg = "";
        static bool DevCodeOk(string code)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] h = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes((code ?? "").Trim().ToLowerInvariant()));
                var sb = new System.Text.StringBuilder();
                foreach (byte b in h) sb.Append(b.ToString("x2"));
                return sb.ToString() == DevCodeHash;
            }
        }
        Vector2 settingsScroll;
        GUIStyle rowLabel, valueLabel, tabBtn, tabSel, note;

        void CloseSettings()
        {
            settingsOpen = false;
            GameSettings.Save();
        }

        void DrawSettings(float W, float H)
        {
            if (rowLabel == null)
            {
                rowLabel = new GUIStyle(text) { fontSize = 17, alignment = TextAnchor.MiddleLeft, wordWrap = false };
                valueLabel = new GUIStyle(rowLabel) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                note = new GUIStyle(small) { wordWrap = true };
                tabBtn = new GUIStyle(btn) { alignment = TextAnchor.MiddleCenter, fontSize = 18 };
                tabSel = new GUIStyle(btnSel) { alignment = TextAnchor.MiddleCenter, fontSize = 18 };
            }
            GUI.DrawTexture(new Rect(0, 0, W, H), texShade);
            var r = new Rect(W / 2f - 480, 70, 960, 940);
            GUI.Box(r, GUIContent.none, panel);
            GUILayout.BeginArea(new Rect(r.x + 28, r.y + 22, r.width - 56, r.height - 44));
            GUILayout.Label("EINSTELLUNGEN", head);
            GUILayout.Space(8);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Grafik", settingsTab == 0 ? tabSel : tabBtn, GUILayout.Height(44))) settingsTab = 0;
            if (GUILayout.Button("Anzeige", settingsTab == 1 ? tabSel : tabBtn, GUILayout.Height(44))) settingsTab = 1;
            if (GUILayout.Button("Steuerung", settingsTab == 2 ? tabSel : tabBtn, GUILayout.Height(44))) settingsTab = 2;
            GUILayout.EndHorizontal();
            GUILayout.Space(14);

            settingsScroll = GUILayout.BeginScrollView(settingsScroll, GUILayout.Height(690));
            bool changed = false, custom = false;
            if (settingsTab == 0)
            {
                int p = GameSettings.Preset;
                if (Selector("Qualitaetsstufe", ref p, GameSettings.PresetNames, 0, 3)) { GameSettings.ApplyPreset(p); changed = true; }
                GUILayout.Label("Grafikkarte: " + SystemInfo.graphicsDeviceName + (GameSettings.IsWeakGpu() ? "  (im Prozessor eingebaut - \"Niedrig\" oder \"Mittel\" empfohlen)" : ""), note);
                GUILayout.Space(10);
                float sc = GameSettings.RenderScale * 100f;
                if (Slider("Render-Aufloesung", ref sc, 50f, 200f, $"{sc:0} %", 5f)) { GameSettings.RenderScale = sc / 100f; custom = true; }
                GUILayout.Label("Ueber 100 % wird intern hoeher gerechnet und verkleinert (schaerfer, kostet viel Grafikleistung). Unter 100 % schneller.", note);
                if (GameSettings.RenderScale < 0.99f && Toggle("Hochskalieren mit FSR", ref GameSettings.Fsr)) custom = true;
                if (Selector("Kantenglaettung", ref GameSettings.AntiAliasing, GameSettings.AaNames)) custom = true;
                if (Selector("Schatten", ref GameSettings.Shadows, GameSettings.ShadowNames)) custom = true;
                if (Selector("Bildeffekte (Licht, Farbe, SSAO, Dunst)", ref GameSettings.Effects, GameSettings.EffectNames)) custom = true;
                if (Selector("Tageszeit", ref GameSettings.TimeOfDay, Visuals.TimeNames)) changed = true;
                GUILayout.Label("Tageszeit: Sonnenstand, Licht und Dunst (Morgen mit Bodennebel). Nur bei dir sichtbar.", note);

                GUILayout.Space(10);
                GUILayout.Label("WEIZEN UND SICHTWEITE", head);
                float d = GameSettings.WheatDensity * 100f;
                if (Slider("Weizen-Dichte", ref d, 25f, 100f, $"{d:0} %", 5f)) { GameSettings.WheatDensity = d / 100f; custom = true; }
                if (Slider("3D-Halme bis", ref GameSettings.WheatDistance, 40f, 105f, $"{GameSettings.WheatDistance:0} m", 5f)) custom = true;
                if (Slider("Weizen in der Ferne bis", ref GameSettings.ViewDistance, 300f, 1000f, $"{GameSettings.ViewDistance:0} m", 50f)) custom = true;
                if (Slider("Weizen-Schatten bis", ref GameSettings.WheatShadows, 0f, 25f, GameSettings.WheatShadows < 1f ? "aus" : $"{GameSettings.WheatShadows:0} m", 1f)) custom = true;
            }
            else if (settingsTab == 1)
            {
                var res = GameSettings.Resolutions();
                var names = new string[res.Count + 1];
                names[0] = $"Bildschirm ({Screen.currentResolution.width} x {Screen.currentResolution.height})";
                int idx = 0;
                for (int i = 0; i < res.Count; i++)
                {
                    names[i + 1] = $"{res[i].x} x {res[i].y}";
                    if (res[i].x == GameSettings.ResW && res[i].y == GameSettings.ResH) idx = i + 1;
                }
                if (Selector("Aufloesung", ref idx, names))
                {
                    GameSettings.ResW = idx == 0 ? 0 : res[idx - 1].x;
                    GameSettings.ResH = idx == 0 ? 0 : res[idx - 1].y;
                    GameSettings.Apply(true);
                }
                if (Selector("Fenstermodus", ref GameSettings.WindowMode, GameSettings.WindowNames)) GameSettings.Apply(true);
                if (Application.isEditor)
                    GUILayout.Label("Hinweis: Aufloesung und Fenstermodus wirken erst im fertigen Spiel. Im Editor bestimmt das Game-Fenster die Aufloesung.", note);
                GUILayout.Space(10);
                if (Toggle("VSync (kein Bildreissen)", ref GameSettings.VSync)) changed = true;
                if (!GameSettings.VSync)
                {
                    int fi = System.Array.IndexOf(GameSettings.FpsSteps, GameSettings.FpsLimit);
                    if (fi < 0) fi = 0;
                    var fn = new string[GameSettings.FpsSteps.Length];
                    for (int i = 0; i < fn.Length; i++) fn[i] = GameSettings.FpsSteps[i] == 0 ? "unbegrenzt" : GameSettings.FpsSteps[i] + " FPS";
                    if (Selector("Bildrate begrenzen", ref fi, fn)) { GameSettings.FpsLimit = GameSettings.FpsSteps[fi]; changed = true; }
                }
                GUILayout.Space(10);
                float ui = GameSettings.UiScale * 100f;
                if (Slider("UI-Groesse im Spiel", ref ui, 75f, 150f, $"{ui:0} %", 5f)) GameSettings.UiScale = ui / 100f;
                GUILayout.Label("Anzeigen im Spiel (Panzer-Info, Hilfe, F3) wachsen automatisch mit der Aufloesung mit; hier zusaetzlich groesser oder kleiner stellen.", note);
                GUILayout.Space(10);
                bool dev = DevMetrics.Visible;
                if (Toggle("Entwickler-Anzeige (F3)", ref dev)) DevMetrics.Visible = dev;
                if (GameSettings.DevMode)
                {
                    // eingeschaltet: einfach wieder ausschalten
                    bool on = true;
                    if (Toggle("Entwickler-Modus (Test-Fahrzeuge, z. B. Wiesel)", ref on) && !on)
                    {
                        GameSettings.DevMode = false; changed = true;
                        if (Tanks[tankIndex]().devOnly) { tankIndex = 0; nationTab = -1; BuildPreview(); }
                    }
                }
                else
                {
                    // einschalten nur mit Code
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("Entwickler-Modus - Code:", rowLabel ?? text, GUILayout.Width(260));
                    devCode = GUILayout.PasswordField(devCode, '*', 32, GUILayout.Width(200), GUILayout.Height(34));
                    if (GUILayout.Button("Freischalten", btn, GUILayout.Width(170), GUILayout.Height(38)))
                    {
                        if (DevCodeOk(devCode)) { GameSettings.DevMode = true; changed = true; devCodeMsg = "Entwickler-Modus an."; }
                        else devCodeMsg = "Falscher Code.";
                        devCode = "";
                    }
                    GUILayout.EndHorizontal();
                    if (devCodeMsg.Length > 0) GUILayout.Label(devCodeMsg, note);
                }
                GUILayout.Label("Zeigt Fahrzeuge, die noch in Arbeit sind, in der Panzerauswahl.", note);
            }
            else
            {
                if (Slider("Sichtfeld (3. Person)", ref GameSettings.Fov, 50f, 90f, $"{GameSettings.Fov:0}°", 1f)) changed = true;
                GUILayout.Label("Das Visier hat immer das echte Sichtfeld des jeweiligen Zielfernrohrs.", note);
                if (Slider("Mausempfindlichkeit", ref GameSettings.MouseSens, 0.2f, 3f, $"{GameSettings.MouseSens:0.00}", 0.05f)) changed = true;
                if (Toggle("Maus Y umkehren", ref GameSettings.InvertY)) changed = true;
                if (Toggle("Trefferkamera (eigene Treffer mit Roentgenblick)", ref GameSettings.HitCam)) changed = true;
            }
            GUILayout.EndScrollView();
            if (custom) { GameSettings.Preset = 4; changed = true; }
            if (changed) GameSettings.Apply(false);

            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Standard (Hoch)", btn, GUILayout.Height(50), GUILayout.Width(260)))
            {
                GameSettings.ApplyPreset(2); GameSettings.Fov = 60f; GameSettings.MouseSens = 1f; GameSettings.InvertY = false; GameSettings.UiScale = 1f;
                GameSettings.Apply(false);
            }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Speichern & zurueck", big, GUILayout.Height(50), GUILayout.Width(320))) CloseSettings();
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        bool Selector(string label, ref int value, string[] names, int min = 0, int max = -1)
        {
            if (max < 0) max = names.Length - 1;
            int old = value;
            GUILayout.BeginHorizontal(GUILayout.Height(44));
            GUILayout.Label(label, rowLabel, GUILayout.Width(300), GUILayout.Height(40));
            if (GUILayout.Button("<", btn, GUILayout.Width(48), GUILayout.Height(40))) value = value <= min ? max : value - 1;
            GUILayout.Label(names[Mathf.Clamp(value, 0, names.Length - 1)], valueLabel, GUILayout.Height(40), GUILayout.ExpandWidth(true));
            if (GUILayout.Button(">", btn, GUILayout.Width(48), GUILayout.Height(40))) value = value >= max ? min : value + 1;
            GUILayout.EndHorizontal();
            return value != old;
        }

        bool Slider(string label, ref float value, float min, float max, string shown, float step)
        {
            float old = value;
            GUILayout.BeginHorizontal(GUILayout.Height(40));
            GUILayout.Label(label, rowLabel, GUILayout.Width(300), GUILayout.Height(36));
            GUILayout.BeginVertical();
            GUILayout.Space(14);
            float v = GUILayout.HorizontalSlider(value, min, max, GUILayout.ExpandWidth(true));
            GUILayout.EndVertical();
            GUILayout.Label(shown, valueLabel, GUILayout.Width(130), GUILayout.Height(36));
            GUILayout.EndHorizontal();
            value = Mathf.Clamp(Mathf.Round(v / step) * step, min, max);
            return Mathf.Abs(value - old) > 1e-4f;
        }

        bool Toggle(string label, ref bool value)
        {
            bool old = value;
            GUILayout.BeginHorizontal(GUILayout.Height(44));
            GUILayout.Label(label, rowLabel, GUILayout.Width(300), GUILayout.Height(40));
            if (GUILayout.Button(value ? "An" : "Aus", value ? btnSel : btn, GUILayout.Width(120), GUILayout.Height(40))) value = !value;
            GUILayout.EndHorizontal();
            return value != old;
        }

        static string AmmoList(TankSpec s)
        {
            int[] list = s.ammo != null && s.ammo.Length > 0 ? s.ammo : new[] { s.ammoIndex };
            var parts = new string[list.Length];
            for (int i = 0; i < list.Length; i++)
                parts[i] = $"[{i + 1}] {AmmoLibrary.All[list[i]].name} ({AmmoLibrary.All[list[i]].type})";
            return string.Join("  ·  ", parts);
        }

        static string TankInfo(TankSpec s)
        {
            var a = AmmoLibrary.All[s.ammoIndex];
            Ballistics.SimulateFlat(a, 100f, out float v100, out _, out _);
            Ballistics.SimulateFlat(a, 1000f, out float v1000, out _, out _);
            string Arm(Armor x) => $"{x.mm:0} mm" + (x.angle > 1f ? $" @ {x.angle:0}°" : "");
            return
                $"<b>{s.massT:0} t</b>  ·  {s.powerPS:0} PS  ·  {s.maxSpeedKmh:0} km/h\n" +
                $"Turm: {s.traverseDegS:0}°/s  ·  Laden: {s.reloadS:0.0} s\n\n" +
                $"<b>Kanone:</b> {a.gun}\n" +
                $"Munition: {AmmoList(s)}\n" +
                $"Durchschlag: <b>{Penetration.FlatPenetration(a, v100):0} mm</b> (100 m)  ·  {Penetration.FlatPenetration(a, v1000):0} mm (1 km)\n\n" +
                $"<b>Panzerung Wanne</b>\nFront {Arm(s.hullFront)}  ·  Seite {Arm(s.hullSide)}  ·  Heck {Arm(s.hullRear)}\n" +
                $"<b>Panzerung Turm</b>\nFront {Arm(s.turretFront)}  ·  Seite {Arm(s.turretSide)}  ·  Blende {Arm(s.mantlet)}";
        }

        // ---- Beenden erst nach Rueckfrage ----
        bool quitAsk;
        void DrawQuitAsk(float W, float H)
        {
            GUI.DrawTexture(new Rect(0, 0, W, H), texShade);
            var r = new Rect(W / 2f - 260, H / 2f - 110, 520, 220);
            GUI.Box(r, GUIContent.none, panel);
            GUI.Label(new Rect(r.x + 30, r.y + 26, r.width - 60, 50), "WIRKLICH BEENDEN?", head);
            GUI.Label(new Rect(r.x + 30, r.y + 76, r.width - 60, 30), state == State.Menu ? "Das Spiel wird geschlossen." : "Die laufende Runde geht verloren, das Spiel wird geschlossen.", text);
            if (GUI.Button(new Rect(r.x + 30, r.y + 140, 220, 52), "Ja, beenden", btn)) Quit();
            if (GUI.Button(new Rect(r.x + 270, r.y + 140, 220, 52), "Nein", btnSel)) quitAsk = false;
            var e = Event.current;
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { quitAsk = false; e.Use(); }   // Menue: Esc = Nein
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
