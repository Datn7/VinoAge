using System;
using System.Collections.Generic;
using UnityEngine;

namespace VinoAge.Gameplay
{
    /// <summary>The system message log ("You picked up ...", "You earned ... XP"), shown on the HUD and in the menu.</summary>
    public static class SystemLog
    {
        public struct Entry { public string text; public float time; }

        public const int Capacity = 60;
        static readonly List<Entry> entries = new List<Entry>();
        public static IReadOnlyList<Entry> Entries => entries;
        public static event Action<string> Added;

        public static void Add(string text)
        {
            entries.Add(new Entry { text = text, time = Time.time });
            if (entries.Count > Capacity) entries.RemoveAt(0);
            Added?.Invoke(text);
        }

        public static void Clear() => entries.Clear();
    }
}
