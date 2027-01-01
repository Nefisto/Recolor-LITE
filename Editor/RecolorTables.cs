using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Nefisto.Recolor
{
    // The tables stored in the Palette swap of Recolor (free), by the GUID of their image so they survive a rename
    // or a move. Kept as JSON in ProjectSettings, as RecolorKeptColours, so Recolor Pro reads them too.
    internal static class RecolorTables
    {
        internal const string Path = "ProjectSettings/RecolorTables.json";

        // An exact colour of the image, and the one that takes its place.
        [Serializable]
        internal struct Swap
        {
            public Color32 from;
            public Color32 to;
        }

        [Serializable]
        internal class Table
        {
            public string imageGuid;
            public string name;
            public List<Swap> swaps = new();

            // Recolor Pro has it in its own list since, where it can have been changed or taken out.
            public bool inPro;
        }

        [Serializable]
        private class Data
        {
            public List<Table> tables = new();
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
                Debug.LogWarning($"[Recolor] Couldn't read {Path}, so the stored tables start over: {exception.Message}");
            }

            return new Data();
        }

        internal static List<Table> Of (string guid) => Loaded.tables.Where(table => table.imageGuid == guid).ToList();

        // One with the same name is replaced, in its place.
        internal static void Store (string guid, string name, IEnumerable<Swap> swaps)
        {
            var table = Loaded.tables.FirstOrDefault(each => each.imageGuid == guid && string.Equals(each.name, name, StringComparison.OrdinalIgnoreCase));

            if (table == null)
                Loaded.tables.Add(table = new Table { imageGuid = guid });

            table.name = name;
            table.swaps = swaps.ToList();
            table.inPro = false;
            Write();
        }

        internal static void Remove (Table table)
        {
            Loaded.tables.Remove(table);
            Write();
        }

        // The ones of an image Pro doesn't have yet. It's asked once for each.
        internal static List<Table> TakeForPro (string guid)
        {
            var tables = Of(guid).Where(table => !table.inPro).ToList();

            foreach (var table in tables)
                table.inPro = true;

            if (tables.Count > 0)
                Write();

            return tables;
        }

        private static void Write () => File.WriteAllText(Path, JsonUtility.ToJson(Loaded, true));
    }
}
