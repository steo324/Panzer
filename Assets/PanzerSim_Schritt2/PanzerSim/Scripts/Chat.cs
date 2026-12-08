using System.Collections.Generic;
using UnityEngine;

namespace PanzerSim
{
    /// <summary>
    /// Chat im Mehrspieler: Enter oeffnet die Eingabe, Enter sendet, Esc bricht ab. "/t Text" geht nur an das eigene Team.
    /// Der Server setzt den Absender (Name aus der Anmeldung) und verteilt an alle; Teamnachrichten zeigen nur Teammitglieder an.
    /// Waehrend getippt wird, ruhen die Spieltasten (Inp.Typing). Die letzten Nachrichten stehen unten links ueber dem Protokoll.
    /// </summary>
    public static class Chat
    {
        public const int MaxLen = 120;
        struct Msg { public string from, text; public int team; public bool teamOnly; public float time; }
        static readonly List<Msg> msgs = new List<Msg>();
        static bool open, focusSet;
        static string input = "";
        static Runner runner;
        public static bool IsOpen => open;
        public static int Count => msgs.Count;

        public static void Ensure() { if (runner == null) { var go = new GameObject("Chat"); Object.DontDestroyOnLoad(go); runner = go.AddComponent<Runner>(); } }

        /// <summary>Text saeubern: keine Formatierung (Rich Text), keine Zeilenumbrueche, Laenge begrenzt.</summary>
        public static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("<", "‹").Replace(">", "›").Replace("\n", " ").Replace("\r", " ").Trim();
            return s.Length > MaxLen ? s.Substring(0, MaxLen) : s;
        }

        /// <summary>Vom Server: Nachricht anzeigen (Teamnachrichten nur fuer das eigene Team).</summary>
        public static void Receive(string from, int team, bool teamOnly, string text)
        {
            if (NetSync.Headless) return;
            if (teamOnly && team != TankController.LocalTeam) return;
            Ensure();
            msgs.Add(new Msg { from = Clean(from), text = Clean(text), team = team, teamOnly = teamOnly, time = Time.unscaledTime });
            while (msgs.Count > 40) msgs.RemoveAt(0);
        }

        public static void Clear() { msgs.Clear(); Close(); }

        static void Close() { open = false; input = ""; Inp.Typing = false; }

        static void Send()
        {
            string t = input.Trim();
            bool team = false;
            if (t.StartsWith("/t ") || t.StartsWith("/team ")) { team = true; t = t.Substring(t.IndexOf(' ') + 1); }
            t = Clean(t);
            if (t.Length > 0 && NetSession.Instance != null) NetSession.Instance.SendChat(t, team);
            Close();
        }

        class Runner : MonoBehaviour
        {
            GUIStyle st, field;
            void Update()
            {
                var gm = GameManager.Instance;
                bool can = NetSync.Active && gm != null && gm.InGame && !NetSync.Headless;
                if (!can) { if (open) Close(); return; }
                if (!open && (Inp.RawDown(KeyCode.Return) || Inp.RawDown(KeyCode.KeypadEnter)) && Cursor.lockState == CursorLockMode.Locked)
                { open = true; focusSet = false; input = ""; Inp.Typing = true; }
            }

            void OnGUI()
            {
                var gm = GameManager.Instance;
                if (NetSync.Headless || gm == null || !gm.InGame || !NetSync.Active) return;
                float k = GameSettings.UiFactor;
                if (st == null) { st = new GUIStyle(GUI.skin.label) { richText = true, wordWrap = true }; field = new GUIStyle(GUI.skin.textField); }
                st.fontSize = Mathf.RoundToInt(15 * k); field.fontSize = Mathf.RoundToInt(16 * k);
                float x = 16f * k, w = 560f * k, lineH = 21f * k;
                float baseY = Screen.height - 190f * k;   // ueber dem Protokoll unten links
                // Nachrichten (aelteste oben); geschlossen: nur die letzten 15 s
                int shown = 0;
                for (int i = msgs.Count - 1; i >= 0 && shown < 8; i--)
                {
                    var m = msgs[i];
                    float age = Time.unscaledTime - m.time;
                    if (!open && age > 15f) continue;
                    float a = open ? 1f : Mathf.Clamp01((15f - age) / 3f);
                    string col = m.team == 0 ? "#8bf" : "#f88";
                    string line = $"<color={col}><b>{(m.teamOnly ? "[Team] " : "")}{m.from}:</b></color> {m.text}";
                    float y = baseY - (shown + 1) * lineH - (open ? 34f * k : 0f);
                    GUI.color = new Color(0f, 0f, 0f, 0.75f * a); GUI.Label(new Rect(x + 1, y + 1, w, lineH), StripTags(line), st);
                    GUI.color = new Color(1f, 1f, 1f, a); GUI.Label(new Rect(x, y, w, lineH), line, st);
                    shown++;
                }
                GUI.color = Color.white;
                if (!open) return;
                var e = Event.current;
                if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)) { Send(); e.Use(); return; }
                if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { Close(); e.Use(); return; }
                var r = new Rect(x, baseY - 30f * k, w, 28f * k);
                GUI.color = new Color(0f, 0f, 0f, 0.6f); GUI.DrawTexture(new Rect(r.x - 4, r.y - 4, r.width + 8, r.height + 8), Texture2D.whiteTexture); GUI.color = Color.white;
                GUI.SetNextControlName("chatfeld");
                input = GUI.TextField(r, input, MaxLen, field);
                if (!focusSet) { GUI.FocusControl("chatfeld"); focusSet = true; }
                GUI.Label(new Rect(x, r.yMax + 2f, w, 20f * k), "<color=#ccc>Enter: senden   Esc: abbrechen   /t Text: nur Team</color>", st);
            }

            static string StripTags(string s) => System.Text.RegularExpressions.Regex.Replace(s, "<.*?>", "");
        }

        /// <summary>Test: Nachricht wie getippt senden.</summary>
        public static void BenchSend(string text) { input = text; Send(); }
        public static string LastText => msgs.Count > 0 ? $"{msgs[msgs.Count - 1].from}: {msgs[msgs.Count - 1].text}" : "-";
    }
}
