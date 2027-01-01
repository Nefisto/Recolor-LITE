using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Nefisto.Recolor
{
    // The Keep colours of each image, by GUID so they survive a rename or a move. An image with none has no
    // entry. Kept as JSON in ProjectSettings, as RecolorFileNames, so Recolor and the copy inside Recolor Pro
    // both read it.
    internal static class RecolorKeptColours
    {
        internal const string Path = "ProjectSettings/RecolorKeptColours.json";

        [Serializable]
        internal class Entry
        {
            public string imageGuid;
            public float tolerance = RecolorWindow.DefaultKeepTolerance;
            public List<Color32> colours = new();
        }

        [Serializable]
        private class Data
        {
            public List<Entry> entries = new();
        }

        private static Data data;

        private static Data Loaded => data ??= Load();

        private static Data Load ()
        {
            try
            {
                if (File.Exists(Path))
                    return JsonUtility.FromJson<Data>(File.ReadAllText(Path)) ?? new Data();
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[Recolor] Couldn't read {Path}, so the Keep colours set per image start over: {exception.Message}");
            }

            return new Data();
        }

        internal static Entry Find (string guid) => Loaded.entries.FirstOrDefault(each => each.imageGuid == guid);

        // Writes only when something changed, so it can be asked at any time.
        internal static void Set (string guid, List<Color32> colours, float tolerance)
        {
            if (string.IsNullOrEmpty(guid))
                return;

            var entry = Find(guid);

            if (entry == null ? colours.Count == 0 : Mathf.Approximately(entry.tolerance, tolerance) && entry.colours.SequenceEqual(colours))
                return;

            Loaded.entries.Remove(entry);

            if (colours.Count > 0)
                Loaded.entries.Add(new Entry { imageGuid = guid, tolerance = tolerance, colours = new List<Color32>(colours) });

            File.WriteAllText(Path, JsonUtility.ToJson(Loaded, true));
        }
    }
}
