using System;
using UnityEngine;

namespace VinoAge.Online
{
    /// <summary>
    /// Where the progress and bag saves go. Offline (training, editor without a realm) they
    /// stay in PlayerPrefs; online they live in memory, arrive from the realm on join, and
    /// every change is reported back so the server stores it on the backend.
    ///
    /// Transitional: the client still computes its own progress and the server only
    /// sanity-checks it. Moving the rules onto the server is the next online milestone.
    /// </summary>
    public static class SaveStore
    {
        public const string Progress = "progress", Inventory = "inventory";

        static CharacterState online;

        /// <summary>Fires when a slot changes while online (the realm client sends it on).</summary>
        public static event Action Dirty;

        public static bool IsOnline => online != null;

        public static void BeginOnline(string stateJson)
        {
            online = new CharacterState();
            if (!string.IsNullOrEmpty(stateJson))
            {
                try { online = JsonUtility.FromJson<CharacterState>(stateJson) ?? new CharacterState(); }
                catch (Exception e) { Debug.LogWarning("[VinoAge] Character state unreadable, starting fresh: " + e.Message); }
            }
        }

        public static void EndOnline() => online = null;

        public static string Snapshot() => online == null ? "{}" : JsonUtility.ToJson(online);

        public static string Load(string slot, string offlineKey)
        {
            if (online == null) return PlayerPrefs.GetString(offlineKey, "");
            return slot == Progress ? online.progress : online.inventory;
        }

        public static void Save(string slot, string offlineKey, string json)
        {
            if (online == null)
            {
                PlayerPrefs.SetString(offlineKey, json);
                PlayerPrefs.Save();
                return;
            }
            if (slot == Progress) online.progress = json; else online.inventory = json;
            Dirty?.Invoke();
        }
    }
}
