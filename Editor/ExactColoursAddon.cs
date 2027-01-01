using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Nefisto.Recolor
{
    // The Palette swap of Recolor (free): every colour of the image in a table, each changing on its own, from a
    // palette file too, and tables stored for the image. Gone once Pro is in the project, whose Palette swap has this
    // and more.
    [Serializable]
    internal class ExactColoursAddon : RecolorAddon
    {
        private const string ProAddon = "Nefisto.Recolor.PaletteAddon";

        // How many colours are listed, the most used ones: more are too many to go through by hand, and slow to draw.
        private const int MaxRows = 256;

        // An imported palette changes the most used ones up to here, as an image with more isn't made of a few flat ones.
        private const int MaxColours = 4096;
        private const int VisibleRows = 9;
        private const float RowHeight = 20f;

        [SerializeField]
        private bool showPalette = true;

        // The new colours, for this image only.
        [SerializeField]
        private List<RecolorTables.Swap> swaps = new();

        // The last palette imported, to match it in another way. It stays for the next image, which takes it when asked.
        [SerializeField]
        private string paletteName = "";

        [SerializeField]
        private List<Color32> palette = new();

        [SerializeField]
        private MatchMode match;

        // The table came from it, matched that way.
        [SerializeField]
        private bool isMatched;

        // The result shows them, instead of the From and To ones.
        [SerializeField]
        private bool inResult;

        // The row of the colour clicked on the image.
        [SerializeField]
        private bool hasSelected;

        [SerializeField]
        private Color32 selected;

        [NonSerialized]
        private bool proInstalled;

        // The listed colours, alike ones side by side, and how many pixels have each colour of the image. Read again
        // when the pixels change.
        [NonSerialized]
        private List<Color32> listed;

        [NonSerialized]
        private Dictionary<int, int> pixelsOf;

        [NonSerialized]
        private Color32[] readFrom;

        // Every colour of the image up to MaxColours, in an order that goes only by what they are: the one of an
        // exported palette, so its file can be changed in another tool and imported back.
        [NonSerialized]
        private List<Color32> ordered;

        // The blends on the smooth edges of the image, found when a palette is matched.
        [NonSerialized]
        private PaletteMixes mixes;

        // The new colours by the key of the ones they take the place of, for the table being drawn.
        [NonSerialized]
        private Dictionary<int, Color32> news;

        [NonSerialized]
        private string tableName = "";

        // The line under the To colour shows.
        [NonSerialized]
        private bool showsInUse;

        // The colour field the colour picker is open for, by name.
        [NonSerialized]
        private string pickerField;

        [NonSerialized]
        private Vector2 scroll;

        [NonSerialized]
        private bool scrollToSelected;

        private static GUIStyle keepStyle;
        private static GUIStyle menuStyle;

        internal override int Order => 17;

        internal override void OnEnable ()
            => proInstalled = TypeCache.GetTypesDerivedFrom<RecolorAddon>().Any(type => type.FullName == ProAddon);

        internal override Color SectionTint
        {
            get
            {
                if (proInstalled)
                    return Color.clear;

                var colour = Color.HSVToRGB(0.93f, 0.6f, 1f);

                colour.a = EditorGUIUtility.isProSkin ? 0.05f : 0.08f;

                return colour;
            }
        }

        internal IReadOnlyList<RecolorTables.Swap> Swaps => swaps;

        // The result is the palette swap's.
        internal bool InUse => !proInstalled && inResult && swaps.Count > 0 && window.original != null;

        internal override void OnNewImage ()
        {
            swaps.Clear();
            isMatched = false;
            inResult = false;
            hasSelected = false;
            scroll = Vector2.zero;
        }

        // A click on the image also picks its row.
        internal override void OnSelectionChanged (bool startedOver)
        {
            if (proInstalled || !startedOver || !showPalette || window.original == null)
                return;

            ReadColours();

            if (!pixelsOf.ContainsKey(Key(window.fromColor)))
                return;

            hasSelected = true;
            selected = window.fromColor;
            scrollToSelected = true;
        }

        // The image with the new colours: every pixel with one that changes takes its new one, and keeps its
        // transparency.
        internal override bool ReplaceResult ()
        {
            if (!InUse)
                return false;

            var w = window;
            var to = new Dictionary<int, Color32>();

            foreach (var swap in swaps)
                if (w.IndexOf(swap.from) is var index && index >= 0)
                    to[index] = swap.to;

            var pixels = (Color32[]) w.pixelCache.Clone();
            var region = w.Mask();
            var kept = w.Kept();
            var changed = 0;

            for (var i = 0; i < pixels.Length; i++)
            {
                var colour = w.colourOf[i];

                if (pixels[i].a == 0 || kept[colour] || (region != null && !region[i]) || !to.TryGetValue(colour, out var pixel))
                    continue;

                pixel.a = pixels[i].a;
                pixels[i] = pixel;
                changed++;
            }

            w.result.SetPixels32(pixels);
            w.result.Apply();
            w.changedPixels = changed;

            return true;
        }

        // Under the To colour, so it's clear why changing it does nothing.
        internal override void AfterColours ()
        {
            // The same from the layout to the repaint, also when the result changes hands between them.
            if (Event.current.type == EventType.Layout)
                showsInUse = InUse;

            if (!showsInUse)
                return;

            // At set places, so a narrow column cuts the text short instead of growing past its width.
            const float buttonWidth = 68f;
            var row = window.underTo;
            var button = new Rect(row.xMax - buttonWidth, row.y, buttonWidth, row.height);
            var label = new Rect(row.x, row.y, 0f, row.height) { xMax = button.x - 2f };

            GUI.Label(label, new GUIContent("Showing palette swap" + (window.HasMask ? ", masked" : ""),
                "The result comes from the Palette swap section, not from the From and To colours. From / To goes back to them; the palette swap keeps its colours."), EditorStyles.miniLabel);

            if (!GUI.Button(button, new GUIContent("From / To", "Goes back to the From and To colours. The palette swap keeps its colours."), EditorStyles.miniButton))
                return;

            Show(false);
            GUIUtility.ExitGUI();
        }

        internal override void DrawSections ()
        {
            if (proInstalled)
                return;

            showPalette = RecolorWindow.Section("Palette swap", "Changes the colours of the image one by one, each to the one you pick.", showPalette,
                swaps.Count > 0 ? $"{swaps.Count}" : null);

            if (!showPalette)
                return;

            ReadColours();
            news = swaps.ToDictionary(swap => Key(swap.from), swap => swap.to);

            // What a button does waits until everything is drawn, as it can change what there is to draw.
            Action action = null;

            // A click in the window is on something else, or on another colour.
            if (Event.current.rawType == EventType.MouseDown)
                pickerField = null;

            window.DrawMask();

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(true))
                    GUILayout.Toggle(false, new GUIContent("With tolerance (Pro)",
                        "Recolor Pro, on the Unity Asset Store, changes a main colour and its shades follow. It also shows the image with many palettes side by side, and saves them all at once."), GUI.skin.button);

                GUILayout.Toggle(true, new GUIContent("Exact colours", "Lists every colour of the image, and each one changes on its own."), GUI.skin.button);

                using (new EditorGUI.DisabledScope(swaps.Count == 0))
                    if (GUILayout.Button(new GUIContent("Clear", "Every colour goes back to its own."), GUILayout.Width(48f)))
                        action = Clear;
            }

            if (pixelsOf.Count > MaxRows)
                EditorGUILayout.LabelField($"Showing the {MaxRows} most used of {pixelsOf.Count} colours. A click on the image lists the one under it too.", EditorStyles.wordWrappedMiniLabel);

            DrawTable(ref action);
            EditorGUILayout.Space(6f);
            DrawStored(ref action);

            if (action == null)
                return;

            action();
            window.Repaint();
            GUIUtility.ExitGUI();
        }

        // The files, and the tables stored for this image.
        private void DrawStored (ref Action action)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Import...", "Reads a .hex, .gpl, .pal, .json or Adobe .ase palette, such as the ones from Lospec or Aseprite, into the table. Match by, under it, sets how the colours of the image take the ones of the palette."), EditorStyles.miniButton))
                    action = Import;

                if (GUILayout.Button(new GUIContent("Export...", "Saves the colours of the image, the new ones of the table included, as a HEX, JSON, ASE or GPL palette. Change it in another tool and import it back."), EditorStyles.miniButton))
                    action = () => ShowExport(window.SourceName(), swaps);
            }

            if (palette.Count > 0)
                DrawPalette(ref action);

            using (new EditorGUILayout.HorizontalScope())
            {
                tableName = EditorGUILayout.TextField(new GUIContent("Save table as", "Keeps the new colours under this name, for this image, in " + RecolorTables.Path + "."), tableName ?? "");

                using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(tableName) || swaps.Count == 0))
                    if (GUILayout.Button(new GUIContent("Store", "Stores the table under this name. One stored before with the same name is replaced."), EditorStyles.miniButton, GUILayout.Width(48f)))
                        action = StoreByName;
            }

            var tables = RecolorTables.Of(ImageGuid());

            for (var i = 0; i < tables.Count; i++)
                DrawStoredTable(tables[i], i, ref action);
        }

        // The palette imported: its name and colours, and how it goes in the table.
        private void DrawPalette (ref Action action)
        {
            const float removeWidth = 22f;

            var row = EditorGUILayout.GetControlRect();
            var remove = new Rect(row.xMax - removeWidth, row.y, removeWidth, row.height);
            var name = new Rect(row.x + 4f, row.y, (remove.x - row.x) * 0.4f, row.height);
            var strip = new Rect(name.xMax + 4f, row.y + 4f, 0f, row.height - 8f) { xMax = remove.x - 4f };

            if (Event.current.type == EventType.Repaint)
            {
                var count = Mathf.Min(palette.Count, 32);

                for (var i = 0; i < count; i++)
                    EditorGUI.DrawRect(new Rect(strip.x + i * strip.width / count, strip.y, strip.width / count, strip.height), palette[i]);
            }

            GUI.Label(name, new GUIContent(paletteName, $"The palette imported, with {palette.Count} colours. It stays here for the next image too, until another one is imported."), EditorStyles.miniBoldLabel);

            if (GUI.Button(remove, new GUIContent("X", "Takes this palette out. The colours in the table stay."), EditorStyles.miniButton))
                action = () =>
                {
                    Undo.RecordObject(window, "Remove palette");
                    palette.Clear();
                    isMatched = false;
                };

            if (MatchBy.Draw(isMatched ? match : null, true) is { } mode)
                action = () => Match(mode);
        }

        // Its name, a few of its colours, the menu and X, at set places. The one in the table is in bold.
        private void DrawStoredTable (RecolorTables.Table table, int index, ref Action action)
        {
            const float stripWidth = 88f;
            const float menuWidth = 16f;
            const float removeWidth = 22f;

            var row = EditorGUILayout.GetControlRect();
            var remove = new Rect(row.xMax - removeWidth, row.y, removeWidth, row.height);
            var menu = new Rect(remove.x - menuWidth - 4f, row.y + 1f, menuWidth, row.height);
            var strip = new Rect(menu.x - stripWidth - 4f, row.y + 4f, stripWidth, row.height - 8f);
            var name = new Rect(row.x + 4f, row.y, strip.x - row.x - 8f, row.height);
            var isPicked = IsInTable(table);
            var works = table.swaps.Any(swap => pixelsOf.ContainsKey(Key(swap.from)));

            if (Event.current.type == EventType.Repaint)
            {
                var colours = table.swaps.Take(8).ToList();

                EditorGUI.DrawRect(row, isPicked ? new Color(0.24f, 0.49f, 0.91f, 0.35f) : index % 2 == 0 ? RecolorWindow.EvenRowColour : RecolorWindow.OddRowColour);

                for (var i = 0; i < colours.Count; i++)
                    EditorGUI.DrawRect(new Rect(strip.x + i * stripWidth / colours.Count, strip.y, stripWidth / colours.Count, strip.height), colours[i].to);
            }

            using (new EditorGUI.DisabledScope(!works))
                if (GUI.Button(new Rect(name.x, name.y, strip.xMax - name.x, name.height), new GUIContent(table.name, !works
                        ? "The image has none of the colours this table changes, such as after it was overwritten."
                        : isPicked ? "In the table now. Click to take it out." : "Click to put it in the table."), isPicked ? EditorStyles.boldLabel : EditorStyles.label))
                    action = () =>
                    {
                        if (isPicked)
                            Clear();
                        else
                            Put(table.swaps);
                    };

            menuStyle ??= new GUIStyle(GUI.skin.GetStyle("PaneOptions")) { imagePosition = ImagePosition.ImageOnly };

            if (GUI.Button(menu, new GUIContent("", "Exports this table."), menuStyle))
                action = () => ShowExport(table.name, table.swaps);

            if (GUI.Button(remove, new GUIContent("X", "Takes this table out of the list."), EditorStyles.miniButton))
                action = () =>
                {
                    if (EditorUtility.DisplayDialog("Recolor", $"Delete the stored table '{table.name}'? Undo won't bring it back.", "Delete", "Cancel"))
                        RecolorTables.Remove(table);
                };
        }

        private bool IsInTable (RecolorTables.Table table) => swaps.Count > 0 && swaps.Count == table.swaps.Count &&
                                                              table.swaps.All(swap => news.TryGetValue(Key(swap.from), out var to) && Key(to) == Key(swap.to));

        private void StoreByName ()
        {
            var name = tableName.Trim();
            var existing = RecolorTables.Of(ImageGuid()).FirstOrDefault(table => string.Equals(table.name, name, StringComparison.OrdinalIgnoreCase));

            if (existing != null && !EditorUtility.DisplayDialog("Recolor", $"Replace the table '{existing.name}'?", "Replace", "Cancel"))
                return;

            RecolorTables.Store(ImageGuid(), name, swaps);
            tableName = "";
            GUI.FocusControl(null);
        }

        private string ImageGuid () => AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(window.source));

        private void Import ()
        {
            if (PaletteFile.Import(out _, out var name, out var colours))
                Take(name, colours);
        }

        // Puts a palette in the table. One with the colours of the image in their places, as Export writes it, starts by
        // index, and any other by brightness.
        internal void Take (string name, List<Color32> colours)
        {
            ReadColours();
            Undo.RecordObject(window, "Import palette");
            paletteName = name;
            palette = colours;
            Match(PaletteMath.LooksIndexed(ordered, palette) ? MatchMode.Index : MatchMode.Brightness);
        }

        // The Keep colours take none, so none goes unused. By index each one has its place, and they stay all the same.
        internal void Match (MatchMode mode)
        {
            ReadColours();

            var blends = mode == MatchMode.Index ? null : mixes ??= PaletteMixes.Of(window);
            var from = blends == null ? ordered.Take(palette.Count).ToList() : ordered.Where(colour => !window.IsKept(colour) && !blends.Has(colour)).ToList();

            // A repeated one would take the place of two.
            var each = palette.GroupBy(Key).Select(same => same.First()).ToList();

            var to = from.Count == 0 || palette.Count == 0 ? Array.Empty<Color32>()
                : mode == MatchMode.Index ? palette.Take(from.Count).ToArray()
                : mode == MatchMode.Brightness ? PaletteMath.ByBrightness(from, each) : PaletteMath.Nearest(from, each);

            var list = to.Select((colour, i) => new RecolorTables.Swap { from = from[i], to = colour }).ToList();

            if (blends != null)
            {
                var matched = list.ToDictionary(swap => Key(swap.from), swap => swap.to);

                list.AddRange(ordered.Where(colour => blends.Has(colour) && !window.IsKept(colour)).Select(colour => new RecolorTables.Swap
                    { from = colour, to = blends.After(colour, side => matched.TryGetValue(Key(side), out var other) ? other : side) }));
            }

            Put(list.Where(swap => Key(swap.from) != Key(swap.to)));
            match = mode;
            isMatched = true;

            if (mode == MatchMode.Index && palette.Count < ordered.Count)
                window.ShowNotification(new GUIContent($"{paletteName} has {palette.Count} colours for {ordered.Count}. The last ones stay as they are."));
        }

        // In place of what the table has.
        internal void Put (IEnumerable<RecolorTables.Swap> list)
        {
            Undo.RecordObject(window, "Change the palette table");
            swaps = list.ToList();
            isMatched = false;
            Show(swaps.Count > 0);
        }

        private void ShowExport (string name, List<RecolorTables.Swap> changes)
        {
            var menu = new GenericMenu();

            PaletteFile.AddFormats((label, format) => menu.AddItem(new GUIContent(label.Substring(label.IndexOf('/') + 1)), false,
                () => PaletteFile.Export(name, ColoursWith(changes), format, "", null)));
            menu.ShowAsContext();
        }

        // Every colour of the image, in order, with the changes in their places.
        internal List<Color32> ColoursWith (List<RecolorTables.Swap> changes)
        {
            ReadColours();

            var to = changes.ToDictionary(swap => Key(swap.from), swap => swap.to);

            return ordered.Select(colour => to.TryGetValue(Key(colour), out var changed) ? changed : colour).ToList();
        }

        private void DrawTable (ref Action action)
        {
            // One picked on the image is always listed.
            var rows = hasSelected && !listed.Any(IsSelected) ? listed.Prepend(selected).ToList() : listed;
            var view = Mathf.Min(rows.Count, VisibleRows) * RowHeight + 2f;

            if (scrollToSelected && Event.current.type == EventType.Layout)
            {
                var index = rows.FindIndex(IsSelected);

                // Only as far as it takes to bring the row in.
                if (index >= 0)
                    scroll.y = Mathf.Clamp(scroll.y, (index + 1) * RowHeight - view, index * RowHeight);

                scrollToSelected = false;
            }

            scroll = EditorGUILayout.BeginScrollView(scroll, GUILayout.Height(view));

            var table = GUILayoutUtility.GetRect(10f, rows.Count * RowHeight, GUILayout.ExpandWidth(true));

            for (var i = 0; i < rows.Count; i++)
                DrawRow(new Rect(table.x, table.y + i * RowHeight, table.width, RowHeight), rows[i], i, (i + 1) * RowHeight >= scroll.y && i * RowHeight <= scroll.y + view, ref action);

            EditorGUILayout.EndScrollView();
        }

        // The colour in the image and the new one, with a button to take the change back. One scrolled out of view
        // has only its controls: without them, the ones in view would get other IDs as the table scrolls, and an open
        // colour picker would change another row.
        private void DrawRow (Rect rect, Color32 colour, int index, bool inView, ref Action action)
        {
            const float swatchWidth = 28f;
            const float codeWidth = 54f;
            const float arrowWidth = 18f;
            const float resetWidth = 22f;

            var line = new Rect(rect.x + 4f, rect.y + 2f, rect.width - 6f, rect.height - 4f);
            var swatch = new Rect(line.x, line.y, swatchWidth, line.height);
            var code = new Rect(swatch.xMax + 4f, line.y, codeWidth, line.height);
            var arrow = new Rect(code.xMax + 2f, line.y, arrowWidth, line.height);
            var reset = new Rect(line.xMax - resetWidth, line.y, resetWidth, line.height);
            var field = new Rect(arrow.xMax, line.y, reset.x - arrow.xMax - 4f, line.height);
            var isChanged = news.TryGetValue(Key(colour), out var changed);
            var hex = ColorUtility.ToHtmlStringRGB(colour);

            if (inView && Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(rect, IsSelected(colour) ? new Color(0.24f, 0.49f, 0.91f, 0.35f) : index % 2 == 0 ? RecolorWindow.EvenRowColour : RecolorWindow.OddRowColour);
                EditorGUI.DrawRect(swatch, new Color(0f, 0f, 0f, 0.5f));
                EditorGUI.DrawRect(new Rect(swatch.x + 1f, swatch.y + 1f, swatch.width - 2f, swatch.height - 2f), colour);
                GUI.Label(code, hex, isChanged ? EditorStyles.miniBoldLabel : EditorStyles.miniLabel);
                GUI.Label(arrow, "->", EditorStyles.miniLabel);
            }

            if (inView)
                GUI.Label(new Rect(line.x, line.y, arrow.xMax - line.x, line.height), new GUIContent("", $"{hex}, {RecolorWindow.Pixels(pixelsOf.TryGetValue(Key(colour), out var count) ? count : 0)}."));

            // One of the Keep colours of the settings stays, whatever new colour it has here.
            var isKept = window.IsKept(colour);

            EditorGUI.BeginChangeCheck();

            Color picked;

            using (new EditorGUI.DisabledScope(isKept))
                picked = ColourField(field, $"Recolor.Exact.{Key(colour)}", isKept || !isChanged ? colour : changed);

            if (EditorGUI.EndChangeCheck())
                Set(colour, picked);

            if (inView && isKept && Event.current.type == EventType.Repaint)
                DrawKeep(field, picked);

            using (new EditorGUI.DisabledScope(!isChanged))
                if (GUI.Button(reset, new GUIContent("X", "Back to the image's own colour."), EditorStyles.miniButton))
                    action = () => Set(colour, colour);
        }

        // The colour picker finds the field it's open for by its control ID. The first change puts the palette in the
        // preview, which adds and takes out controls before the field, and so gives it another ID: it's focused again
        // by name then, or the picker would change nothing from there on.
        private Color ColourField (Rect rect, string name, Color colour)
        {
            EditorGUI.BeginChangeCheck();
            GUI.SetNextControlName(name);

            var picked = EditorGUI.ColorField(rect, GUIContent.none, colour, true, false, false);

            if (EditorGUI.EndChangeCheck())
                pickerField = name;
            else if (pickerField == name && EditorWindow.focusedWindow != window && GUI.GetNameOfFocusedControl() != name)
                GUI.FocusControl(name);

            return picked;
        }

        // In black or white, to be read on the colour.
        private static void DrawKeep (Rect field, Color over)
        {
            keepStyle ??= new GUIStyle(EditorStyles.miniLabel) { normal = { textColor = Color.white }, alignment = TextAnchor.MiddleLeft };

            var before = GUI.contentColor;

            GUI.contentColor = PaletteMath.Lab(over).x > 0.6f ? new Color(0f, 0f, 0f, 0.75f) : new Color(1f, 1f, 1f, 0.75f);
            GUI.Label(new Rect(field.x + 4f, field.y, field.width - 24f, field.height), "Keep", keepStyle);
            GUI.contentColor = before;
        }

        // Gives a colour a new one, and shows the palette in the result. Set to itself, a colour doesn't change.
        internal void Set (Color32 from, Color32 to)
        {
            from.a = to.a = 255;

            var at = swaps.FindIndex(swap => Key(swap.from) == Key(from));
            var swap = new RecolorTables.Swap { from = from, to = to };

            if (Key(from) == Key(to))
            {
                if (at >= 0)
                    swaps.RemoveAt(at);
            }
            else if (at >= 0)
                swaps[at] = swap;
            else
                swaps.Add(swap);

            Show(true);
        }

        internal void Clear ()
        {
            swaps.Clear();
            isMatched = false;
            Show(false);
        }

        internal void Show (bool on)
        {
            inResult = on;
            window.dirty = true;
            window.Repaint();
        }

        private bool IsSelected (Color32 colour) => hasSelected && Key(selected) == Key(colour);

        private static int Key (Color32 colour) => PaletteMath.Key(colour);

        // Clear pixels don't count: their colour never shows.
        private void ReadColours ()
        {
            var w = window;

            w.CachePixels();

            if (listed != null && readFrom == w.pixelCache)
                return;

            var counts = new int[w.colours.Length];

            for (var i = 0; i < w.pixelCache.Length; i++)
                if (w.pixelCache[i].a > 0)
                    counts[w.colourOf[i]]++;

            var used = Enumerable.Range(0, counts.Length).Where(k => counts[k] > 0).OrderByDescending(k => counts[k]).ToList();

            readFrom = w.pixelCache;
            mixes = null;
            pixelsOf = used.ToDictionary(k => Key(w.colours[k]), k => counts[k]);
            listed = PaletteMath.InOrder(used.Take(MaxRows).Select(k => w.colours[k]));
            ordered = PaletteMath.InOrder(used.Take(MaxColours).Select(k => w.colours[k]));
            hasSelected &= pixelsOf.ContainsKey(Key(selected));
        }
    }
}
