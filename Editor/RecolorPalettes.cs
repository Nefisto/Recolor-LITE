using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Nefisto.Recolor
{
    // The palette swaps saved in the Recolor window, for every image of the project. Each one keeps the new
    // colours, the groups and how they were made, so loading it brings the table back as it was. Kept in ProjectSettings,
    // out of the project's Assets, and shared through version control with it: as JSON, which names no script, so
    // Recolor and the copy inside Recolor Pro both read it.
    internal class RecolorPalettes : ScriptableObject
    {
        internal const string Path = "ProjectSettings/RecolorPalettes.json";

        // Spread over the pixels of a colour, so one of them drawn over doesn't pass for a recolour.
        internal const int PointsPerColour = 5;

        private static RecolorPalettes loaded;

        // An object, for Undo. It stays through script reloads, as the steps to undo do.
        internal static RecolorPalettes instance
        {
            get
            {
                if (loaded != null)
                    return loaded;

                loaded = Resources.FindObjectsOfTypeAll<RecolorPalettes>().FirstOrDefault();

                if (loaded != null)
                    return loaded;

                loaded = CreateInstance<RecolorPalettes>();
                loaded.hideFlags = HideFlags.HideAndDontSave;
                loaded.Load();

                return loaded;
            }
        }

        // The file couldn't be read: it's kept under another name before a new one takes its place.
        private bool isBroken;

        private void Load ()
        {
            try
            {
                if (File.Exists(Path))
                    JsonUtility.FromJsonOverwrite(File.ReadAllText(Path), this);
            }
            catch (Exception exception)
            {
                isBroken = true;
                Debug.LogWarning($"[Recolor] Couldn't read {Path}, so the palettes start over. The next change keeps that file as {Path}.bak: {exception.Message}");
            }
        }

        internal void Save ()
        {
            if (isBroken && File.Exists(Path))
                File.Copy(Path, Path + ".bak", true);

            isBroken = false;
            File.WriteAllText(Path, Compact(JsonUtility.ToJson(this, true)));
        }

        // A line for each colour, not for each of its channels: an image can have thousands.
        private static string Compact (string json)
        {
            var compact = new StringBuilder(json.Length);
            var inColour = false;

            foreach (var line in json.Split('\n'))
            {
                var part = line.Trim();
                var isChannel = part.Length > 4 && part[0] == '"' && part[2] == '"' && "rgba".IndexOf(part[1]) >= 0;

                // The channels, and the bracket after the last one, go on the line before.
                if (isChannel || inColour)
                    compact.Append(' ').Append(part);
                else
                    compact.Append(compact.Length > 0 ? "\n" : "").Append(line.TrimEnd('\r'));

                inColour = isChannel;
            }

            return compact.ToString();
        }

        // An exact colour of an image, and the one that takes its place.
        [Serializable]
        internal struct Swap
        {
            public Color32 from;
            public Color32 to;
        }

        [Serializable]
        internal class Palette
        {
            // The image the palette belongs to, by GUID so it survives a rename or a move.
            public string imageGuid;
            public string name;

            // Left out of the sheet and the images.
            public bool off;

            // Every colour that changes, shades included, for any image that has them.
            public List<Swap> swaps = new();

            // The groups and what was set in them, for an image with the same colours to get back.
            public List<PaletteGroup> groups = new();
            public List<PalettePin> pins = new();
            public List<PaletteMove> moves = new();
            public List<Color32> leads = new();

            // Stored with Exact colours on, where the shades don't follow.
            public bool exact;

            // Stored without Recolor Pro, where the colours aren't grouped: Pro groups them when it has it.
            public bool flat;

            // How the colours were grouped: see PaletteGroups.Make.
            public float similarity = PaletteGroups.DefaultSimilarity;
            public float outline = PaletteGroups.DefaultOutline;
            public float greys = PaletteGroups.DefaultGreys;

            // The image it was stored from: its width, which of its pixels aren't clear, and for each colour of the groups,
            // in order, PointsPerColour pixels that had it. They tell what each colour is now, after the image
            // was recoloured. Empty before 1.3.0.
            public int width;
            public string drawing = "";
            public List<int> points = new();
        }

        // The table of an image as it was left, kept without storing it.
        [Serializable]
        internal class Table : Palette
        {
            public bool inResult;

            // The palette it was made from, one of them or none: an imported one by its id, or one saved for the
            // image by its name. Colours can have changed since.
            public string fromImport = "";
            public string fromSaved = "";
        }

        // A palette from a file, or made from the colours of an image. Every image lists it, and what each one does
        // with it is in its Output.
        [Serializable]
        internal class Imported
        {
            public string name;

            // Where its file is goes by this in the user's own settings, as it's another path for each person.
            public string id = "";

            // The ones it came with, and what they are now, in the same places. None there when none changed.
            public List<Color32> colours = new();
            public List<Color32> now = new();

            // By index, the colours of the image that each one takes the place of. It works on any image that has them.
            public List<Color32> from = new();

            // Both as they were before a colour was added or taken out. None there when none was.
            public List<Color32> firstColours = new();
            public List<Color32> firstFrom = new();

            // What an image starts with.
            public MatchMode mode = MatchMode.Brightness;

            internal bool IsChanged => HasNew || firstColours.Count > 0;
            internal List<Color32> Shown => HasNew ? now : colours;

            private bool HasNew => now.Count == colours.Count && now.Count > 0;

            internal Imported Copy () => new() { name = name, id = id, colours = new List<Color32>(colours), now = new List<Color32>(now), from = new List<Color32>(from), firstColours = new List<Color32>(firstColours), firstFrom = new List<Color32>(firstFrom), mode = mode };

            internal void Change (int index, Color32 to)
            {
                Change(new List<Color32>(Shown) { [index] = to });
            }

            // At the end. By index, with the colour of the image it takes the place of, and then before any that have no
            // place, so the two lists stay in line.
            internal void Add (Color32 colour, Color32? place)
            {
                KeepFirst();

                var at = place == null ? colours.Count : from.Count;

                if (HasNew)
                    now.Insert(at, colour);

                // HasNew is off until both have it.
                colours.Insert(at, colour);

                if (place is { } own)
                    from.Add(own);
            }

            // The others keep what they take the place of.
            internal void Remove (int index)
            {
                KeepFirst();

                if (HasNew)
                    now.RemoveAt(index);

                // HasNew is off until both are without it.
                colours.RemoveAt(index);

                if (index < from.Count)
                    from.RemoveAt(index);
            }

            private void KeepFirst ()
            {
                if (firstColours.Count == 0)
                    (firstColours, firstFrom) = (new List<Color32>(colours), new List<Color32>(from));
            }

            internal void Reset ()
            {
                if (firstColours.Count > 0)
                    (colours, from) = (firstColours, firstFrom);

                now = new List<Color32>();
                (firstColours, firstFrom) = (new List<Color32>(), new List<Color32>());
            }

            // The colours of its file. One with the colours it had first has them in the places of then.
            internal void Update (List<Color32> read)
            {
                if (read.Count != from.Count && read.Count == firstFrom.Count)
                    from = firstFrom;

                colours = read;
                now = new List<Color32>();
                (firstColours, firstFrom) = (new List<Color32>(), new List<Color32>());
            }

            // As many as it has, in the same places.
            internal void Change (List<Color32> changed)
            {
                var isSame = true;

                for (var i = 0; i < colours.Count; i++)
                    isSame &= PaletteMath.Key(changed[i]) == PaletteMath.Key(colours[i]);

                now = isSame ? new List<Color32>() : changed;
            }
        }

        // What one image does with an imported palette. Without one, the palette is off there.
        [Serializable]
        internal class ImportUse
        {
            // The palette's.
            public string id = "";

            // In the sheet and the images.
            public bool on;
            public MatchMode mode;
        }

        // How an image's palettes are saved as images, all at once.
        [Serializable]
        internal class Output
        {
            internal const string SheetEnding = "_palettes";

            public string imageGuid = "";

            // One image each: the image's name goes before the palette's, and the folder they go in, next to
            // the image when it's empty.
            public bool imageName = true;
            public string folder = "";

            // Each palette starts a row of its own.
            public SheetSettings sheet = new() { suffix = SheetEnding, columns = 1 };

            // One for each imported palette that was turned on or matched on the image.
            public List<ImportUse> uses = new();
        }

        public List<Palette> palettes = new();

        // One for each image with anything set.
        public List<Table> tables = new();

        // One for each image with any of it changed.
        public List<Output> outputs = new();

        // The ones the window has, for every image.
        public List<Imported> imports = new();
    }
}
