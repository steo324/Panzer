using System;
using System.Collections.Generic;
using Unity.Services.CloudSave;
using Unity.Services.CloudSave.Models;
using UnityEngine;

namespace PanzerSim
{
    /// <summary>
    /// Freundesliste (nur mit Konto): Namen werden beim eigenen Spieler gespeichert (Cloud Save, privat, "freunde").
    /// Online-Status: jeder angemeldete Spieler schreibt alle 2 Minuten "zuletzt" und "spielt" (Beitrittscode des Spiels,
    /// in dem er gerade ist) in seine oeffentlichen Daten. Die Liste fragt die Freunde ueber den Namens-Index ab:
    /// online = innerhalb von 4 Minuten gesehen; spielt ein Freund in einem Spiel mit Code, kann man direkt beitreten.
    /// </summary>
    public static class Friends
    {
        [Serializable] class Saved { public List<string> names = new List<string>(); }
        public class Entry { public string name; public bool exists = true, online; public string lastSeen = "", playingCode = "", playingName = ""; }
        public static readonly List<Entry> List = new List<Entry>();
        public static string Message = "";
        public static bool Busy;
        static List<string> names = new List<string>();
        static bool loaded;
        static string loadedFor = "";
        static float beatTimer;
        static string lastPlaying = null;

        static bool Online => Accounts.LoggedIn && !PlayerStats.TestMode;

        /// <summary>Herzschlag (GameManager ruft jede Frame): "zuletzt" und das aktuelle Spiel oeffentlich machen.</summary>
        public static void Tick(float dt, string playingCode, string playingName)
        {
            if (!Online) return;
            string me = Accounts.PlayerId;
            if (loadedFor != me) { loaded = false; loadedFor = me; Load(); }
            beatTimer -= dt;
            string playing = string.IsNullOrEmpty(playingCode) ? "" : playingCode + "|" + playingName;
            if (beatTimer > 0f && playing == lastPlaying) return;
            beatTimer = 120f; lastPlaying = playing;
            Beat(playing);
        }

        static async void Beat(string playing)
        {
            try
            {
                await CloudSaveService.Instance.Data.Player.SaveAsync(new Dictionary<string, object>
                    { { "zuletzt", DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm") }, { "spielt", playing } },
                    new Unity.Services.CloudSave.Models.Data.Player.SaveOptions(new Unity.Services.CloudSave.Models.Data.Player.PublicWriteAccessClassOptions()));
            }
            catch (Exception e) { Debug.LogWarning("[Freunde] Herzschlag: " + e.Message); }
        }

        static async void Load()
        {
            names = new List<string>();
            try
            {
                var r = await CloudSaveService.Instance.Data.Player.LoadAsync(new HashSet<string> { "freunde" });
                if (r.TryGetValue("freunde", out var it)) names = (JsonUtility.FromJson<Saved>(it.Value.GetAs<string>()) ?? new Saved()).names;
                loaded = true;
                Refresh();
            }
            catch (Exception e) { Debug.LogWarning("[Freunde] Laden: " + e.Message); Message = "Freundesliste konnte nicht geladen werden."; }
        }

        static async void SaveNames()
        {
            try { await CloudSaveService.Instance.Data.Player.SaveAsync(new Dictionary<string, object> { { "freunde", JsonUtility.ToJson(new Saved { names = names }) } }); }
            catch (Exception e) { Debug.LogWarning("[Freunde] Speichern: " + e.Message); Message = "Speichern fehlgeschlagen."; }
        }

        /// <summary>Freund per Kontoname hinzufuegen (nur, wenn es das Konto gibt).</summary>
        public static async void Add(string name)
        {
            if (!Online) { Message = "Freunde nur mit Konto (angemeldet)."; return; }
            name = (name ?? "").Trim().ToLowerInvariant();
            if (name.Length < 3) { Message = "Name zu kurz."; return; }
            if (string.Equals(name, Accounts.Username, StringComparison.OrdinalIgnoreCase)) { Message = "Das bist du selbst."; return; }
            if (names.Contains(name)) { Message = $"{name} ist schon in der Liste."; return; }
            Busy = true; Message = "Suche ...";
            try
            {
                var e = await Query(name);
                if (e == null) { Message = $"Kein Konto mit dem Namen \"{name}\"."; Busy = false; return; }
                names.Add(name); SaveNames();
                Message = $"{name} hinzugefuegt.";
            }
            catch (Exception ex) { Message = "Suche fehlgeschlagen: " + ex.Message; }
            Busy = false;
            Refresh();
        }

        public static void Remove(string name) { names.Remove(name); SaveNames(); List.RemoveAll(e => e.name == name); }

        static async System.Threading.Tasks.Task<Entry> Query(string name)
        {
            var q = new Query(new List<FieldFilter> { new FieldFilter("name", name, FieldFilter.OpOptions.EQ, true) },
                new HashSet<string> { "name", "zuletzt", "spielt" }, 0, 1);
            var page = await CloudSaveService.Instance.Data.Player.QueryAsync(q, new Unity.Services.CloudSave.Models.Data.Player.QueryOptions());
            if (page.Count == 0) return null;
            var en = new Entry { name = name };
            foreach (var it in page[0].Data)
            {
                string v = ""; try { v = it.Value.GetAs<string>(); } catch { }
                if (it.Key == "zuletzt") en.lastSeen = v;
                else if (it.Key == "spielt" && v.Contains("|")) { en.playingCode = v.Substring(0, v.IndexOf('|')); en.playingName = v.Substring(v.IndexOf('|') + 1); }
            }
            if (DateTime.TryParseExact(en.lastSeen, "yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out var seen))
                en.online = (DateTime.UtcNow - seen).TotalMinutes < 4.5;
            if (!en.online) { en.playingCode = ""; en.playingName = ""; }
            return en;
        }

        /// <summary>Status aller Freunde neu abfragen.</summary>
        public static async void Refresh()
        {
            if (!Online) { Message = "Freunde nur mit Konto (angemeldet)."; List.Clear(); return; }
            if (!loaded || Busy) return;
            Busy = true;
            var res = new List<Entry>();
            foreach (var n in names.ToArray())
            {
                try { res.Add(await Query(n) ?? new Entry { name = n, exists = false }); }
                catch (Exception e) { res.Add(new Entry { name = n, lastSeen = "?" }); Debug.LogWarning("[Freunde] " + e.Message); }
            }
            res.Sort((a, b) => a.online != b.online ? b.online.CompareTo(a.online) : string.CompareOrdinal(a.name, b.name));
            List.Clear(); List.AddRange(res);
            if (Message == "Suche ..." || Message.StartsWith("Lade")) Message = "";
            Busy = false;
        }

        public static string StatusText(Entry e)
        {
            if (!e.exists) return "<color=#f77>Konto nicht gefunden</color>";
            if (e.online) return string.IsNullOrEmpty(e.playingCode) ? "<color=#6f6>online</color> (im Menue)" : $"<color=#6f6>spielt</color> {e.playingName}";
            if (string.IsNullOrEmpty(e.lastSeen)) return "<color=#999>noch nie gesehen</color>";
            if (DateTime.TryParseExact(e.lastSeen, "yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AssumeUniversal, out var t))
                return $"<color=#999>zuletzt {t.ToLocalTime():dd.MM. HH:mm}</color>";
            return "<color=#999>offline</color>";
        }
    }
}
