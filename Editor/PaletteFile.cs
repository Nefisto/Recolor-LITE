using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace Nefisto.Recolor
{
    // Reads the palette files Lospec and Aseprite save: .hex, .gpl (GIMP), .pal (JASC, or the older Microsoft
    // one), .json (Lospec) and .ase (Adobe Swatch Exchange, not Aseprite's own .ase images). The kind is told from
    // what is inside, not from the extension. Writes all of them but .pal.
    internal static class PaletteFile
    {
        internal const string Extensions = "hex,gpl,pal,json,ase";

        // The names are the extensions.
        internal enum Format
        {
            Hex,
            Json,
            Ase,
            Gpl
        }

        // As Lospec names them.
        [Serializable]
        private class Json
        {
            public string name = "";
            public string[] colors = Array.Empty<string>();
        }

        // The blocks of an .ase.
        private const int AseColour = 0x0001;
        private const int AseGroup = 0xC001;
        private const int AseGroupEnd = 0xC002;

        private static readonly char[] Separators = { ' ', '\t', ',', ';' };

        // Asks for a file and reads it. False when none was picked, or it has no colours, which it says.
        internal static bool Import (out string path, out string name, out List<Color32> colours)
        {
            name = "";
            colours = null;
            path = EditorUtility.OpenFilePanelWithFilters("Import a palette", "", new[] { "Palettes", Extensions, "All files", "*" });

            if (string.IsNullOrEmpty(path))
                return false;

            if (TryRead(path, out name, out colours, out var problem))
                return true;

            EditorUtility.DisplayDialog("Recolor", problem, "OK");

            return false;
        }

        // Asks where to save it, starting in the folder of the file it has, if any. With saved, tells where it went.
        internal static void Export (string name, List<Color32> colours, Format format, string file, Action<string> saved)
        {
            var path = EditorUtility.SaveFilePanel("Export the palette", file.Length > 0 ? Path.GetDirectoryName(file) : "", RecolorWindow.Clean(name).Trim(), format.ToString().ToLowerInvariant());

            if (string.IsNullOrEmpty(path))
                return;

            // Unity's Aseprite importer takes every .ase, and would log an error for this one.
            if (format == Format.Ase && Path.GetFullPath(path).Replace('\\', '/').StartsWith(Application.dataPath + "/", StringComparison.OrdinalIgnoreCase))
            {
                EditorUtility.DisplayDialog("Recolor", "Unity takes an .ase file in Assets for an Aseprite image, and this is one of Adobe's swatches. Save it outside of Assets, or use another format.", "OK");

                return;
            }

            try
            {
                Write(path, format, name, colours);
                saved?.Invoke(path);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                EditorUtility.DisplayDialog("Recolor", $"Could not save {Path.GetFileName(path)}: {exception.Message}", "OK");
            }
        }

        internal static void AddFormats (Action<string, Format> add)
        {
            add("Export/HEX (.hex)", Format.Hex);
            add("Export/JSON, as Lospec (.json)", Format.Json);
            add("Export/ASE, Adobe swatches (.ase)", Format.Ase);
            add("Export/GPL, GIMP and Aseprite (.gpl)", Format.Gpl);
        }

        // The colours in the order of the file, repeated ones too: each place counts in an indexed palette. False,
        // with what is wrong, when it has none.
        internal static bool TryRead (string path, out string name, out List<Color32> colours, out string problem)
        {
            name = Path.GetFileNameWithoutExtension(path);
            colours = new List<Color32>();
            problem = null;

            byte[] bytes;

            try
            {
                bytes = File.ReadAllBytes(path);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                problem = $"Could not read {Path.GetFileName(path)}: {exception.Message}";

                return false;
            }

            Parse(bytes, ref name, colours);

            if (colours.Count > 0)
                return true;

            problem = $"No colours found in {Path.GetFileName(path)}. Recolor reads .hex, .gpl, .pal, .json and Adobe .ase palettes.";

            return false;
        }

        internal static void Parse (byte[] bytes, ref string name, List<Color32> colours)
        {
            var found = new List<Color32>();

            if (bytes.Length >= 12 && Encoding.ASCII.GetString(bytes, 0, 4) == "RIFF" && Encoding.ASCII.GetString(bytes, 8, 4) == "PAL ")
            {
                ReadRiff(bytes, found);
            }
            else if (bytes.Length >= 12 && Encoding.ASCII.GetString(bytes, 0, 4) == "ASEF")
            {
                ReadAse(bytes, ref name, found);
            }
            else
            {
                var lines = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF').Split('\n').Select(line => line.Trim()).ToArray();

                if (lines[0].StartsWith("GIMP Palette", StringComparison.OrdinalIgnoreCase))
                    ReadGimp(lines, ref name, found);
                else if (lines[0].StartsWith("JASC-PAL", StringComparison.OrdinalIgnoreCase))
                    ReadNumbers(lines.Skip(3), found);
                else if (string.Concat(lines).StartsWith("{"))
                    ReadJson(string.Join("\n", lines), ref name, found);
                else
                    ReadHex(lines, found);
            }

            // Some tools fill a palette up to 256 with the last colour.
            if (found.Count >= 256)
                while (found.Count > 1 && PaletteMath.Key(found[found.Count - 1]) == PaletteMath.Key(found[found.Count - 2]))
                    found.RemoveAt(found.Count - 1);

            colours.AddRange(found);
        }

        internal static void Write (string path, Format format, string name, IReadOnlyList<Color32> colours)
        {
            var codes = colours.Select(colour => $"{colour.r:x2}{colour.g:x2}{colour.b:x2}").ToArray();

            switch (format)
            {
                case Format.Json:
                    File.WriteAllText(path, JsonUtility.ToJson(new Json { name = name, colors = codes }, true));

                    break;

                case Format.Ase:
                    File.WriteAllBytes(path, Ase(name, colours, codes));

                    break;

                case Format.Gpl:
                    File.WriteAllLines(path, new[] { "GIMP Palette", $"Name: {name}", "#" }
                        .Concat(colours.Select((colour, i) => $"{colour.r,3} {colour.g,3} {colour.b,3}\t{codes[i]}")));

                    break;

                // One RRGGBB per line.
                default:
                    File.WriteAllLines(path, codes);

                    break;
            }
        }

        // One group with the palette's name, and a block for each colour in it. Every number has its highest byte
        // first, and every name a zero at the end that counts in its length.
        private static byte[] Ase (string name, IReadOnlyList<Color32> colours, string[] codes)
        {
            var bytes = new List<byte>(Encoding.ASCII.GetBytes("ASEF"));

            void Short (List<byte> to, int value) => to.AddRange(new[] { (byte) (value >> 8), (byte) value });

            void Int (List<byte> to, int value)
            {
                Short(to, value >> 16);
                Short(to, value);
            }

            List<byte> Named (string text)
            {
                var block = new List<byte>();

                Short(block, text.Length + 1);
                block.AddRange(Encoding.BigEndianUnicode.GetBytes(text + "\0"));

                return block;
            }

            void Block (int kind, List<byte> block)
            {
                Short(bytes, kind);
                Int(bytes, block.Count);
                bytes.AddRange(block);
            }

            Short(bytes, 1);
            Short(bytes, 0);
            Int(bytes, colours.Count + 2);
            Block(AseGroup, Named(name));

            for (var i = 0; i < colours.Count; i++)
            {
                var block = Named(codes[i]);

                block.AddRange(Encoding.ASCII.GetBytes("RGB "));

                foreach (var part in new[] { colours[i].r, colours[i].g, colours[i].b })
                    Int(block, BitConverter.ToInt32(BitConverter.GetBytes(part / 255f), 0));

                // A normal colour, neither global nor spot.
                Short(block, 2);
                Block(AseColour, block);
            }

            Block(AseGroupEnd, new List<byte>());

            return bytes.ToArray();
        }

        private static void ReadAse (byte[] bytes, ref string name, List<Color32> colours)
        {
            int Short (int place) => bytes[place] << 8 | bytes[place + 1];
            int Int (int place) => Short(place) << 16 | Short(place + 2);
            float Number (int place) => Mathf.Clamp01(BitConverter.ToSingle(BitConverter.GetBytes(Int(place)), 0));
            byte Byte (float part) => (byte) Mathf.RoundToInt(part * 255f);

            var at = 12;
            var isNamed = false;

            while (at + 6 <= bytes.Length)
            {
                var (kind, size) = (Short(at), Int(at + 2));

                at += 6;

                if (size < 0 || size > bytes.Length - at)
                    return;

                var letters = size >= 2 ? Short(at) : 0;
                var model = at + 2 + letters * 2;
                var left = at + size - model;

                if (kind == AseGroup && !isNamed && letters > 1 && left >= 0)
                {
                    name = Encoding.BigEndianUnicode.GetString(bytes, at + 2, (letters - 1) * 2);
                    isNamed = true;
                }

                if (kind == AseColour && left >= 4)
                {
                    var values = model + 4;

                    switch (Encoding.ASCII.GetString(bytes, model, 4))
                    {
                        case "RGB " when left >= 16:
                            colours.Add(new Color32(Byte(Number(values)), Byte(Number(values + 4)), Byte(Number(values + 8)), 255));

                            break;

                        case "Gray" when left >= 8:
                            var grey = Byte(Number(values));

                            colours.Add(new Color32(grey, grey, grey, 255));

                            break;

                        case "CMYK" when left >= 20:
                            var light = 1f - Number(values + 12);

                            colours.Add(new Color32(Byte((1f - Number(values)) * light), Byte((1f - Number(values + 4)) * light), Byte((1f - Number(values + 8)) * light), 255));

                            break;
                    }
                }

                at += size;
            }
        }

        private static void ReadJson (string text, ref string name, List<Color32> colours)
        {
            try
            {
                var read = JsonUtility.FromJson<Json>(text);

                if (!string.IsNullOrWhiteSpace(read.name))
                    name = read.name.Trim();

                ReadHex(read.colors ?? Array.Empty<string>(), colours);
            }
            catch (ArgumentException)
            {
                // Not a JSON after all: no colours.
            }
        }

        private static void ReadGimp (string[] lines, ref string name, List<Color32> colours)
        {
            var named = lines.FirstOrDefault(line => line.StartsWith("Name:", StringComparison.OrdinalIgnoreCase))?.Substring(5).Trim();

            if (!string.IsNullOrEmpty(named))
                name = named;

            ReadNumbers(lines.Skip(1), colours);
        }

        // Lines that start with three numbers, red, green and blue, whatever comes after them. The others,
        // such as comments and the header of a .gpl, are left out.
        private static void ReadNumbers (IEnumerable<string> lines, List<Color32> colours)
        {
            foreach (var line in lines)
            {
                var match = Regex.Match(line, @"^(\d{1,3})\s+(\d{1,3})\s+(\d{1,3})(\s|$)");

                if (match.Success && byte.TryParse(match.Groups[1].Value, out var r) && byte.TryParse(match.Groups[2].Value, out var g) &&
                    byte.TryParse(match.Groups[3].Value, out var b))
                    colours.Add(new Color32(r, g, b, 255));
            }
        }

        // RRGGBB, with or without # and with an alpha after it, which is left out.
        private static void ReadHex (string[] lines, List<Color32> colours)
        {
            foreach (var word in lines.SelectMany(line => line.Split(Separators, StringSplitOptions.RemoveEmptyEntries)))
            {
                var match = Regex.Match(word, @"^(#|0x)?([0-9a-fA-F]{6})([0-9a-fA-F]{2})?$");

                if (!match.Success)
                    continue;

                var value = Convert.ToInt32(match.Groups[2].Value, 16);

                colours.Add(new Color32((byte) (value >> 16), (byte) (value >> 8), (byte) value, 255));
            }
        }

        // Chunks, each a name and a size. The one named data holds a version, how many colours there are,
        // and four bytes for each: red, green, blue and flags.
        private static void ReadRiff (byte[] bytes, List<Color32> colours)
        {
            var at = 12;

            while (at + 8 <= bytes.Length)
            {
                var size = BitConverter.ToInt32(bytes, at + 4);

                if (Encoding.ASCII.GetString(bytes, at, 4) == "data" && at + 12 <= bytes.Length)
                {
                    var count = BitConverter.ToUInt16(bytes, at + 10);

                    for (var i = 0; i < count && at + 16 + i * 4 <= bytes.Length; i++)
                        colours.Add(new Color32(bytes[at + 12 + i * 4], bytes[at + 13 + i * 4], bytes[at + 14 + i * 4], 255));

                    return;
                }

                if (size < 0 || size > bytes.Length)
                    return;

                // A chunk with an odd size has a byte after it to make it even.
                at += 8 + size + (size & 1);
            }
        }
    }

    // How a palette's colours go to the ones of an image. Index is by place: the first takes the first.
    internal enum MatchMode
    {
        Closest,
        Brightness,
        Index
    }

    // The Match by buttons of an imported palette.
    internal static class MatchBy
    {
        private static readonly GUIContent[] Modes =
        {
            new("Closest", "Match closest: every colour of the image, shades too, takes the one of the palette that looks closest to it. Only colours of the palette are left, and their blends on smooth edges."),
            new("Brightness", "Match by brightness: the darkest colour of the image takes the darkest of the palette, the lightest takes the lightest, and so on between them. Keeps the shading when the palette's hues are far from the image's."),
            new("Index", "Match by index: the first colour of the palette takes the place of the first of the image, the second of the second, and so on. For a palette made from the colours of the image, such as a file exported here.")
        };

        private static readonly float[] Widths = { 50f, 66f, 42f };

        // The one clicked, or null. Clicking the one that is on uses it again, such as after changing the table.
        internal static MatchMode? Draw (MatchMode? on, bool canIndex)
        {
            MatchMode? clicked = null;

            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent("Match by", "How the colours of the image take the ones of this palette."), EditorStyles.miniLabel, GUILayout.Width(52f));

                for (var i = 0; i < Modes.Length; i++)
                {
                    var mode = (MatchMode) i;
                    var isOn = on == mode;
                    var style = i == 0 ? EditorStyles.miniButtonLeft : i == Modes.Length - 1 ? EditorStyles.miniButtonRight : EditorStyles.miniButtonMid;

                    using (new EditorGUI.DisabledScope(mode == MatchMode.Index && !canIndex))
                        if (GUILayout.Toggle(isOn, Modes[i], style, GUILayout.Width(Widths[i])) != isOn)
                            clicked = mode;
                }

                GUILayout.FlexibleSpace();
            }

            return clicked;
        }
    }

    // How palettes tell colours apart and match them.
    internal static class PaletteMath
    {
        internal static int Key (Color32 colour) => colour.r | colour.g << 8 | colour.b << 16;

        // OKLab: lightness in x, and two axes of colour.
        internal static Vector3 Lab (Color32 colour) => RecolorWindow.Lab(colour);

        // From a lightness, an amount of colour and its angle. When the screen can't show that much colour at
        // that lightness, it takes the most it can: the lightness stays, so shades keep their order.
        internal static Color32 FromLab (float lightness, float amount, float angle)
        {
            lightness = Mathf.Clamp01(lightness);

            var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));

            if (!Linear(lightness, direction * amount, out var colour))
            {
                var (low, high) = (0f, amount);

                for (var i = 0; i < 16; i++)
                {
                    var middle = (low + high) * 0.5f;

                    if (Linear(lightness, direction * middle, out _))
                        low = middle;
                    else
                        high = middle;
                }

                Linear(lightness, direction * low, out colour);
            }

            Color32 shown = new Color(Mathf.Clamp01(colour.r), Mathf.Clamp01(colour.g), Mathf.Clamp01(colour.b)).gamma;

            shown.a = 255;

            return shown;
        }

        // False when the colour is outside what the screen can show.
        private static bool Linear (float lightness, Vector2 ab, out Color colour)
        {
            var l = lightness + 0.3963377774f * ab.x + 0.2158037573f * ab.y;
            var m = lightness - 0.1055613458f * ab.x - 0.0638541728f * ab.y;
            var s = lightness - 0.0894841775f * ab.x - 1.2914855480f * ab.y;

            l = l * l * l;
            m = m * m * m;
            s = s * s * s;

            colour = new Color(
                4.0767416621f * l - 3.3077115913f * m + 0.2309699292f * s,
                -1.2684380046f * l + 2.6097574011f * m - 0.3413193965f * s,
                -0.0041960863f * l - 0.7034186147f * m + 1.7076147010f * s);

            const float slack = 0.001f;

            return colour.r >= -slack && colour.g >= -slack && colour.b >= -slack && colour.r <= 1f + slack && colour.g <= 1f + slack && colour.b <= 1f + slack;
        }

        // As many colours as the image, going from dark to light in the same places: one exported from the image and
        // changed, and not one from somewhere else that happens to have as many.
        internal static bool LooksIndexed (IReadOnlyList<Color32> own, IReadOnlyList<Color32> colours)
        {
            if (own.Count < 2 || own.Count != colours.Count)
                return false;

            // Two always go the same way or the opposite one, so what tells is one left as it was, in its place.
            if (own.Count == 2)
                return own.Zip(colours, (a, b) => Key(a) == Key(b)).Any(isSame => isSame);

            var (ours, theirs) = (own.Select(colour => Lab(colour).x).ToList(), colours.Select(colour => Lab(colour).x).ToList());
            var (ourMean, theirMean) = (ours.Average(), theirs.Average());
            var together = ours.Zip(theirs, (a, b) => (a - ourMean) * (b - theirMean)).Sum();
            var apart = Mathf.Sqrt(ours.Sum(a => (a - ourMean) * (a - ourMean)) * theirs.Sum(b => (b - theirMean) * (b - theirMean)));

            return apart > 0f && together / apart > 0.7f;
        }

        // The colours of an image in an order that goes only by what they are, so an exported palette has them in the same
        // places as the image, in Recolor and in Recolor Pro.
        internal static List<Color32> InOrder (IEnumerable<Color32> colours) => colours.OrderBy(Hue).ThenBy(colour => Lab(colour).x).ThenBy(Key).ToList();

        // Which twelfth of the hues a colour is in, so the shades of one are side by side, from dark to light. The
        // greys and what's almost black come last.
        private static int Hue (Color32 colour)
        {
            var lab = Lab(colour);

            return new Vector2(lab.y, lab.z).magnitude < 0.03f || lab.x < 0.25f ? 12 : Mathf.FloorToInt(Mathf.Repeat(Mathf.Atan2(lab.z, lab.y) / (2f * Mathf.PI), 1f) * 11.999f);
        }

        // For each colour, the one of the palette that looks closest to it.
        internal static Color32[] Nearest (IReadOnlyList<Color32> colours, IReadOnlyList<Color32> palette)
        {
            var labs = palette.Select(Lab).ToArray();
            var matched = new Color32[colours.Count];

            for (var i = 0; i < colours.Count; i++)
            {
                var lab = Lab(colours[i]);
                var best = 0;

                for (var p = 1; p < labs.Length; p++)
                    if ((labs[p] - lab).sqrMagnitude < (labs[best] - lab).sqrMagnitude)
                        best = p;

                matched[i] = palette[best];
            }

            return matched;
        }

        // Both from dark to light, side by side: the darkest colour takes the darkest of the palette, the
        // lightest the lightest, and the ones between spread over the rest.
        internal static Color32[] ByBrightness (IReadOnlyList<Color32> colours, IReadOnlyList<Color32> palette)
        {
            if (colours.Count == 1)
                return Nearest(colours, palette);

            var sorted = palette.OrderBy(colour => Lab(colour).x).ToArray();
            var order = Enumerable.Range(0, colours.Count).OrderBy(i => Lab(colours[i]).x).ToArray();
            var matched = new Color32[colours.Count];

            for (var rank = 0; rank < order.Length; rank++)
                matched[order[rank]] = sorted[Mathf.RoundToInt((float) rank / (order.Length - 1) * (sorted.Length - 1))];

            return matched;
        }
    }
}
