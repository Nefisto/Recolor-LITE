using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Nefisto.Recolor
{
    // The colours of the image in groups, each a main colour and its shades, changed all at once in place of
    // the From and To colours. With tolerance, a new main colour takes its shades along; with Exact colours,
    // every colour changes on its own. Saved palettes and palette files fill them in. The same section in Recolor and
    // in Recolor Pro, which brings With tolerance: see PaletteShades.
    [Serializable]
    internal class PaletteAddon : RecolorAddon
    {
        // An image with more colours than this isn't made of a few flat ones: the rarest are left alone.
        private const int MaxColours = 4096;

        // How many shades an open group lists, the most used ones. The rest follow the main colour.
        private const int MaxShades = 16;

        // How many colours Exact colours lists, the most used ones: more are too many to go through by hand,
        // and slow to draw.
        private const int MaxRows = 256;

        // How many colours of a palette show beside its name while it's closed.
        private const int StripColours = 8;
        private const float StripWidth = 88f;

        private const int VisibleRows = 9;
        private const float RowHeight = 20f;

        [SerializeField]
        private bool showPalette;

        // The result shows the new colours, instead of the From and To ones.
        [SerializeField]
        private bool inResult;

        // Every colour is listed and changes on its own, instead of the main ones with their shades.
        [SerializeField]
        private bool exact;

        // The groups were made without Recolor Pro, all the colours in one.
        [SerializeField]
        private bool flat;

        // How the colours are grouped: see PaletteShades.Make.
        [SerializeField]
        private bool showGroupOptions;

        [SerializeField]
        private float similarity = PaletteGroups.DefaultSimilarity;

        [SerializeField]
        private float outline = PaletteGroups.DefaultOutline;

        [SerializeField]
        private float greys = PaletteGroups.DefaultGreys;

        // Every colour of the image, each in one group.
        [SerializeField]
        private List<PaletteGroup> groups = new();

        // The new colours: of main colours, and of the shades that don't follow theirs. Ones the image
        // doesn't have can be here, from a saved palette: they do nothing, and stay when it's stored again.
        [SerializeField]
        private List<PalettePin> pins = new();

        // What was moved to another group or locked by hand, and what was made the main colour of its group. Grouping
        // the colours again leaves both as they are.
        [SerializeField]
        private List<PaletteMove> moves = new();

        [SerializeField]
        private List<Color32> leads = new();

        // The imported palettes, for every image, and the one whose colours show. They're kept in RecolorPalettes
        // too, for the next window.
        [SerializeField]
        private List<RecolorPalettes.Imported> imports = new();

        [SerializeField]
        private int pickedImport = -1;

        [SerializeField]
        private bool importsRead;

        // The row a click on an imported colour sets. A click on the image picks it too.
        [SerializeField]
        private bool hasSelected;

        [SerializeField]
        private Color32 selected;

        // The image the table is for, by GUID. Empty when it's for none yet.
        [SerializeField]
        private string loadedGuid = "";

        // How the saved palettes of the image are saved as images. Kept for each image.
        [SerializeField]
        private RecolorPalettes.Output output = new();

        [SerializeField]
        private bool showImageOptions;

        [SerializeField]
        private bool showSheetOptions;

        // The result shows the sheet of palettes, until anything else is changed or shown.
        [SerializeField]
        private bool sheetInResult;

        // The table's palette was picked in the preview, so a click there goes back to all of them.
        [NonSerialized]
        private bool pickedInPreview;

        // A stored palette had a colour changed, and it isn't in the file yet.
        [NonSerialized]
        private bool storeChanged;

        // See IndexedColours, and the pixels they are of.
        [NonSerialized]
        private List<Color32> indexed;

        [NonSerialized]
        private Color32[] indexedFrom;

        // See Follows, by the key of each colour. Null when every colour has a place.
        [NonSerialized]
        private Dictionary<int, Color32> mainOf;

        // See Mixes, and the pixels they are of.
        [NonSerialized]
        private PaletteMixes mixes;

        [NonSerialized]
        private Color32[] mixesFrom;

        // The imported palette the table was made from, by name. Colours can have changed since.
        [SerializeField]
        private string tableFrom = "";

        [NonSerialized]
        private Texture2D sheetPreview;

        // What the preview was made from, so it's made again only when that changes.
        [NonSerialized]
        private Color32[] sheetPixels;

        // Another array each time the image is recoloured.
        [NonSerialized]
        private bool[] sheetRegion;

        [NonSerialized]
        private string sheetState;

        // The line under the To colour shows.
        [NonSerialized]
        private bool showsInUse;

        // The table came from a bug report: it stays, instead of the one kept for the image.
        [NonSerialized]
        private bool fromReport;

        // The table changed and is kept soon, not on every change of a colour drag.
        [NonSerialized]
        private double saveAt = -1;

        // How many pixels have each colour of the image, by its key. Read again when the pixels change.
        [NonSerialized]
        private Dictionary<int, int> pixelsOf;

        // The keys of the MaxRows most used.
        [NonSerialized]
        private HashSet<int> mostUsed;

        [NonSerialized]
        private Color32[] readFrom;

        [NonSerialized]
        private int readWidth;

        // Which pixels of the image aren't clear: see RecolorShared.Drawing. Null until it's asked for.
        [NonSerialized]
        private string drawing;

        // How many colours the image has, also past MaxColours.
        [NonSerialized]
        private int allColours;

        // Every colour that changes, worked out from the groups and the pins. Null after a change to them.
        [NonSerialized]
        private List<RecolorPalettes.Swap> swaps;

        [NonSerialized]
        private string paletteName = "";

        // The same, for one saved from the table, loaded or stored last. Each image has one with each name.
        [SerializeField]
        private string tableOf = "";

        // The table has other colours or groups than the palette it's from. Null until it's worked out.
        [NonSerialized]
        private bool? isTableChanged;

        // The palette with changes in the table, by name, from the layout to the repaint. Null when there's none.
        [NonSerialized]
        private string changedName;

        // The palette of the list that shows its colours, by its key. The picked one opens, and closes when it no longer is.
        [NonSerialized]
        private string openPalette;

        // The one that was picked when the list was last drawn.
        [NonSerialized]
        private string lastPicked;

        // The palette of the list being renamed, by its key, and what is typed so far.
        [NonSerialized]
        private string renaming;

        [NonSerialized]
        private string newName;

        [NonSerialized]
        private bool focusName;

        [NonSerialized]
        private bool hadFocus;

        [NonSerialized]
        private Vector2 tableScroll;

        [NonSerialized]
        private bool scrollToSelected;

        // The row being dragged to another group, once the mouse moved away from where it was pressed.
        [NonSerialized]
        private Row dragged;

        [NonSerialized]
        private Vector2 dragStart;

        [NonSerialized]
        private bool dragging;

        // The colour field the colour picker is open for, by name.
        [NonSerialized]
        private string pickerField;

        private static GUIStyle kindStyle;
        private static GUIStyle menuStyle;
        private static Texture lockIcon;

        private static Texture LockIcon => lockIcon != null ? lockIcon : lockIcon = EditorGUIUtility.IconContent("LockIcon-On").image;

        // After Selections and Steps, before Variants.
        internal override int Order => 17;

        internal override Color SectionTint => RecolorShared.SectionTint(0.93f);

        // Without Recolor Pro there is only Exact colours.
        private static bool NoShades => PaletteShades.Pro == null;

        internal override void OnEnable ()
        {
            if (NoShades)
                exact = true;
            else if (flat)
            {
                // Pro came in with the window open. The new colours are in the pins.
                groups.Clear();
                flat = false;
                readFrom = null;
            }
        }

        // The result is the palette swap's.
        internal bool InUse => inResult && window.original != null && (Swaps().Count > 0 || tableFrom.Length > 0);

        internal IReadOnlyList<PaletteGroup> Groups
        {
            get
            {
                ReadColours();

                return groups;
            }
        }

        // The new colour of every colour that changes.
        internal List<RecolorPalettes.Swap> Swaps ()
        {
            ReadColours();

            return swaps ??= PaletteGroups.Resolve(groups, pins, !exact);
        }

        // The result is one image, and the preview shows several.
        internal override string ResultProblem () => ShowsSheet()
            ? "The preview shows all palettes. Click one to save the image with it, or use Generate images in Palette swap to save them all."
            : null;

        // The other way of changing colours. The result stays as it is: every colour of a changed group keeps
        // the new one it has. Back with tolerance, the shades follow again, but in groups with a colour changed
        // in Exact colours: those are meant one by one, so changing the settings leaves them alone.
        internal void SetExact (bool on)
        {
            if (exact == on || NoShades)
                return;

            foreach (var group in groups)
                if (on)
                    Hold(group, PinKind.Held);
                else
                    Release(group);

            exact = on;
            scrollToSelected = true;
            Changed();
        }

        private void Changed ()
        {
            swaps = null;

            // From all the palettes to the table that changed, not to the From and To colours.
            inResult |= sheetInResult;
            sheetInResult = false;
            pickedInPreview = false;
            window.dirty = true;
            window.Repaint();
            Keep();
        }

        // Another image starts with the table kept for it, or a new one. The same one, such as after it was
        // overwritten with the result, starts over, but for the settings.
        internal override void OnNewImage ()
        {
            var isSame = loadedGuid == ImageGuid();

            if (!isSame)
            {
                Flush();
                loadedGuid = "";
                exact = NoShades;
                similarity = PaletteGroups.DefaultSimilarity;
                outline = PaletteGroups.DefaultOutline;
                greys = PaletteGroups.DefaultGreys;
            }

            fromReport = false;
            moves.Clear();
            leads.Clear();
            hasSelected = false;
            Clear();
        }

        // Brings back the table kept for the image, once it's open.
        private void LoadTable ()
        {
            ReadImports();

            var guid = ImageGuid();

            if (string.IsNullOrEmpty(guid) || guid == loadedGuid || window.original == null)
                return;

            Flush();
            loadedGuid = guid;

            if (fromReport)
                return;

            TakeTables(guid);

            output = JsonUtility.FromJson<RecolorPalettes.Output>(JsonUtility.ToJson(
                RecolorPalettes.instance.outputs.FirstOrDefault(each => each.imageGuid == guid) ?? new RecolorPalettes.Output()));

            var table = RecolorPalettes.instance.tables.FirstOrDefault(each => each.imageGuid == guid);

            // With none kept, the table is a new one, or one made before tables were kept.
            if (table == null)
            {
                Keep();

                return;
            }

            Restore(table);
            Changed();
            inResult = table.inResult;
            tableOf = "";

            var now = Changes(Swaps());

            tableFrom = imports.FirstOrDefault(import => import.id == table.fromImport)?.name ?? "";

            if (tableFrom.Length == 0)
                tableOf = SavedHere().FirstOrDefault(palette => palette.name == table.fromSaved)?.name ?? "";

            // Not known, such as from before it was kept: the one with the same colours.
            if (now.Count > 0 && tableFrom.Length == 0 && tableOf.Length == 0)
                tableFrom = imports.FirstOrDefault(import => now.SetEquals(Changes(Matched(import))))?.name ?? "";

            if (now.Count > 0 && tableFrom.Length == 0 && tableOf.Length == 0)
                tableOf = SavedHere().FirstOrDefault(palette => now.SetEquals(Changes(SwapsWith(palette))))?.name ?? "";

            saveAt = -1;
        }

        // See RecolorTables.
        private static void TakeTables (string guid)
        {
            var store = RecolorPalettes.instance;
            var tables = RecolorTables.Take(guid);

            foreach (var table in tables.Where(table => !store.palettes.Any(palette => palette.imageGuid == guid && string.Equals(palette.name, table.name, StringComparison.OrdinalIgnoreCase))))
                store.palettes.Add(new RecolorPalettes.Palette
                {
                    imageGuid = guid,
                    name = table.name,
                    exact = true,
                    swaps = table.swaps.Select(swap => new RecolorPalettes.Swap { from = swap.from, to = swap.to }).ToList(),
                    pins = table.swaps.Select(swap => new PalettePin { from = swap.from, to = swap.to, kind = PinKind.Exact }).ToList()
                });

            if (tables.Count > 0)
                store.Save();
        }

        private void Keep ()
        {
            isTableChanged = null;
            saveAt = EditorApplication.timeSinceStartup + 0.5;
        }

        // Writes the table for its image, when it changed. An image with nothing set isn't kept. Neither is a
        // step: its colours aren't the file's, and it goes with the window.
        private void Flush ()
        {
            if (saveAt < 0)
                return;

            saveAt = -1;

            var changed = KeepImports() || storeChanged;

            storeChanged = false;

            if (!string.IsNullOrEmpty(loadedGuid))
            {
                changed |= KeepOutput();

                if (!window.Addons.Any(addon => addon.IsNotTheFile))
                    changed |= KeepTable();
            }

            if (changed)
                RecolorPalettes.instance.Save();
        }

        // True when it changed the store.
        private bool KeepImports ()
        {
            var store = RecolorPalettes.instance;

            if (!importsRead || store.imports.Select(JsonUtility.ToJson).SequenceEqual(imports.Select(JsonUtility.ToJson)))
                return false;

            store.imports = imports.Select(import => import.Copy()).ToList();

            return true;
        }

        // The same, for the table of the image.
        private bool KeepTable ()
        {
            var store = RecolorPalettes.instance;
            var index = store.tables.FindIndex(each => each.imageGuid == loadedGuid);
            var isEmpty = pins.Count == 0 && moves.Count == 0 && leads.Count == 0 && exact == NoShades && Mathf.Approximately(similarity, PaletteGroups.DefaultSimilarity) &&
                          Mathf.Approximately(outline, PaletteGroups.DefaultOutline) && Mathf.Approximately(greys, PaletteGroups.DefaultGreys);

            if (isEmpty)
            {
                if (index >= 0)
                    store.tables.RemoveAt(index);

                return index >= 0;
            }

            var table = new RecolorPalettes.Table
            {
                imageGuid = loadedGuid, inResult = inResult, fromSaved = tableOf, fromImport = tableOf.Length > 0 ? "" : imports.FirstOrDefault(import => import.name == tableFrom)?.id ?? ""
            };

            Write(table);

            if (index < 0)
                store.tables.Add(table);
            else if (JsonUtility.ToJson(store.tables[index]) == JsonUtility.ToJson(table))
                return false;
            else
                store.tables[index] = table;

            return true;
        }

        // The same, for how the saved palettes are saved as images. One left as it starts isn't kept.
        private bool KeepOutput ()
        {
            var outputs = RecolorPalettes.instance.outputs;
            var index = outputs.FindIndex(each => each.imageGuid == loadedGuid);

            output.imageGuid = loadedGuid;

            var now = JsonUtility.ToJson(output);

            if (now == JsonUtility.ToJson(index >= 0 ? outputs[index] : new RecolorPalettes.Output { imageGuid = loadedGuid }))
                return false;

            if (index >= 0)
                outputs.RemoveAt(index);

            if (now != JsonUtility.ToJson(new RecolorPalettes.Output { imageGuid = loadedGuid }))
                outputs.Add(JsonUtility.FromJson<RecolorPalettes.Output>(now));

            return true;
        }

        internal override bool Update ()
        {
            if (saveAt >= 0 && EditorApplication.timeSinceStartup >= saveAt)
                Flush();

            return false;
        }

        internal override void OnDisable () => Flush();

        // With the image, before anything of it is drawn.
        internal override void OnImageLoaded () => LoadTable();

        internal override void BeforeRecolor ()
        {
            LoadTable();
        }

        // The result became a step, with the new colours in it. The table starts over there, and the one kept
        // for the file stays as it was.
        internal void Baked ()
        {
            Flush();
            Clear();
            saveAt = -1;
        }

        // Back to no change at all, such as after the result was baked in as a step. The groups stay.
        internal void Clear ()
        {
            pins.Clear();
            inResult = false;
            tableOf = "";
            tableFrom = "";
            renaming = null;
            Changed();
        }

        // The result goes back to the From and To colours. The table keeps its colours.
        internal void Hide ()
        {
            if (!inResult && !sheetInResult)
                return;

            inResult = false;
            sheetInResult = false;
            window.dirty = true;
            Keep();
        }

        private void Show ()
        {
            inResult = true;
            sheetInResult = false;
            window.dirty = true;
            window.Repaint();
            Keep();
            TellOthers();
        }

        // A click on the image also picks its row. With tolerance, a shade's is its main colour's until the
        // group is open.
        internal override void OnSelectionChanged (bool startedOver)
        {
            if (!startedOver || !showPalette || window.original == null)
                return;

            ReadColours();

            var group = GroupOf(window.fromColor);

            if (group == null)
                return;

            hasSelected = true;
            selected = exact || group.open ? window.fromColor : group.main;
            scrollToSelected = true;
        }

        private PaletteGroup GroupOf (Color32 colour)
        {
            var key = PaletteMath.Key(colour);

            return groups.FirstOrDefault(group => group.All.Any(each => PaletteMath.Key(each) == key));
        }

        internal override bool ReplaceResult ()
        {
            // Here, and not before, as it can go only in the selection, which is known by now.
            MakeSheetPreview();

            if (!InUse)
                return false;

            window.result.SetPixels32(Applied(out var changed));
            window.result.Apply();
            window.changedPixels = changed;

            return true;
        }

        // The image with the new colours: every pixel with one that changes takes its new one, and keeps its
        // transparency.
        private Color32[] Applied (out int changed)
        {
            var w = window;
            var changes = new bool[w.colours.Length];
            var to = new Color32[w.colours.Length];

            foreach (var swap in Swaps())
            {
                var index = w.IndexOf(swap.from);

                if (index < 0)
                    continue;

                changes[index] = true;
                to[index] = swap.to;
            }

            var pixels = (Color32[]) w.pixelCache.Clone();
            var region = window.Mask();
            var kept = w.Kept();

            changed = 0;

            for (var i = 0; i < pixels.Length; i++)
            {
                var colour = w.colourOf[i];

                if (!changes[colour] || kept[colour] || pixels[i].a == 0 || (region != null && !region[i]))
                    continue;

                var pixel = to[colour];

                pixel.a = pixels[i].a;
                pixels[i] = pixel;
                changed++;
            }

            return pixels;
        }

        // The image with a saved palette, as loading it shows it. The table stays as it is.
        internal Color32[] PixelsWith (RecolorPalettes.Palette palette) => PixelsAfter(() => Restore(palette));

        // The same, with an imported one.
        internal Color32[] PixelsWith (RecolorPalettes.Imported import) => PixelsAfter(() => Take(Matched(import)));

        private Color32[] PixelsAfter (Action change) => After(change, () => Applied(out _));

        // Every colour that changes with a saved palette, by the ones the image has now.
        private List<RecolorPalettes.Swap> SwapsWith (RecolorPalettes.Palette palette) => After(() => Restore(palette), Swaps);

        // Reads something with a change made to the table, which then goes back to how it was.
        private T After<T> (Action change, Func<T> read)
        {
            ReadColours();

            var kept = (exact, similarity, outline, greys, groups, pins, moves, leads, hasSelected);

            try
            {
                change();

                return read();
            }
            finally
            {
                (exact, similarity, outline, greys, groups, pins, moves, leads, hasSelected) = kept;
                swaps = null;
            }
        }

        // Under the To colour, so it's clear why changing it does nothing.
        internal override void AfterColours ()
        {
            // The same from the layout to the repaint, also when the result changes hands between them.
            if (Event.current.type == EventType.Layout)
                showsInUse = InUse || ShowsSheet();

            if (!showsInUse)
                return;

            // At set places, so a narrow column cuts the text short instead of growing past its width.
            const float buttonWidth = 68f;
            var row = window.underTo;
            var button = new Rect(row.xMax - buttonWidth, row.y, buttonWidth, row.height);
            var label = new Rect(row.x, row.y, 0f, row.height) { xMax = button.x - 2f };

            GUI.Label(label, new GUIContent((ShowsSheet() ? "Showing all palettes" : "Showing palette swap") + (window.HasMask ? ", masked" : ""),
                "The result comes from the Palette swap section, not from the From and To colours. From / To goes back to them; the palette swap keeps its colours."), EditorStyles.miniLabel);

            if (!GUI.Button(button, new GUIContent("From / To", "Goes back to the From and To colours. The palette swap keeps its colours."), EditorStyles.miniButton))
                return;

            Hide();
            window.Repaint();
            GUIUtility.ExitGUI();
        }

        internal override void DrawSections ()
        {
            LoadTable();

            SetOpen(RecolorWindow.Section("Palette swap",
                NoShades ? "Changes the colours of the image all at once, each one to the colour you pick or to one of a palette." : "Changes the colours of the image all at once: the main ones with their shades, or each exact colour on its own.", showPalette,
                Swaps().Count > 0 ? $"{Swaps().Count}" : null));

            if (!showPalette)
                return;

            // What a button does waits until everything is drawn, as it can change what there is to draw.
            Action action = null;

            // A click in the window is on something else, or on another colour.
            if (Event.current.rawType == EventType.MouseDown)
                pickerField = null;

            window.DrawMask("The images and the sheet of palettes too.");
            DrawTable(ref action);
            EditorGUILayout.Space(6f);
            DrawPalettes(ref action);

            if (action == null)
                return;

            action();
            window.Repaint();
            GUIUtility.ExitGUI();
        }

        // The preview shows all the palettes only while the section is open, so they're made again when it opens.
        internal void SetOpen (bool open)
        {
            if (showPalette == open)
                return;

            showPalette = open;
            window.dirty = true;
            window.Repaint();
        }

        private static readonly GUIContent[] Modes =
        {
            new("With tolerance", "Lists the main colours. The ones alike are their shades and follow them, so the shading stays. The arrow sets how alike."),
            new("Exact colours", "Lists every colour of the image, and each one changes on its own.")
        };

        private static readonly GUIContent Locked = new("With tolerance (Pro)",
            "Recolor Pro, on the Unity Asset Store, lists the main colours, and their shades follow each one, so the shading stays.");

        // Any change here groups the colours again, but for what was moved by hand, and shows at once.
        private void DrawGroupOptions (ref Action action)
        {
            EditorGUI.BeginChangeCheck();

            var shown = ToShown(similarity);
            var tolerance = RecolorShared.Slider(new GUIContent("Tolerance",
                "How different the shades of one group can be, from 0 to 100. It starts at 50. Raise it when a part is split in several groups; lower it when two parts share one."), shown, 0f, 100f);

            // Left alone, it stays exactly as it is.
            var newSimilarity = Mathf.Approximately(tolerance, shown) ? similarity : FromShown(tolerance);
            var newOutline = RecolorShared.Slider(new GUIContent("Outline",
                "Colours darker than this go together, marked Outline in the table, whatever their hue, so a dark blue outline isn't a shade of blue clothes. 0 turns it off."), outline * 100f, 0f, 60f) / 100f;
            var newGreys = RecolorShared.Slider(new GUIContent("Greys",
                "Colours with less colour than this go together, marked Grey in the table, so bluish metal isn't a shade of blue clothes. 0 turns it off."), greys * 100f, 0f, 20f) / 100f;

            if (EditorGUI.EndChangeCheck())
                action = () => SetGrouping(newSimilarity, newOutline, newGreys);

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("Drag a colour onto another group to move it there and lock it.", EditorStyles.wordWrappedMiniLabel);

                if (GUILayout.Button(new GUIContent("Reset", "The settings go back to how they start, and the groups start over, also what was moved by hand."), EditorStyles.miniButton, GUILayout.Width(48f)))
                    action = () =>
                    {
                        moves.Clear();
                        leads.Clear();
                        SetGrouping(PaletteGroups.DefaultSimilarity, PaletteGroups.DefaultOutline, PaletteGroups.DefaultGreys);
                    };
            }
        }

        // The similarity goes from 0 to 3 and starts at 1. It shows from 0 to 100, with that 1 in the middle.
        private static float ToShown (float similarity) => similarity <= 1f ? similarity * 50f : 50f + (similarity - 1f) * 25f;

        private static float FromShown (float shown) => shown <= 50f ? shown / 50f : 1f + (shown - 50f) / 25f;

        internal void SetGrouping (float newSimilarity, float newOutline, float newGreys)
        {
            similarity = newSimilarity;
            outline = newOutline;
            greys = newGreys;
            Regroup();
        }

        private void DrawTable (ref Action action)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                // The arrow is part of the button it's for.
                using (new EditorGUI.DisabledScope(NoShades))
                    if (GUILayout.Toggle(!exact, NoShades ? Locked : Modes[0], "ButtonLeft") && exact)
                        action = () => SetExact(false);

                using (new EditorGUI.DisabledScope(exact))
                    showGroupOptions = RecolorShared.OptionsToggle(showGroupOptions, "The tolerance, and how else the colours are grouped.", "ButtonRight");

                if (GUILayout.Toggle(exact, Modes[1], GUI.skin.button) && !exact)
                    action = () => SetExact(true);

                using (new EditorGUI.DisabledScope(Swaps().Count == 0))
                    if (GUILayout.Button(new GUIContent("Clear", exact ? "Every colour goes back to its own." : "Every colour goes back to its own. The groups stay."), GUILayout.Width(48f)))
                        action = Clear;
            }

            if (!exact && showGroupOptions)
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                    DrawGroupOptions(ref action);

            if (allColours > MaxColours)
                EditorGUILayout.LabelField($"This image has {allColours} colours. Only the {MaxColours} most used can change, so some pixels may keep their colour.", EditorStyles.wordWrappedMiniLabel);

            if (exact && pixelsOf.Count > MaxRows)
                EditorGUILayout.LabelField($"Showing the {MaxRows} most used of {allColours} colours. A click on the image lists the one under it too.", EditorStyles.wordWrappedMiniLabel);

            var rows = Rows();
            var view = Mathf.Min(rows.Count, VisibleRows) * RowHeight + 2f;

            if (scrollToSelected && Event.current.type == EventType.Layout)
            {
                var index = rows.FindIndex(row => row.hidden == 0 && IsSelected(row.colour));

                // Only as far as it takes to bring the row in.
                if (index >= 0)
                    tableScroll.y = Mathf.Clamp(tableScroll.y, (index + 1) * RowHeight - view, index * RowHeight);

                scrollToSelected = false;
            }

            var pinned = PaletteGroups.Pinned(pins);

            tableScroll = EditorGUILayout.BeginScrollView(tableScroll, GUILayout.Height(view));

            var table = GUILayoutUtility.GetRect(10f, rows.Count * RowHeight, GUILayout.ExpandWidth(true));

            for (var i = 0; i < rows.Count; i++)
                DrawRow(new Rect(table.x, table.y + i * RowHeight, table.width, RowHeight), rows[i], i, pinned, ref action);

            HandleRows(table, view, rows, ref action);

            EditorGUILayout.EndScrollView();
        }

        // From the colour in the image to the arrow: a click there selects the row, and a drag moves it.
        private Rect PickArea (Rect rect, Row row)
        {
            var left = exact ? 4f : row.isMain ? 20f : 34f;

            return new Rect(rect.x + left, rect.y, 28f + 4f + 54f + 18f, rect.height);
        }

        private void HandleRows (Rect table, float view, List<Row> rows, ref Action action)
        {
            var current = Event.current;
            var id = GUIUtility.GetControlID("Nefisto.Recolor.PaletteRows".GetHashCode(), FocusType.Passive);
            var y = current.mousePosition.y - table.y;
            var index = Mathf.FloorToInt(y / RowHeight);

            // Rows scrolled out of view are under the mouse too when it leaves the table. Letting go outside
            // it, such as over the image, moves nothing.
            var over = current.mousePosition.x >= table.x && current.mousePosition.x <= table.xMax && index >= 0 && index < rows.Count && y >= tableScroll.y && y <= tableScroll.y + view;
            var held = GUIUtility.hotControl == id;

            switch (current.GetTypeForControl(id))
            {
                case EventType.MouseDown when current.button == 0 && over && rows[index].hidden == 0 &&
                                              PickArea(new Rect(table.x, table.y + index * RowHeight, table.width, RowHeight), rows[index]).Contains(current.mousePosition):
                    GUIUtility.hotControl = id;
                    dragged = rows[index];
                    dragStart = current.mousePosition;
                    dragging = false;
                    current.Use();

                    break;

                case EventType.MouseDrag when held:
                    dragging |= !exact && (current.mousePosition - dragStart).magnitude > 5f;

                    // Near the top or the bottom, the table scrolls to the groups out of view.
                    if (dragging && y < tableScroll.y + 8f)
                        tableScroll.y -= RowHeight * 0.5f;
                    else if (dragging && y > tableScroll.y + view - 8f)
                        tableScroll.y += RowHeight * 0.5f;

                    current.Use();
                    window.Repaint();

                    break;

                case EventType.MouseUp when held:
                    GUIUtility.hotControl = 0;
                    current.Use();
                    window.Repaint();

                    var (from, colour, isMain) = (dragged.group, dragged.colour, dragged.isMain);

                    if (!dragging)
                    {
                        hasSelected = !IsSelected(colour);
                        selected = colour;
                    }
                    else if (over && rows[index].group != from)
                    {
                        var to = rows[index].group;

                        action = () =>
                        {
                            if (isMain)
                                Join(from, to);
                            else
                                MoveShade(from, colour, to);
                        };
                    }

                    dragging = false;

                    break;

                // The group it would go to, and the colour beside the mouse.
                case EventType.Repaint when held && dragging:
                    if (over && rows[index].group != dragged.group)
                        for (var i = 0; i < rows.Count; i++)
                            if (rows[i].group == rows[index].group)
                                EditorGUI.DrawRect(new Rect(table.x, table.y + i * RowHeight, table.width, RowHeight), RecolorShared.CurrentRowColour);

                    DrawSwatch(new Rect(current.mousePosition.x + 10f, current.mousePosition.y - 8f, 28f, 16f), dragged.colour);

                    break;
            }
        }

        // A main colour, a shade under it, or how many shades aren't listed.
        private struct Row
        {
            public PaletteGroup group;
            public Color32 colour;
            public bool isMain;
            public int hidden;
        }

        // Every main colour and, under the open ones, their most used shades from dark to light. With Exact
        // colours, every colour. The outline and the greys are always the last ones.
        private List<Row> Rows ()
        {
            var rows = new List<Row>();

            // In the order of an exported palette, whatever the groups.
            if (exact)
            {
                var groupOf = groups.SelectMany(group => group.All.Where(colour => mostUsed.Contains(PaletteMath.Key(colour)) || IsSelected(colour)).Select(colour => (colour, group)))
                    .ToDictionary(each => PaletteMath.Key(each.colour));

                return PaletteMath.InOrder(groupOf.Values.Select(each => each.colour)).Select(colour => new Row { group = groupOf[PaletteMath.Key(colour)].group, colour = colour }).ToList();
            }

            foreach (var group in groups.OrderBy(group => PaletteGroups.Place(group, outline, greys)))
            {
                rows.Add(new Row { group = group, colour = group.main, isMain = true });

                if (!group.open || group.shades.Count == 0)
                    continue;

                // The selected one is always listed.
                var shown = group.shades.Where((shade, i) => i < MaxShades || IsSelected(shade)).OrderBy(shade => PaletteMath.Lab(shade).x).ToList();

                rows.AddRange(shown.Select(shade => new Row { group = group, colour = shade }));

                if (shown.Count < group.shades.Count)
                    rows.Add(new Row { group = group, hidden = group.shades.Count - shown.Count });
            }

            return rows;
        }

        // The colour in the image and the new one, with a button to take the change back and a menu to move
        // it to another group. A main colour starts with the arrow that lists its shades; a shade, with the
        // button that makes it the main one. An exact colour has neither, and no menu.
        private void DrawRow (Rect rect, Row row, int index, Dictionary<int, PalettePin> pinned, ref Action action)
        {
            var startWidth = exact ? 0f : 18f;
            var menuWidth = exact ? 0f : 16f;
            const float swatchWidth = 28f;
            const float codeWidth = 54f;
            const float lockWidth = 13f;
            const float arrowWidth = 18f;
            const float resetWidth = 22f;

            var group = row.group;
            var colour = row.colour;
            var repaint = Event.current.type == EventType.Repaint;
            var line = new Rect(rect.x + (exact ? 4f : row.isMain ? 2f : 16f), rect.y + 2f, 0f, rect.height - 4f) { xMax = rect.xMax - 2f };

            if (row.hidden > 0)
            {
                GUI.Label(new Rect(line.x + startWidth, line.y, line.width - startWidth, line.height), $"and {row.hidden} less used, which follow it", EditorStyles.miniLabel);

                return;
            }

            var isSelected = IsSelected(colour);

            if (repaint)
                EditorGUI.DrawRect(rect, isSelected ? RecolorShared.CurrentRowColour : (exact ? index % 2 == 0 : row.isMain) ? RecolorShared.EvenRowColour : RecolorShared.OddRowColour);

            var start = new Rect(line.x, line.y, startWidth, line.height);

            if (exact)
            {
                // Nothing to open, and no main colour to pick.
            }
            else if (!row.isMain)
            {
                if (GUI.Toggle(start, false, new GUIContent("", "Make this the main colour. It trades places with the one there is and takes its new colour, and the others follow it."), EditorStyles.radioButton))
                    action = () => MakeMain(group, colour);
            }
            else if (group.shades.Count > 0)
            {
                var open = EditorGUI.Foldout(start, group.open, new GUIContent("", "The shades that follow this colour."), true);

                if (open != group.open)
                    action = () => group.open = open;
            }

            var swatch = new Rect(start.xMax, line.y, swatchWidth, line.height);
            var beside = new Rect(swatch.xMax + 4f, line.y, codeWidth, line.height);
            var own = pinned.ContainsKey(PaletteMath.Key(colour));
            var locked = !exact && IsLocked(colour);

            if (repaint)
            {
                DrawSwatch(swatch, colour);

                if (!exact)
                    beside.xMax -= lockWidth;

                // Beside a main colour its shades, or nothing without any; beside any other its code, bold when
                // it has its own new colour.
                if (row.isMain)
                    DrawStrip(beside, group.shades.Take(8).OrderBy(shade => PaletteMath.Lab(shade).x).ToList(), 2f);
                else
                    GUI.Label(beside, ColorUtility.ToHtmlStringRGB(colour), own ? EditorStyles.miniBoldLabel : EditorStyles.miniLabel);

                GUI.Label(new Rect(swatch.xMax + 4f + codeWidth + 2f, line.y, arrowWidth, line.height), "->", EditorStyles.miniLabel);
            }

            // Lit on what the settings leave where it is, faint on the rest. Before the row's own click.
            if (!exact)
            {
                var toggle = new Rect(swatch.xMax + 4f + codeWidth - lockWidth, line.y, lockWidth + 2f, line.height);
                var whole = row.isMain && group.shades.Count > 0;

                if (repaint)
                {
                    var before = GUI.color;

                    GUI.color = new Color(before.r, before.g, before.b, before.a * (locked ? 1f : 0.3f));
                    GUI.DrawTexture(new Rect(toggle.x + 1f, toggle.center.y - 6f, 12f, 12f), LockIcon, ScaleMode.ScaleToFit);
                    GUI.color = before;
                }

                if (GUI.Button(toggle, new GUIContent("", locked
                        ? $"Locked: the grouping settings leave {(whole ? "this group" : "this colour")} as it is. Click to unlock {(whole ? "it with its shades" : "it")}."
                        : $"Click to lock {(whole ? "this whole group" : "this colour in its group")}, so the grouping settings leave it as it is."), GUIStyle.none))
                    action = () => SetLocked(group, colour, !locked);
            }

            var pick = PickArea(rect, row);
            var pixels = pixelsOf.TryGetValue(PaletteMath.Key(colour), out var count) ? count : 0;

            GUI.Label(pick, new GUIContent("", $"{ColorUtility.ToHtmlStringRGB(colour)}, {RecolorWindow.Pixels(pixels)}. Click to select it, then click a colour of an imported palette to use it here." +
                                               (exact ? "" : row.isMain && group.shades.Count > 0 ? " Drag it onto another group to move it there with its shades." : " Drag it onto another group to move it there.")));

            var menu = new Rect(line.xMax - menuWidth, line.y, menuWidth, line.height);
            var reset = new Rect(menu.x - resetWidth - 2f, line.y, resetWidth, line.height);
            var field = new Rect(pick.xMax, line.y, reset.x - pick.xMax - 4f, line.height);

            // One of the Keep colours of the settings stays, whatever new colour it has here.
            var isKept = window.IsKept(colour);

            EditorGUI.BeginChangeCheck();

            Color picked;

            using (new EditorGUI.DisabledScope(isKept))
                picked = ColourField(field, $"Recolor.Table.{PaletteMath.Key(colour)}", isKept ? colour : PaletteGroups.NewColour(colour, group, pinned, !exact), true);

            if (EditorGUI.EndChangeCheck())
                Set(colour, picked);

            if (repaint && (isKept ? "Keep" : Kind(group, colour)) is { } kind)
                DrawKind(field, kind, picked);

            // A main colour takes its whole group back, so also when only a shade has a colour of its own.
            var canReset = own || (row.isMain && group.shades.Any(shade => pinned.ContainsKey(PaletteMath.Key(shade))));

            using (new EditorGUI.DisabledScope(!canReset))
                if (GUI.Button(reset, new GUIContent("X", row.isMain ? "This colour and its shades go back to the image's own." : exact ? "Back to the image's own colour." : "Follow the main colour again."), EditorStyles.miniButton))
                    action = () => Reset(group, colour);

            if (exact)
                return;

            menuStyle ??= new GUIStyle(GUI.skin.GetStyle("PaneOptions")) { imagePosition = ImagePosition.ImageOnly };

            if (GUI.Button(menu, new GUIContent("", "Moves this colour to another group."), menuStyle))
                ShowMenu(group, colour);
        }

        // What put a colour in its group, when it was the Outline or the Greys setting. One moved to another group by
        // hand has none.
        private string Kind (PaletteGroup group, Color32 colour)
        {
            if (exact)
                return null;

            var (main, lab) = (PaletteMath.Lab(group.main), PaletteMath.Lab(colour));

            return PaletteGroups.IsOutline(main, outline) && PaletteGroups.IsOutline(lab, outline) ? "Outline"
                : PaletteGroups.IsGrey(main, outline, greys) && PaletteGroups.IsGrey(lab, outline, greys) ? "Grey" : null;
        }

        // Over the new colour, where there is room for it at any width, in black or white to be read on it.
        private static void DrawKind (Rect field, string kind, Color over)
        {
            kindStyle ??= new GUIStyle(EditorStyles.miniLabel) { normal = { textColor = Color.white }, alignment = TextAnchor.MiddleLeft };

            var before = GUI.contentColor;

            GUI.contentColor = PaletteMath.Lab(over).x > 0.6f ? new Color(0f, 0f, 0f, 0.75f) : new Color(1f, 1f, 1f, 0.75f);
            GUI.Label(new Rect(field.x + 4f, field.y, field.width - 24f, field.height), kind, kindStyle);
            GUI.contentColor = before;
        }

        private void ShowMenu (PaletteGroup group, Color32 colour)
        {
            var menu = new GenericMenu();
            var isMain = PaletteMath.Key(group.main) == PaletteMath.Key(colour);

            // The menu's item runs after the window's own undo entry, so it needs one.
            void Add (string name, Action change) => menu.AddItem(new GUIContent(name), false, () =>
            {
                Undo.RecordObject(window, "Change colour groups");
                change();
                window.Repaint();
            });

            if (!isMain)
            {
                Add("Make main colour", () => MakeMain(group, colour));
                Add("Give it a group of its own", () => MoveShade(group, colour, null));
            }

            foreach (var other in groups.Where(other => other != group).OrderBy(other => PaletteGroups.Place(other, outline, greys)))
                Add($"{(isMain && group.shades.Count > 0 ? "Move it and its shades to" : "Move it to")}/{ColorUtility.ToHtmlStringRGB(other.main)}", () =>
                {
                    if (isMain)
                        Join(group, other);
                    else
                        MoveShade(group, colour, other);
                });

            menu.AddSeparator("");

            Add(IsLocked(colour) ? "Unlock" : "Lock", () => SetLocked(group, colour, !IsLocked(colour)));
            Add("Start the groups over", StartOver);
            menu.ShowAsContext();
        }

        // Gives every colour of a changed group the new one it has now as its own, so the result stays as it is.
        private void Hold (PaletteGroup group, PinKind kind)
        {
            var pinned = PaletteGroups.Pinned(pins);

            if (!group.All.Any(colour => pinned.ContainsKey(PaletteMath.Key(colour))))
                return;

            foreach (var colour in group.All.ToList())
                if (!pinned.ContainsKey(PaletteMath.Key(colour)))
                    pins.Add(new PalettePin { from = colour, to = PaletteGroups.NewColour(colour, group, pinned, !exact), kind = kind });
        }

        // Back from Exact colours. When nothing was changed there, the shades just follow again; otherwise every
        // colour of the group keeps the one it has.
        private void Release (PaletteGroup group)
        {
            var keys = new HashSet<int>(group.All.Select(PaletteMath.Key));
            var now = PaletteGroups.Pinned(pins);
            var after = PaletteGroups.Pinned(pins.Where(pin => pin.kind != PinKind.Held).ToList());

            if (group.All.All(colour => PaletteMath.Key(PaletteGroups.NewColour(colour, group, now, false)) == PaletteMath.Key(PaletteGroups.NewColour(colour, group, after, true))))
            {
                pins.RemoveAll(pin => pin.kind == PinKind.Held && keys.Contains(PaletteMath.Key(pin.from)));

                return;
            }

            Hold(group, PinKind.Exact);

            for (var i = 0; i < pins.Count; i++)
                if (pins[i].kind == PinKind.Held && keys.Contains(PaletteMath.Key(pins[i].from)))
                    pins[i] = new PalettePin { from = pins[i].from, to = pins[i].to, kind = PinKind.Exact };
        }

        // Colours that went to another group follow its main colour, but for shades with a colour picked for them.
        private void Follow (IEnumerable<Color32> colours)
        {
            var keys = new HashSet<int>(colours.Select(PaletteMath.Key));

            pins.RemoveAll(pin => pin.kind != PinKind.ByHand && keys.Contains(PaletteMath.Key(pin.from)));
        }

        // A shade trades places with the main colour, and takes the new colour picked for it: the group then
        // follows the shade there. One with a colour of its own already brings that one. In a group set one by
        // one, such as from a palette file, every colour keeps its own.
        internal void MakeMain (PaletteGroup group, Color32 shade)
        {
            var key = PaletteMath.Key(shade);
            var mainKey = PaletteMath.Key(group.main);
            var index = group.shades.FindIndex(each => PaletteMath.Key(each) == key);

            if (index < 0)
                return;

            var pinned = PaletteGroups.Pinned(pins);
            var hasMain = pinned.TryGetValue(mainKey, out var ofMain);
            var hasOwn = pinned.TryGetValue(key, out var own) && own.kind != PinKind.Held;

            if (!(hasMain && ofMain.kind == PinKind.Exact) && !(hasOwn && own.kind == PinKind.Exact))
            {
                var keys = new HashSet<int>(group.All.Select(PaletteMath.Key));

                pins.RemoveAll(pin => PaletteMath.Key(pin.from) == key || PaletteMath.Key(pin.from) == mainKey || (pin.kind == PinKind.Held && keys.Contains(PaletteMath.Key(pin.from))));

                if (hasOwn || hasMain)
                    pins.Add(new PalettePin { from = shade, to = hasOwn ? own.to : ofMain.to, kind = PinKind.Chosen });
            }

            NoLeads(group.All);
            leads.Add(shade);
            Lead(group, index);
            hasSelected = true;
            selected = shade;
            Changed();
        }

        private void Lead (PaletteGroup group, int index)
        {
            (group.main, group.shades[index]) = (group.shades[index], group.main);
            SortShades(group);
        }

        private void NoLeads (IEnumerable<Color32> colours)
        {
            var keys = new HashSet<int>(colours.Select(PaletteMath.Key));

            leads.RemoveAll(lead => keys.Contains(PaletteMath.Key(lead)));
        }

        // To another group, whose main colour it then follows, or to a new one of its own when there's none.
        internal void MoveShade (PaletteGroup from, Color32 shade, PaletteGroup to)
        {
            var key = PaletteMath.Key(shade);

            from.shades.RemoveAll(each => PaletteMath.Key(each) == key);
            moves.RemoveAll(move => PaletteMath.Key(move.colour) == key);
            NoLeads(new[] { shade });

            Rehang(from, shade);

            if (to == null)
            {
                pins.RemoveAll(pin => pin.kind == PinKind.Held && PaletteMath.Key(pin.from) == key);
                groups.Insert(groups.IndexOf(from) + 1, new PaletteGroup { main = shade });
                moves.Add(new PaletteMove { colour = shade, with = shade });
            }
            else
            {
                Follow(new[] { shade });
                moves.Add(new PaletteMove { colour = shade, with = Anchor(to, shade) });
                to.shades.Add(shade);
                SortShades(to);
            }

            Changed();
        }

        // The whole group becomes shades of another.
        internal void Join (PaletteGroup group, PaletteGroup into)
        {
            var anchor = Anchor(into, group.main);

            Follow(group.All);
            NoLeads(group.All);

            var keys = new HashSet<int>(group.All.Select(PaletteMath.Key));

            moves.RemoveAll(move => keys.Contains(PaletteMath.Key(move.colour)));
            moves.AddRange(group.All.Select(colour => new PaletteMove { colour = colour, with = anchor }));
            groups.Remove(group);
            into.shades.AddRange(group.All);
            SortShades(into);
            Changed();
        }

        private bool IsLocked (Color32 colour) => moves.Any(move => PaletteMath.Key(move.colour) == PaletteMath.Key(colour));

        // The colour of a group that others are moved beside: one the settings put there, the main one if it
        // is, or one with a group of its own. When what's left was all moved there, the main one becomes that.
        // Never the one given, which isn't the group's main colour.
        private Color32 Anchor (PaletteGroup group, Color32 except)
        {
            var movedTo = moves.ToDictionary(move => PaletteMath.Key(move.colour), move => PaletteMath.Key(move.with));

            foreach (var colour in group.All)
                if (PaletteMath.Key(colour) != PaletteMath.Key(except) && (!movedTo.TryGetValue(PaletteMath.Key(colour), out var with) || with == PaletteMath.Key(colour)))
                    return colour;

            moves.RemoveAll(move => PaletteMath.Key(move.colour) == PaletteMath.Key(group.main));
            moves.Add(new PaletteMove { colour = group.main, with = group.main });

            return group.main;
        }

        // The ones locked beside a colour that leaves the group, or is no longer locked there, stay in the group,
        // beside another.
        private void Rehang (PaletteGroup group, Color32 leaving)
        {
            var key = PaletteMath.Key(leaving);

            if (!moves.Any(move => PaletteMath.Key(move.with) == key && PaletteMath.Key(move.colour) != key))
                return;

            var other = Anchor(group, leaving);

            for (var i = 0; i < moves.Count; i++)
                if (PaletteMath.Key(moves[i].with) == key && PaletteMath.Key(moves[i].colour) != key)
                    moves[i] = new PaletteMove { colour = moves[i].colour, with = other };
        }

        // Locked, a colour stays in its group whatever the settings do. A main colour locks its whole group.
        // Unlocked, it stays there too, until a setting changes.
        internal void SetLocked (PaletteGroup group, Color32 colour, bool on)
        {
            Keep();

            var isMain = PaletteMath.Key(group.main) == PaletteMath.Key(colour);
            var keys = new HashSet<int>((isMain ? group.All : new[] { colour }).Select(PaletteMath.Key));

            if (!isMain)
                Rehang(group, colour);

            moves.RemoveAll(move => keys.Contains(PaletteMath.Key(move.colour)));

            if (!on)
                return;

            if (isMain)
                moves.AddRange(group.All.Select(each => new PaletteMove { colour = each, with = group.main }));
            else
                moves.Add(new PaletteMove { colour = colour, with = Anchor(group, colour) });
        }

        // Without what was moved or locked by hand. The settings stay.
        private void StartOver ()
        {
            moves.Clear();
            leads.Clear();
            Regroup();
        }

        // The groups the settings make, with what was moved by hand put where it was moved to, and what was
        // made a main colour by hand as one.
        private List<PaletteGroup> MakeGroups (IReadOnlyList<(Color32 colour, int pixels)> colours)
        {
            flat = NoShades;

            if (flat)
                return colours.Count == 0 ? new List<PaletteGroup>() : new List<PaletteGroup> { new() { main = colours[0].colour, shades = colours.Skip(1).Select(each => each.colour).ToList() } };

            var made = PaletteShades.Pro.Make(colours, similarity, outline, greys);

            // Taken out of the groups only once they're made, so the other colours group as they did before.
            var here = moves.Where(move => pixelsOf.ContainsKey(PaletteMath.Key(move.colour)) && pixelsOf.ContainsKey(PaletteMath.Key(move.with))).ToList();

            if (here.Count > 0)
            {
                var keys = new HashSet<int>(here.Select(move => PaletteMath.Key(move.colour)));

                made = made.Select(group => group.All.Where(colour => !keys.Contains(PaletteMath.Key(colour))).ToList())
                    .Where(left => left.Count > 0)
                    .Select(left => new PaletteGroup { main = left[0], shades = left.Skip(1).ToList() }).ToList();

                made.AddRange(here.Where(move => PaletteMath.Key(move.colour) == PaletteMath.Key(move.with)).Select(move => new PaletteGroup { main = move.colour }));

                var groupOf = made.SelectMany(group => group.All.Select(colour => (key: PaletteMath.Key(colour), group))).ToDictionary(each => each.key, each => each.group);

                foreach (var move in here.Where(move => PaletteMath.Key(move.colour) != PaletteMath.Key(move.with)))
                    if (groupOf.TryGetValue(PaletteMath.Key(move.with), out var group))
                        group.shades.Add(move.colour);
                    else
                        made.Add(new PaletteGroup { main = move.colour });

                foreach (var group in made)
                    SortShades(group);

                made = made.OrderByDescending(group => group.All.Sum(colour => (long) pixelsOf[PaletteMath.Key(colour)])).ToList();
            }

            var leading = new HashSet<int>(leads.Select(PaletteMath.Key));

            foreach (var group in made)
            {
                var index = leading.Contains(PaletteMath.Key(group.main)) ? -1 : group.shades.FindIndex(shade => leading.Contains(PaletteMath.Key(shade)));

                if (index >= 0)
                    Lead(group, index);
            }

            return made;
        }

        private void SortShades (PaletteGroup group)
            => group.shades = group.shades.OrderByDescending(shade => pixelsOf.TryGetValue(PaletteMath.Key(shade), out var pixels) ? pixels : 0).ToList();

        // Groups the colours again, with the settings there are. What was moved by hand and the colours picked
        // stay, and the shades follow them in the new groups.
        private void Regroup ()
        {
            var open = new HashSet<int>(groups.Where(group => group.open).Select(group => PaletteMath.Key(group.main)));
            var picked = pins.Where(pin => pin.kind != PinKind.Held).ToList();

            groups.Clear();
            readFrom = null;
            ReadColours();
            pins = picked;

            LeadByPicked();

            foreach (var group in groups)
                group.open = open.Contains(PaletteMath.Key(group.main));

            Changed();
        }

        // A colour that was picked stays the one its group follows, also when the group now has one more used,
        // such as after joining the outline. Of two picked, the one made a main colour by hand leads, and the
        // other keeps its own colour.
        private void LeadByPicked ()
        {
            var chosen = new HashSet<int>(pins.Where(pin => pin.kind == PinKind.Chosen).Select(pin => PaletteMath.Key(pin.from)));
            var leading = new HashSet<int>(leads.Select(PaletteMath.Key));

            foreach (var group in groups)
            {
                if (chosen.Contains(PaletteMath.Key(group.main)))
                    continue;

                var index = group.shades.FindIndex(shade => chosen.Contains(PaletteMath.Key(shade)) && leading.Contains(PaletteMath.Key(shade)));

                if (index < 0)
                    index = group.shades.FindIndex(shade => chosen.Contains(PaletteMath.Key(shade)));

                if (index >= 0)
                    Lead(group, index);
            }
        }

        // The image has other colours now, such as after a shade was added to it in another program. The ones it
        // had keep the new colour they had, and the ones it didn't follow the main colour of their group.
        private void Adopt (List<PaletteGroup> before, List<RecolorPalettes.Swap> held)
        {
            var known = new HashSet<int>(before.SelectMany(group => group.All).Select(PaletteMath.Key));
            var changed = held.ToDictionary(swap => PaletteMath.Key(swap.from), swap => swap.to);
            var pinned = PaletteGroups.Pinned(pins);

            swaps = null;
            LeadByPicked();

            foreach (var group in groups)
            {
                // One the image didn't have has no new colour to follow: one that has leads.
                if (!known.Contains(PaletteMath.Key(group.main)))
                {
                    var index = group.shades.FindIndex(shade => changed.ContainsKey(PaletteMath.Key(shade)));

                    if (index >= 0)
                        Lead(group, index);
                }

                // The main colour it followed is gone from the image, so it leads with the one it had.
                if (!pinned.ContainsKey(PaletteMath.Key(group.main)) && changed.TryGetValue(PaletteMath.Key(group.main), out var to))
                    pins.Add(new PalettePin { from = group.main, to = to, kind = PinKind.Chosen });
            }

            Settle(known, held);

            // The ones gone keep theirs too, for when they're back.
            pinned = PaletteGroups.Pinned(pins);
            pins.AddRange(held.Where(swap => !pixelsOf.ContainsKey(PaletteMath.Key(swap.from)) && !pinned.ContainsKey(PaletteMath.Key(swap.from)))
                .Select(swap => new PalettePin { from = swap.from, to = swap.to, kind = PinKind.Exact }));
        }

        // The colours given take the new one they have in the list, or stay, where following their main colour
        // would take them elsewhere.
        private void Settle (HashSet<int> given, List<RecolorPalettes.Swap> held)
        {
            var changed = held.ToDictionary(swap => PaletteMath.Key(swap.from), swap => swap.to);
            var pinned = PaletteGroups.Pinned(pins);

            foreach (var group in groups)
                foreach (var colour in group.All.Where(colour => given.Contains(PaletteMath.Key(colour)) && !pinned.ContainsKey(PaletteMath.Key(colour))))
                {
                    var to = changed.TryGetValue(PaletteMath.Key(colour), out var own) ? own : colour;

                    if (PaletteMath.Key(PaletteGroups.NewColour(colour, group, pinned, !exact)) != PaletteMath.Key(to))
                        pins.Add(new PalettePin { from = colour, to = to, kind = PinKind.Exact });
                }

            swaps = null;
        }

        private void Reset (PaletteGroup group, Color32 colour)
        {
            var isMain = !exact && PaletteMath.Key(group.main) == PaletteMath.Key(colour);
            var keys = new HashSet<int>((isMain ? group.All : new[] { colour }).Select(PaletteMath.Key));

            pins.RemoveAll(pin => keys.Contains(PaletteMath.Key(pin.from)));
            Changed();
        }

        private bool IsSelected (Color32 colour) => hasSelected && PaletteMath.Key(selected) == PaletteMath.Key(colour);

        private static void DrawSwatch (Rect rect, Color32 colour)
        {
            EditorGUI.DrawRect(rect, new Color(0f, 0f, 0f, 0.5f));
            EditorGUI.DrawRect(new Rect(rect.x + 1f, rect.y + 1f, rect.width - 2f, rect.height - 2f), new Color32(colour.r, colour.g, colour.b, 255));
        }

        // Gives a colour a new one. With tolerance, a main colour takes along its shades, but for the ones set
        // by hand.
        internal void Set (Color32 from, Color32 to)
        {
            var group = GroupOf(from);

            if (group == null)
                return;

            to.a = 255;

            var isMain = !exact && PaletteMath.Key(group.main) == PaletteMath.Key(from);
            var follow = new HashSet<int>(isMain ? group.shades.Select(PaletteMath.Key) : Enumerable.Empty<int>());

            pins.RemoveAll(pin => PaletteMath.Key(pin.from) == PaletteMath.Key(from) || (pin.kind != PinKind.ByHand && follow.Contains(PaletteMath.Key(pin.from))));

            // Set to itself, a colour doesn't change. A shade then stays there, whatever its main colour does.
            var isShade = !exact && !isMain;

            if (isShade || PaletteMath.Key(from) != PaletteMath.Key(to))
                pins.Add(new PalettePin { from = from, to = to, kind = exact ? PinKind.Exact : isShade ? PinKind.ByHand : PinKind.Chosen });

            Changed();
            Show();
        }

        // Every colour of the image takes the new one it has in a list, or stays, whatever its group.
        private void Take (List<RecolorPalettes.Swap> list)
        {
            var listed = new HashSet<int>(list.Select(swap => PaletteMath.Key(swap.from)));

            swaps = null;
            pins = list.Select(swap => new PalettePin { from = swap.from, to = swap.to, kind = PinKind.Exact }).ToList();

            if (list.Count > 0)
                pins.AddRange(groups.SelectMany(group => group.All)
                    .Where(colour => !listed.Contains(PaletteMath.Key(colour)))
                    .Select(colour => new PalettePin { from = colour, to = colour, kind = PinKind.Exact }));
        }

        // The most colours an indexed image has. With more, each colour has the place of the main one of its group.
        private const int MaxIndexed = 256;

        // What the open image does with an imported palette: see ImportUse.
        private RecolorPalettes.ImportUse UseOf (RecolorPalettes.Imported import) => output.uses.FirstOrDefault(use => use.id == import.id);

        private bool IsOn (RecolorPalettes.Imported import) => UseOf(import) is { on: true };

        private MatchMode ModeOf (RecolorPalettes.Imported import) => UseOf(import)?.mode ?? import.mode;

        // The same, to change it.
        private RecolorPalettes.ImportUse ChangeUse (RecolorPalettes.Imported import)
        {
            var use = UseOf(import);

            if (use == null)
                output.uses.Add(use = new RecolorPalettes.ImportUse { id = import.id, mode = import.mode });

            return use;
        }

        // Each colour takes the place of the one given beside it, on every image to start with.
        private void SetIndexed (RecolorPalettes.Imported import, List<Color32> from)
        {
            import.mode = MatchMode.Index;
            import.from = new List<Color32>(from);
            ChangeUse(import).mode = import.mode;
        }

        internal RecolorPalettes.Imported PickedImport => pickedImport >= 0 && pickedImport < imports.Count ? imports[pickedImport] : null;

        // Every palette of the image in one list: the imported ones, then the ones made in the table. Each one that
        // is on is a version of the image, in the sheet and the images.
        private void DrawPalettes (ref Action action)
        {
            var guid = ImageGuid();
            var made = RecolorPalettes.instance.palettes.Where(palette => palette.imageGuid == guid).ToList();

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(new GUIContent("Palettes", "The ones that are on are saved by the buttons below. Imported ones and the ones made with New are listed for every image, each turned on or off there; the ones made in the table are of this image only. They are kept in " + RecolorPalettes.Path + ", with the project settings."),
                    EditorStyles.boldLabel, GUILayout.MinWidth(60f));

                if (GUILayout.Button(new GUIContent("New", $"Makes a palette with the colours of the image, the new ones of the table included, to change them here or in another tool. Each colour of the palette takes the place of one of the image. With more than {MaxIndexed} colours in the image, it has " + (NoShades ? "the most used ones." : "the main ones, and their shades follow.")), EditorStyles.miniButton, GUILayout.Width(40f)))
                    action = New;

                if (GUILayout.Button(new GUIContent("Import...", "Reads a .hex, .gpl, .pal, .json or Adobe .ase file, such as the ones from Lospec or Aseprite, and adds it to the list."), EditorStyles.miniButton, GUILayout.Width(62f)))
                    action = Import;
            }

            if (imports.Count + made.Count == 0)
                EditorGUILayout.LabelField("New makes a palette with the colours of the image, to change them. Import adds .hex, .gpl, .pal, .json or Adobe .ase files, such as the ones from Lospec or Aseprite.", EditorStyles.wordWrappedMiniLabel);

            if (Event.current.type == EventType.Layout)
            {
                var picked = !ShowsOnlyTable ? null : SavedInTable is { } saved ? KeyOf(saved) : ImportInTable?.id;

                if (picked != lastPicked && picked != null)
                    openPalette = picked;
                else if (picked == null && lastPicked != null && openPalette == lastPicked)
                    openPalette = null;

                lastPicked = picked;
            }

            for (var i = 0; i < imports.Count; i++)
                DrawImport(i, ref action);

            for (var i = 0; i < made.Count; i++)
                DrawMade(made[i], imports.Count + i, ref action);

            DrawTableChanges(ref action);

            using (new EditorGUILayout.HorizontalScope())
            {
                paletteName = EditorGUILayout.TextField(new GUIContent("Save table as", "Adds the colours set in the table to the list, under this name. An imported palette is in the list already, so this is for colours you set or changed yourself."), paletteName ?? "");

                using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(paletteName)))
                    if (GUILayout.Button(new GUIContent("Store", "Stores the table under this name, for this image: its colours and settings. One stored before with the same name is replaced."), EditorStyles.miniButton, GUILayout.Width(48f)))
                        action = StoreByName;
            }

            if (imports.Count + SavedHere().Count > 0)
                DrawOutput(Versions(), ref action);
        }

        // Under the list while the palette in the table was changed there: into the palette, or back to it.
        private void DrawTableChanges (ref Action action)
        {
            if (Event.current.type == EventType.Layout)
                changedName = IsTableChanged() ? tableOf.Length > 0 ? tableOf : tableFrom : null;

            if (changedName == null)
                return;

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(new GUIContent($"{changedName} was changed in the table", "The palette in the list is still as it was."), EditorStyles.miniLabel, GUILayout.MinWidth(60f));

                if (GUILayout.Button(new GUIContent("Save", $"Puts what the table has now in {changedName}. To keep both, use Save table as."), EditorStyles.miniButtonLeft, GUILayout.Width(44f)))
                    action = SaveTable;

                if (GUILayout.Button(new GUIContent("Undo", $"The table goes back to {changedName} as it is in the list."), EditorStyles.miniButtonRight, GUILayout.Width(44f)))
                    action = BackToPalette;
            }
        }

        private RecolorPalettes.Palette SavedInTable => tableOf.Length == 0 ? null : RecolorPalettes.instance.palettes.FirstOrDefault(IsInTable);

        private RecolorPalettes.Imported ImportInTable => tableFrom.Length == 0 ? null : imports.FirstOrDefault(IsInTable);

        private bool IsTableChanged ()
        {
            if (isTableChanged is { } known)
                return known;

            var now = Changes(Swaps());

            isTableChanged = SavedInTable is { } palette ? !now.SetEquals(Changes(SwapsWith(palette))) || Grouping() != After(() => Restore(palette), Grouping)
                : ImportInTable is { } import && !now.SetEquals(Changes(Matched(import)));

            return isTableChanged.Value;
        }

        // How the colours are grouped, to tell when it changed.
        private string Grouping ()
            => $"{similarity} {outline} {greys} {string.Join(" ", moves.Select(move => $"{PaletteMath.Key(move.colour)}>{PaletteMath.Key(move.with)}"))} | {string.Join(" ", leads.Select(PaletteMath.Key))}";

        // The table into the palette it's from.
        internal void SaveTable ()
        {
            if (SavedInTable is { } palette)
                SaveTable(palette);
            else if (ImportInTable is { } import)
                SaveTable(import);
        }

        // Into any other one it takes the place of what was there, so it asks.
        private static bool CanReplace (bool isInTable, string name)
            => isInTable || EditorUtility.DisplayDialog("Recolor", $"Replace the colours of '{name}' with the ones of the table?", "Replace", "Cancel");

        private void SaveTable (RecolorPalettes.Palette palette)
        {
            ReadColours();

            if (!CanReplace(IsInTable(palette), palette.name))
                return;

            Store(palette);
            window.dirty = true;
        }

        // It has a colour for each place, so when the table has two where it has one, the table is stored as a new palette.
        private void SaveTable (RecolorPalettes.Imported import)
        {
            ReadColours();

            if (ColoursFor(import) is { } colours)
            {
                if (!CanReplace(IsInTable(import), import.name))
                    return;

                import.Change(colours);
                tableOf = "";
                tableFrom = import.name;
            }
            else if (EditorUtility.DisplayDialog("Recolor", $"Several colours of the image share one of '{import.name}', and the table has different ones for them, or changed one it doesn't have. Save the table as a new palette?", "Save as new", "Cancel"))
                Store(new RecolorPalettes.Palette { name = FreeName(import.name) });

            window.dirty = true;
            Keep();
        }

        // Whether there's anything to save in a palette: the table has new colours, and not the ones it has already.
        private bool CanSaveIn (RecolorPalettes.Palette palette)
            => IsInTable(palette) ? IsTableChanged() : Swaps().Count > 0 && !Changes(Swaps()).SetEquals(Changes(SwapsWith(palette)));

        private bool CanSaveIn (RecolorPalettes.Imported import)
            => IsInTable(import) ? IsTableChanged() : Swaps().Count > 0 && !Changes(Swaps()).SetEquals(Changes(Matched(import)));

        private void BackToPalette ()
        {
            if (SavedInTable is { } palette)
                Load(palette);
            else if (ImportInTable is { } import)
                Match(import, ModeOf(import));
        }

        // What an imported palette would have to be for the image to look as the table has it. Null when it can't.
        private List<Color32> ColoursFor (RecolorPalettes.Imported import)
        {
            var now = Table((_, colour) => colour).ToDictionary(swap => PaletteMath.Key(swap.from), swap => swap.to);
            var colours = new List<Color32>(import.Shown);
            var taken = new HashSet<int>();

            foreach (var (colour, place) in Places(import))
            {
                var to = now[PaletteMath.Key(colour)];

                if (place < 0)
                {
                    if (PaletteMath.Key(to) != PaletteMath.Key(colour))
                        return null;
                }
                else if (taken.Add(place))
                    colours[place] = to;
                else if (PaletteMath.Key(colours[place]) != PaletteMath.Key(to))
                    return null;
            }

            return colours;
        }

        // The name, or with a number when a palette of the list has it.
        private string FreeName (string name)
        {
            var guid = ImageGuid();
            var taken = new HashSet<string>(imports.Select(import => import.name).Concat(RecolorPalettes.instance.palettes.Where(palette => palette.imageGuid == guid).Select(palette => palette.name)), StringComparer.OrdinalIgnoreCase);
            var free = name;

            for (var i = 2; taken.Contains(free); i++)
                free = $"{name} {i}";

            return free;
        }

        // The colours of the open palette, as squares. A click changes the one there, or, with a colour of the table
        // selected, uses it for that one when the palette can. With Shift it always changes the one there. A right click
        // has the menu to take it out, and + after the last one adds another.
        private void DrawColours (int index, List<Color32> colours, Action<int, Color32> change, Action<Color32> find, Action add, Action<int> remove, string addHint, ref Action action)
        {
            var uses = find != null && hasSelected;

            // Smaller when there are many, so the whole palette stays in sight.
            var size = colours.Count > 64 ? 12f : 20f;
            var columns = Mathf.Max(1, Mathf.FloorToInt((window.settingsWidth - 76f) / size));
            var grid = GUILayoutUtility.GetRect(columns * size + 6f, Mathf.Max(1, Mathf.CeilToInt((colours.Count + 1f) / columns)) * size, GUILayout.ExpandWidth(false));

            // In line with the text over and under it.
            grid.x += 6f;

            var current = Event.current;
            var clicks = find != null && current.type == EventType.MouseDown && current.button == 0 && !current.shift;
            var finds = clicks && (current.control || current.command);

            for (var i = 0; i < colours.Count; i++)
            {
                var (at, colour) = (i, colours[i]);
                var square = new Rect(grid.x + i % columns * size, grid.y + i / columns * size, size, size);

                // Before the field, which would open the colour picker. The field is there all the same, as the picker
                // changes nothing without the one it's open for.
                if ((finds || (clicks && uses)) && square.Contains(current.mousePosition))
                {
                    current.Use();
                    action = finds ? () => find(colour) : () => Set(selected, colour);
                }

                // Also before the field, which has a menu of its own.
                if (current.type == EventType.MouseDown && current.button == 1 && square.Contains(current.mousePosition))
                {
                    current.Use();
                    ShowColourMenu(colour, colours.Count > 1, to => change(at, to), () => remove(at));
                }

                GUI.Label(square, new GUIContent("", $"{ColorUtility.ToHtmlStringRGB(colour)}. {(uses ? "Shift+click" : "Click")} to change it in this palette, right-click to take it out."));
                EditorGUI.BeginChangeCheck();

                var picked = ColourField(square, $"Recolor.Palette {index}.{i}", colour, false);

                if (EditorGUI.EndChangeCheck())
                {
                    Color32 to = picked;

                    to.a = 255;
                    action = () => change(at, to);
                }
            }

            addStyle ??= new GUIStyle(EditorStyles.miniButton) { padding = new RectOffset(), margin = new RectOffset(), fixedHeight = 0f };

            var last = colours.Count;

            if (GUI.Button(new Rect(grid.x + last % columns * size + 1f, grid.y + last / columns * size + 1f, size - 2f, size - 2f), new GUIContent("+", addHint), addStyle))
                action = add;
        }

        private static GUIStyle addStyle;

        private void ShowColourMenu (Color32 colour, bool canRemove, Action<Color32> change, Action remove)
        {
            var menu = new GenericMenu();
            var canPaste = ColorUtility.TryParseHtmlString("#" + EditorGUIUtility.systemCopyBuffer.Trim().TrimStart('#'), out var pasted);

            Color32 to = pasted;

            to.a = 255;
            Add(menu, "Remove", canRemove, "Remove palette colour", remove);
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Copy"), false, () => EditorGUIUtility.systemCopyBuffer = "#" + ColorUtility.ToHtmlStringRGB(colour));
            Add(menu, "Paste", canPaste, "Change palette colour", () => change(to));
            menu.ShowAsContext();
        }

        private const string PlaceHint = "Adds a colour of the image that isn't in this palette, the one selected in the table or the next one, to change it here.";

        private string AddHint (RecolorPalettes.Imported import) => ModeOf(import) == MatchMode.Index ? PlaceHint : "Adds the To colour of the settings to this palette. Click it here to change it.";

        // The colour picker finds the field it's open for by its control ID. The first change can put the palette in the
        // preview, which adds and takes out controls before the field, and so gives it another ID: it's focused again
        // by name then, or the picker would change nothing from there on.
        private Color ColourField (Rect rect, string name, Color colour, bool eyedropper)
        {
            EditorGUI.BeginChangeCheck();
            GUI.SetNextControlName(name);

            var picked = EditorGUI.ColorField(rect, GUIContent.none, colour, eyedropper, false, false);

            if (EditorGUI.EndChangeCheck())
            {
                // The picker also keeps the ID the field had when it opened, and by now another field can have it.
                if (Event.current.commandName == "ColorPickerChanged" && pickerField != null && pickerField != name && GUI.GetNameOfFocusedControl() != name)
                {
                    GUI.changed = false;

                    return colour;
                }

                pickerField = name;
            }
            else if (pickerField == name && EditorWindow.focusedWindow != window && GUI.GetNameOfFocusedControl() != name)
                GUI.FocusControl(name);

            return picked;
        }

        // A palette in one line: if it's on, its name, a few of its colours and X. The open one has all of them below, with
        // what else there is to set. The picked one is in bold.
        private void DrawRow (int index, string key, bool isPicked, bool on, bool canBeOn, GUIContent name, List<Color32> colours,
            Action toggle, Action click, Action<string> rename, Action menu, GUIContent remove, Action onRemove, Action drawOpen, ref Action action)
        {
            using var row = new EditorGUILayout.VerticalScope();

            // With no margin, so the line starts at the same place whether the palette is open or not.
            GUILayoutUtility.GetRect(0f, 0f);

            if (Event.current.type == EventType.Repaint)
                EditorGUI.DrawRect(row.rect, isPicked ? RecolorShared.CurrentRowColour : index % 2 == 0 ? RecolorShared.EvenRowColour : RecolorShared.OddRowColour);

            var colour = GUI.color;
            var dimmed = on ? colour : new Color(colour.r, colour.g, colour.b, colour.a * 0.45f);
            var isOpen = openPalette == key;

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!canBeOn))
                    if (GUILayout.Toggle(on, new GUIContent("", "On, the sheet and the images made from this image have this palette. Off, it stays in the list only."), GUILayout.Width(16f)) != on)
                        action = toggle;

                var arrow = GUILayoutUtility.GetRect(14f, EditorGUIUtility.singleLineHeight, GUILayout.Width(14f));

                if (EditorGUI.Foldout(arrow, isOpen, new GUIContent("", "All the colours of this palette, to change them. The table stays as it is."), true) != isOpen)
                    action = () =>
                    {
                        openPalette = isOpen ? null : key;

                        // Closing the picked one leaves none picked, as a click on its name does.
                        if (isOpen && isPicked)
                            click();
                    };

                GUI.color = dimmed;

                if (renaming == key)
                    DrawNewName(key, rename);
                else if (GUILayout.Button(name, isPicked ? EditorStyles.boldLabel : EditorStyles.label, GUILayout.MinWidth(40f)))
                    action = click;

                if (!isOpen)
                {
                    var strip = GUILayoutUtility.GetRect(StripWidth, EditorGUIUtility.singleLineHeight, GUILayout.Width(StripWidth));

                    if (Event.current.type == EventType.Repaint)
                        DrawStrip(strip, Sample(colours), 4f);

                    if (GUI.Button(strip, new GUIContent("", name.tooltip), GUIStyle.none))
                        action = click;
                }

                GUI.color = colour;
                menuStyle ??= new GUIStyle(GUI.skin.GetStyle("PaneOptions")) { imagePosition = ImagePosition.ImageOnly };

                if (GUILayout.Button(new GUIContent("", "Rename, duplicate, save or export this palette."), menuStyle, GUILayout.Width(16f)))
                    menu();

                if (GUILayout.Button(remove, EditorStyles.miniButton, GUILayout.Width(22f)))
                    action = onRemove;
            }

            GUILayout.Space(2f);

            if (!isOpen)
                return;

            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(34f);

                using (new EditorGUILayout.VerticalScope())
                    drawOpen();
            }

            GUILayout.Space(4f);
        }

        // The few colours that tell a palette from the others, from dark to light: the strongest one, and then always the
        // one that looks the least like the ones taken.
        internal static List<Color32> Sample (List<Color32> colours)
        {
            var step = Mathf.Max(1, colours.Count / 64);
            var left = colours.Where((_, i) => i % step == 0).Select(colour => (colour, lab: PaletteMath.Lab(colour))).ToList();
            var taken = new List<(Color32 colour, Vector3 lab)>();

            while (left.Count > 0 && taken.Count < StripColours)
            {
                var next = left.OrderByDescending(each => taken.Count == 0 ? new Vector2(each.lab.y, each.lab.z).magnitude : taken.Min(other => (other.lab - each.lab).magnitude)).First();

                taken.Add(next);
                left.RemoveAll(each => PaletteMath.Key(each.colour) == PaletteMath.Key(next.colour));
            }

            return taken.OrderBy(each => each.lab.x).Select(each => each.colour).ToList();
        }

        // In place of the name. Enter, or a click anywhere else, sets it, and Esc leaves it as it was.
        private void DrawNewName (string key, Action<string> rename)
        {
            const string control = "Recolor.PaletteName";

            var current = Event.current;
            var isKey = current.type == EventType.KeyDown && GUI.GetNameOfFocusedControl() == control;
            var isEnter = isKey && current.keyCode is KeyCode.Return or KeyCode.KeypadEnter;
            var isEsc = isKey && current.keyCode == KeyCode.Escape;

            // Before the field, which would take it.
            if (isEnter || isEsc)
                current.Use();

            GUI.SetNextControlName(control);
            newName = EditorGUILayout.TextField(newName, GUILayout.MinWidth(40f));

            if (focusName)
            {
                focusName = false;
                EditorGUI.FocusTextInControl(control);
                window.Repaint();
            }

            var hasFocus = GUI.GetNameOfFocusedControl() == control;

            if (isEnter || isEsc || (hadFocus && !hasFocus && current.type == EventType.Repaint))
                Later("Rename palette", () =>
                {
                    if (renaming != key)
                        return;

                    renaming = null;
                    GUIUtility.keyboardControl = 0;

                    if (!isEsc)
                        rename(newName.Trim());
                });

            hadFocus |= hasFocus;
        }

        private void StartRename (string key, string name)
        {
            renaming = key;
            newName = name;
            focusName = true;
            hadFocus = false;
        }

        // Two in the list with one name would be hard to tell apart.
        private bool CanRename (string name, string to)
        {
            if (to.Length == 0 || to == name)
                return false;

            if (string.Equals(name, to, StringComparison.OrdinalIgnoreCase) || FreeName(to) == to)
                return true;

            window.ShowNotification(new GUIContent($"There is a palette named {to} already"));

            return false;
        }

        private static string KeyOf (RecolorPalettes.Palette palette) => $"Saved {palette.name}";

        private void DrawImport (int index, ref Action action)
        {
            var import = imports[index];
            var isPicked = ShowsOnlyTable && IsInTable(import);
            Action pressed = null;

            DrawRow(index, import.id, isPicked, IsOn(import), true, new GUIContent(import.name, $"{import.colours.Count} colours{(import.IsChanged ? ", changed here" : "")}. {PickHint(isPicked)}"), import.Shown,
                () => Toggle(import), () => Pick(import), name => Rename(import, name), () => ShowMenu(import), new GUIContent("X", "Takes this palette out. The colours in the table stay."), () => Remove(import), DrawOpen, ref action);

            if (pressed != null)
                action = pressed;

            void DrawOpen ()
            {
                if (MatchBy.Draw(ModeOf(import), true) is { } mode)
                    pressed = () => Match(import, mode);

                DrawColours(index, import.Shown, (i, to) => Recolour(import, i, to), colour => FindIn(import, colour), () => AddColour(import), i => RemoveColour(import, i), AddHint(import), ref pressed);

                var hex = ColorUtility.ToHtmlStringRGB(selected);
                var takesShades = hasSelected && !exact && groups.Any(group => IsSelected(group.main) && group.shades.Count > 0);

                EditorGUILayout.LabelField(hasSelected
                    ? $"Click a colour to use it for {hex}{(takesShades ? " and its shades" : "")}. Shift+click changes it in {import.name}, and right-click takes it out."
                    : "Click a colour to change it, or right-click to take it out. Ctrl+click finds it in the table.", EditorStyles.wordWrappedMiniLabel);
            }
        }

        // One stored from the table.
        private void DrawMade (RecolorPalettes.Palette palette, int index, ref Action action)
        {
            var store = RecolorPalettes.instance;
            Action pressed = null;
            var inImage = palette.swaps.Count(swap => window.IndexOf(swap.from) >= 0);
            var isPicked = ShowsOnlyTable && IsInTable(palette);
            var hasColours = palette.swaps.Count > 0;

            var tooltip = !hasColours ? "Only groups and settings, with no new colours."
                : inImage == palette.swaps.Count ? $"{inImage} new colours, stored from the table."
                : IsSameDrawing(palette) ? $"{palette.swaps.Count} new colours, stored from the table. The image changed colour since, and it follows."
                : $"{inImage} of its {palette.swaps.Count} new colours are in this image, which changed since.";

            var colours = palette.swaps.Select(swap => swap.to).ToList();

            DrawRow(index, KeyOf(palette), isPicked, hasColours && !palette.off, hasColours, new GUIContent(palette.name, $"{tooltip} {PickHint(isPicked)}"), colours,
                () => Toggle(palette), () => Pick(palette), name => Rename(palette, name), () => ShowMenu(palette), new GUIContent("X", "Delete this palette."), Delete, DrawOpen, ref action);

            if (pressed != null)
                action = pressed;

            void DrawOpen () => DrawColours(index, colours, (i, to) => Recolour(palette, i, to), null, () => AddColour(palette), i => RemoveColour(palette, i), PlaceHint, ref pressed);

            void Delete ()
            {
                if (!EditorUtility.DisplayDialog("Recolor", $"Delete the palette '{palette.name}'?", "Delete", "Cancel"))
                    return;

                Undo.RecordObject(store, "Delete palette");

                if (IsInTable(palette))
                    tableOf = "";

                store.palettes.Remove(palette);
                store.Save();
                window.dirty = true;
                Keep();
            }
        }

        internal void Toggle (RecolorPalettes.Imported import)
        {
            var use = ChangeUse(import);

            use.on = !use.on;
            window.dirty = true;
            Keep();
        }

        internal void Toggle (RecolorPalettes.Palette palette)
        {
            var store = RecolorPalettes.instance;

            Undo.RecordObject(store, palette.off ? "Turn palette on" : "Turn palette off");
            palette.off = !palette.off;
            store.Save();
            window.dirty = true;
        }

        private void Import ()
        {
            if (PaletteFile.Import(out var path, out var name, out var colours))
                TakeFile(path, name, colours);
        }

        // A file with the name of a palette in the list is often the same one, changed in another tool.
        private void TakeFile (string path, string name, List<Color32> colours)
        {
            var known = imports.FirstOrDefault(import => string.Equals(import.name, name, StringComparison.OrdinalIgnoreCase));

            if (known != null && !SameKeys(known.colours, colours))
                switch (EditorUtility.DisplayDialogComplex("Recolor", $"'{known.name}' is in the list already, with other colours. Update it with the ones of this file?", "Update", "Cancel", "Keep both"))
                {
                    case 0:
                        ChangeUse(known).on = true;
                        Update(known, colours);
                        SetFile(known, path);

                        return;

                    case 1:
                        return;
                }

            AddImport(name, colours);
            SetFile(PickedImport, path);
        }

        private static bool SameKeys (List<Color32> some, List<Color32> others) => some.Select(PaletteMath.Key).SequenceEqual(others.Select(PaletteMath.Key));

        // Shows the palette at once, in the sheet with the others. The table takes it too, unless
        // that would lose colours that are nowhere else.
        internal void AddImport (string name, List<Color32> colours)
        {
            ReadColours();

            if (Use(name, colours) && LooksIndexed(colours))
                SetIndexed(PickedImport, IndexedColours());

            ShowAdded();
        }

        private void ShowAdded ()
        {
            openPalette = PickedImport.id;

            if (IsTableKept())
                Match(PickedImport, ModeOf(PickedImport));

            ShowSheet(true);
        }

        // The colours of the image as the table has them now, new ones included, as a palette to go on changing.
        internal void New ()
        {
            ReadColours();

            if (groups.Count == 0)
                return;

            var number = 1;

            while (imports.Any(import => string.Equals(import.name, $"Palette {number}", StringComparison.OrdinalIgnoreCase)))
                number++;

            var now = Table((_, colour) => colour).ToDictionary(swap => PaletteMath.Key(swap.from), swap => swap.to);

            AddIndexed($"Palette {number}", IndexedColours(), IndexedColours().Select(colour => now[PaletteMath.Key(colour)]).ToList());
        }

        // The same colours as it has now, matched the same way.
        internal void Duplicate (RecolorPalettes.Imported import)
        {
            ReadColours();

            var mode = ModeOf(import);

            if (mode == MatchMode.Index)
            {
                AddIndexed(import.name, IndexOf(import), import.Shown);

                return;
            }

            Undo.RecordObject(window, "Duplicate palette");
            Use(import.name, new List<Color32>(import.Shown), true);
            PickedImport.mode = ChangeUse(PickedImport).mode = mode;
            ShowAdded();
        }

        private void AddIndexed (string name, List<Color32> from, List<Color32> colours)
        {
            Undo.RecordObject(window, "New palette");
            Use(name, new List<Color32>(colours), true);
            SetIndexed(PickedImport, from);
            ShowAdded();
        }

        // See PaletteMath.InOrder: another image with the same colours, or the same image later, has them in the same places.
        // The blends on smooth edges have none. With more colours than an indexed image has, only
        // the main ones do, or the most used without Recolor Pro.
        private List<Color32> IndexedColours ()
        {
            ReadColours();

            if (indexed != null && indexedFrom == readFrom)
                return indexed;

            indexedFrom = readFrom;
            mainOf = null;

            var own = groups.SelectMany(group => group.All).Where(colour => !Mixes().Has(colour)).ToList();

            if (own.Count > MaxIndexed)
            {
                var used = own.Select(colour => (colour, pixels: pixelsOf[PaletteMath.Key(colour)])).OrderByDescending(each => each.pixels).ThenBy(each => PaletteMath.Key(each.colour)).ToList();

                if (NoShades)
                    own = used.Take(MaxIndexed).Select(each => each.colour).ToList();
                else
                {
                    var made = PaletteShades.Pro.Make(used, PaletteGroups.DefaultSimilarity, PaletteGroups.DefaultOutline, PaletteGroups.DefaultGreys);

                    mainOf = made.SelectMany(group => group.All.Select(colour => (colour, group.main))).ToDictionary(each => PaletteMath.Key(each.colour), each => each.main);
                    own = made.Select(group => group.main).Take(MaxIndexed).ToList();
                }
            }

            indexed = PaletteMath.InOrder(own);

            return indexed;
        }

        // By index, with too many colours for one place each: the main one this colour follows.
        private bool Follows (Color32 colour, out Color32 main)
        {
            _ = IndexedColours();
            main = default;

            return mainOf != null && mainOf.TryGetValue(PaletteMath.Key(colour), out main);
        }

        // What an indexed palette takes the place of: the colours it was made for, or the ones of this image when it has
        // none of those.
        private List<Color32> IndexOf (RecolorPalettes.Imported import)
            => import.from.Any(colour => pixelsOf.ContainsKey(PaletteMath.Key(colour))) ? import.from : IndexedColours();

        private bool LooksIndexed (List<Color32> colours) => PaletteMath.LooksIndexed(IndexedColours(), colours);

        // Where the file of a palette is, on this computer.
        private static string FileOf (RecolorPalettes.Imported import) => EditorUserSettings.GetConfigValue(FileKey(import)) ?? "";

        private static void SetFile (RecolorPalettes.Imported import, string path) => EditorUserSettings.SetConfigValue(FileKey(import), path);

        private static string FileKey (RecolorPalettes.Imported import) => $"Nefisto.Recolor.Palette.{import.id}";

        private void ShowMenu (RecolorPalettes.Imported import)
        {
            var menu = new GenericMenu();
            var file = FileOf(import);

            AddCommon(menu, import.id, import.name, CanSaveIn(import), () => SaveTable(import), () => Duplicate(import),
                format => PaletteFile.Export(import.name, import.Shown, format, file, path => SetFile(import, path)));
            Add(menu, file.Length > 0 ? $"Reload {Path.GetFileName(file)}" : "Reload file", file.Length > 0, "Reload palette", () => Reload(import));
            menu.AddSeparator("");
            Add(menu, "Back to its first colours", import.IsChanged, "Back to its first colours", () => ResetColours(import));
            menu.ShowAsContext();
        }

        private void ShowMenu (RecolorPalettes.Palette palette)
        {
            var menu = new GenericMenu();

            AddCommon(menu, KeyOf(palette), palette.name, CanSaveIn(palette), () => SaveTable(palette), () => Duplicate(palette), format => PaletteFile.Export(palette.name, ColoursOf(palette), format, "", null));
            menu.ShowAsContext();
        }

        private void Add (GenericMenu menu, string name, bool isOn, string undo, Action change)
        {
            if (isOn)
                menu.AddItem(new GUIContent(name), false, () => Later(undo, change));
            else
                menu.AddDisabledItem(new GUIContent(name));
        }

        // What every palette of the list can do.
        private void AddCommon (GenericMenu menu, string key, string name, bool canSave, Action save, Action duplicate, Action<PaletteFile.Format> export)
        {
            Add(menu, "Rename", true, "Rename palette", () => StartRename(key, name));
            Add(menu, "Duplicate", true, "Duplicate palette", duplicate);
            Add(menu, "Save the table here", canSave, "Save palette", save);
            menu.AddSeparator("");
            PaletteFile.AddFormats((label, format) => Add(menu, label, true, "Export palette", () => export(format)));
        }

        private void Reload (RecolorPalettes.Imported import)
        {
            if (PaletteFile.TryRead(FileOf(import), out _, out var colours, out var problem))
                Update(import, colours);
            else
                EditorUtility.DisplayDialog("Recolor", problem, "OK");
        }

        // The colours of the image with a saved palette, each in the place Index has for it, so its file can be imported
        // back.
        private List<Color32> ColoursOf (RecolorPalettes.Palette palette)
        {
            ReadColours();

            var news = SwapsWith(palette).ToDictionary(swap => PaletteMath.Key(swap.from), swap => swap.to);

            return IndexedColours().Select(colour => news.TryGetValue(PaletteMath.Key(colour), out var to) ? to : colour).ToList();
        }

        // The colours of its file, changed since. How it's matched stays.
        internal void Update (RecolorPalettes.Imported import, List<Color32> colours)
        {
            Change(import, () => import.Update(colours));

            WarnOfIndex(import);
        }

        private void WarnOfIndex (RecolorPalettes.Imported import)
        {
            var count = IndexOf(import).Count;

            if (ModeOf(import) == MatchMode.Index && import.colours.Count < count)
                window.ShowNotification(new GUIContent($"{import.name} has {import.colours.Count} colours for {count}. The last ones stay as they are."));
        }

        internal void Rename (RecolorPalettes.Imported import, string name)
        {
            if (!CanRename(import.name, name))
                return;

            if (tableFrom == import.name)
                tableFrom = name;

            import.name = name;
            window.dirty = true;
            Keep();
        }

        internal void Rename (RecolorPalettes.Palette palette, string name)
        {
            if (!CanRename(palette.name, name))
                return;

            var store = RecolorPalettes.instance;

            Undo.RecordObject(store, "Rename palette");

            if (IsInTable(palette))
                tableOf = name;

            var isOpen = openPalette == KeyOf(palette);

            palette.name = name;

            if (isOpen)
                openPalette = KeyOf(palette);

            store.Save();
            window.dirty = true;
            Keep();
        }

        // Beside the one it's from. The table takes it, unless that would lose colours that are nowhere else.
        internal void Duplicate (RecolorPalettes.Palette palette)
        {
            var store = RecolorPalettes.instance;
            var copy = JsonUtility.FromJson<RecolorPalettes.Palette>(JsonUtility.ToJson(palette));

            Undo.RecordObject(store, "Duplicate palette");
            copy.name = FreeName(palette.name);
            store.palettes.Insert(store.palettes.IndexOf(palette) + 1, copy);
            store.Save();

            if (IsTableKept())
                Load(copy);

            ShowSheet(true);
        }

        private bool IsInTable (RecolorPalettes.Imported import) => tableOf.Length == 0 && import.name == tableFrom;

        private bool IsInTable (RecolorPalettes.Palette palette) => tableOf.Length > 0 && palette.name == tableOf && palette.imageGuid == ImageGuid();

        // The preview shows the table alone, so the palette in it is the picked one. While it shows all of them none is, but
        // the table keeps its colours.
        private bool ShowsOnlyTable => InUse && !ShowsSheet();

        private static string PickHint (bool isPicked) => isPicked ? "Click to see all the palettes again, with none picked." : "Click to see only this palette, and change its colours in the table.";

        // A click on a palette shows only that one, in the table and in the preview. A click on the picked one leaves none
        // picked, and goes back to all of them.
        internal void Pick (RecolorPalettes.Imported import)
        {
            pickedImport = imports.IndexOf(import);
            Pick(IsInTable(import), import.name, () => Match(import, ModeOf(import)));
        }

        internal void Pick (RecolorPalettes.Palette palette) => Pick(IsInTable(palette), palette.name, () => Load(palette));

        private void Pick (bool isInTable, string name, Action load)
        {
            if (isInTable && ShowsOnlyTable)
            {
                ShowSheet(true);

                // With none of them on, or too many for a sheet, there's no preview of all.
                if (!ShowsSheet())
                    Hide();
            }
            else
                BringIn(isInTable, name, load);
        }

        // The palette into the table, unless it's there, and only the table in the preview. False when colours
        // that are nowhere else were kept instead.
        private bool BringIn (bool isInTable, string name, Action load)
        {
            if (!isInTable)
            {
                if (!IsTableKept() && !EditorUtility.DisplayDialog("Recolor", $"The table has colours you changed and didn't store. Replace them with '{name}'?", "Replace", "Cancel"))
                    return false;

                load();
            }

            Show();

            return true;
        }

        private void FindIn (RecolorPalettes.Imported import, Color32 colour)
        {
            pickedImport = imports.IndexOf(import);

            if (BringIn(IsInTable(import), import.name, () => Match(import, ModeOf(import))))
                Find(colour);
        }

        // A colour of the palette itself, kept with it. The image is matched as before, so only what has that colour
        // changes. The preview stays on what it shows when the palette is there.
        internal void Recolour (RecolorPalettes.Imported import, int index, Color32 to)
        {
            ReadColours();

            pickedImport = imports.IndexOf(import);
            Change(import, () => import.Change(index, to));

            var isUsed = ModeOf(import) == MatchMode.Index
                ? index < IndexOf(import).Count && pixelsOf.ContainsKey(PaletteMath.Key(IndexOf(import)[index]))
                : Matched(import).Any(swap => PaletteMath.Key(swap.to) == PaletteMath.Key(to));

            if (!isUsed)
                window.ShowNotification(new GUIContent($"This image doesn't use that colour of {import.name}"));
        }

        // By index, one for a colour of the image that has no place in the palette, which starts as it is there. Matched in
        // another way, any colour can go in.
        internal void AddColour (RecolorPalettes.Imported import)
        {
            ReadColours();

            if (ModeOf(import) != MatchMode.Index)
            {
                Color32 to = window.toColor;

                to.a = 255;

                // What each one takes the place of stays in line with the colours.
                Change(import, () => import.Add(to, null));

                return;
            }

            if (import.from.Count == 0)
                import.from = new List<Color32>(IndexedColours());

            // A file can have fewer colours than the image: the next one has its place already.
            if (import.from.Count > import.colours.Count)
                Change(import, () => import.Add(import.from[import.colours.Count], null));
            else if (Missing(import.from, colour => colour, import.name) is { } place)
                Change(import, () => import.Add(place, place));
        }

        internal void RemoveColour (RecolorPalettes.Imported import, int index)
        {
            ReadColours();

            if (import.colours.Count < 2)
                return;

            if (ModeOf(import) == MatchMode.Index && import.from.Count == 0)
                import.from = new List<Color32>(IndexedColours());

            Change(import, () => import.Remove(index));
        }

        // The colour of the image to add to a palette that has these: the one selected in the table, or the first it
        // doesn't have. Null when it has them all.
        private Color32? Missing (IEnumerable<Color32> has, Func<Color32, Color32> stored, string name)
        {
            var taken = new HashSet<int>(has.Select(PaletteMath.Key));
            var free = (hasSelected ? IndexedColours().Prepend(selected) : IndexedColours()).Select(stored).Where(colour => !taken.Contains(PaletteMath.Key(colour))).ToList();

            if (free.Count > 0)
                return free[0];

            window.ShowNotification(new GUIContent($"{name} has every colour of the image"));

            return null;
        }

        // Changes the colours of a palette. When it's in the table, the table takes the ones that changed: any other
        // one set by hand there stays.
        private void Change (RecolorPalettes.Imported import, Action change)
        {
            ReadColours();

            var isInTable = IsInTable(import);
            var before = Matched(import);
            var isUnchanged = isInTable && Changes(Swaps()).SetEquals(Changes(before));

            change();

            var after = Matched(import);

            if (isUnchanged)
                Retake(after);
            else if (isInTable)
            {
                var changed = after.Where((swap, i) => PaletteMath.Key(swap.to) != PaletteMath.Key(before[i].to)).ToDictionary(swap => PaletteMath.Key(swap.from), swap => swap.to);

                Retake(Table((colour, now) => changed.TryGetValue(PaletteMath.Key(colour), out var to) ? to : now));
            }

            ShowRecoloured(isInTable, !IsOn(import));
        }

        internal void Recolour (RecolorPalettes.Palette palette, int index, Color32 to)
        {
            var from = palette.swaps[index].from;

            Change(palette, from, to, () => palette.swaps[index] = new RecolorPalettes.Swap { from = from, to = to });
        }

        internal void AddColour (RecolorPalettes.Palette palette)
        {
            ReadColours();

            // As it was when the palette was stored, when the image was recoloured since.
            var before = ColoursNow(palette)?.GroupBy(each => PaletteMath.Key(each.Value)).ToDictionary(same => same.Key, same => same.First().Key);

            Color32 Stored (Color32 colour) => before != null && before.TryGetValue(PaletteMath.Key(colour), out var key)
                ? palette.groups.SelectMany(group => group.All).First(each => PaletteMath.Key(each) == key) : colour;

            if (Missing(palette.swaps.Select(swap => swap.from), Stored, palette.name) is { } from)
                Change(palette, from, from, () => palette.swaps.Add(new RecolorPalettes.Swap { from = from, to = from }));
        }

        // The colour of the image goes back to its own.
        internal void RemoveColour (RecolorPalettes.Palette palette, int index)
        {
            var from = palette.swaps[index].from;

            if (palette.swaps.Count > 1)
                Change(palette, from, from, () => palette.swaps.RemoveAt(index));
        }

        // Changes what one of its colours goes to.
        private void Change (RecolorPalettes.Palette palette, Color32 from, Color32 to, Action change)
        {
            ReadColours();

            var isInTable = IsInTable(palette) && Swaps().Count > 0;
            var isUnchanged = isInTable && Changes(Swaps()).SetEquals(Changes(SwapsWith(palette)));

            // What that colour is in the image now, when it was recoloured since.
            var here = ColoursNow(palette) is { } coloursNow && coloursNow.TryGetValue(PaletteMath.Key(from), out var other) ? other : from;
            var becomes = PaletteMath.Key(from) == PaletteMath.Key(to) ? here : to;

            Undo.RecordObject(RecolorPalettes.instance, "Change palette colour");
            change();

            // Every colour is set to the one it has, so the shades of a main one don't move with it.
            var listed = new HashSet<int>(palette.swaps.Select(swap => PaletteMath.Key(swap.from)));

            palette.pins = palette.swaps.Select(swap => new PalettePin { from = swap.from, to = swap.to, kind = PinKind.Exact })
                .Concat(palette.groups.SelectMany(group => group.All).Where(colour => !listed.Contains(PaletteMath.Key(colour))).Select(colour => new PalettePin { from = colour, to = colour, kind = PinKind.Exact })).ToList();

            storeChanged = true;

            if (isInTable)
                Retake(isUnchanged ? SwapsWith(palette) : Table((colour, now) => PaletteMath.Key(colour) == PaletteMath.Key(here) ? becomes : now));

            ShowRecoloured(isInTable, palette.off);
        }

        internal void ResetColours (RecolorPalettes.Imported import) => Change(import, import.Reset);

        // Every colour of the image with its new one, by the one it is and the one it has in the table.
        private List<RecolorPalettes.Swap> Table (Func<Color32, Color32, Color32> change)
        {
            var news = new Dictionary<int, Color32>();

            foreach (var swap in Swaps())
                news[PaletteMath.Key(swap.from)] = swap.to;

            return groups.SelectMany(group => group.All).Select(colour => new RecolorPalettes.Swap
                { from = colour, to = change(colour, news.TryGetValue(PaletteMath.Key(colour), out var now) ? now : colour) }).ToList();
        }

        // New colours for the table, with the preview on what it was.
        private void Retake (List<RecolorPalettes.Swap> list)
        {
            var was = (inResult, sheetInResult, pickedInPreview);

            Take(list);
            Changed();
            (inResult, sheetInResult, pickedInPreview) = was;
        }

        private void ShowRecoloured (bool isInTable, bool isOff)
        {
            window.dirty = true;
            Keep();

            if (ShowsSheet() && !isOff)
                return;

            if (isInTable)
                Show();
            else if (!isOff)
                ShowSheet(true);
        }

        // Selects the row of the table with this new colour, a main one first.
        private void Find (Color32 colour)
        {
            var key = PaletteMath.Key(colour);
            var news = new Dictionary<int, int>();

            foreach (var swap in Swaps())
                news[PaletteMath.Key(swap.from)] = PaletteMath.Key(swap.to);

            bool Has (Color32 from) => (news.TryGetValue(PaletteMath.Key(from), out var now) ? now : PaletteMath.Key(from)) == key;

            var group = groups.FirstOrDefault(each => Has(each.main)) ?? groups.FirstOrDefault(each => each.shades.Any(Has));

            if (group == null)
            {
                window.ShowNotification(new GUIContent($"{ColorUtility.ToHtmlStringRGB(colour)} isn't used in this image"));

                return;
            }

            selected = group.All.First(Has);
            hasSelected = true;
            scrollToSelected = true;
            group.open |= PaletteMath.Key(selected) != PaletteMath.Key(group.main);
        }

        // Adds the palette and picks it. The same one imported again is picked, and another with the same name
        // takes a number. True when it's a new one.
        internal bool Use (string name, List<Color32> colours, bool always = false)
        {
            ReadImports();

            bool IsNamed (RecolorPalettes.Imported import, string other) => string.Equals(import.name, other, StringComparison.OrdinalIgnoreCase);

            var same = always ? -1 : imports.FindIndex(import => IsNamed(import, name) && SameKeys(import.colours, colours));
            var isNew = same < 0;

            if (isNew)
            {
                var free = name;

                for (var i = 2; imports.Any(import => IsNamed(import, free)); i++)
                    free = $"{name} {i}";

                imports.Add(new RecolorPalettes.Imported { name = free, id = GUID.Generate().ToString(), colours = colours });
                same = imports.Count - 1;
            }

            pickedImport = same;
            ChangeUse(imports[same]).on = true;
            window.dirty = true;
            Keep();

            return isNew;
        }

        internal void Remove (RecolorPalettes.Imported import)
        {
            var index = imports.IndexOf(import);

            if (index < 0)
                return;

            imports.RemoveAt(index);
            output.uses.RemoveAll(use => use.id == import.id);

            if (tableFrom == import.name)
                tableFrom = "";

            if (pickedImport > index || pickedImport == imports.Count)
                pickedImport--;

            window.dirty = true;
            Keep();
        }

        // The palettes imported before, when the window is new.
        private void ReadImports ()
        {
            if (importsRead)
                return;

            importsRead = true;
            imports = RecolorPalettes.instance.imports.Select(import => import.Copy()).ToList();
            pickedImport = imports.Count - 1;

            foreach (var import in imports.Where(import => string.IsNullOrEmpty(import.id)))
                import.id = GUID.Generate().ToString();
        }

        // Every colour of the image, shades too, takes one of the imported palette. The sheet stays in the result
        // when the palette is one of its versions.
        internal void Match (RecolorPalettes.Imported import, MatchMode mode)
        {
            ReadColours();

            if (groups.Count == 0 || import == null || import.colours.Count == 0)
                return;

            var staysOnSheet = ShowsSheet() && IsOn(import);

            ChangeUse(import).mode = mode;

            if (mode == MatchMode.Index && import.from.Count == 0)
                import.from = new List<Color32>(IndexedColours());

            pickedImport = imports.IndexOf(import);

            tableOf = "";
            tableFrom = import.name;
            Take(Matched(import));
            Changed();
            Show();

            if (staysOnSheet)
                ShowSheet(true);

            WarnOfIndex(import);
        }

        private List<RecolorPalettes.Swap> Matched (RecolorPalettes.Imported import)
        {
            var shown = import.Shown;
            var to = Places(import).ToDictionary(each => PaletteMath.Key(each.colour), each => each.place < 0 ? each.colour : shown[each.place]);

            // A shade takes the change of its main colour.
            Color32 Shade (Color32 colour) => to.TryGetValue(PaletteMath.Key(colour), out var own) ? own
                : Follows(colour, out var main) && to.TryGetValue(PaletteMath.Key(main), out var mainTo) ? PaletteShades.Pro.Follow(colour, main, mainTo) : colour;

            // Beside a Keep colour, they blend with it as it stays.
            Color32 Side (Color32 colour) => window.IsKept(colour) ? colour : Shade(colour);

            return groups.SelectMany(group => group.All).Select(colour => new RecolorPalettes.Swap
                { from = colour, to = !to.ContainsKey(PaletteMath.Key(colour)) && Mixes().Has(colour) ? Mixes().After(colour, Side) : Shade(colour) }).ToList();
        }

        // The blends on the smooth edges of the image.
        private PaletteMixes Mixes ()
        {
            if (mixes == null || mixesFrom != readFrom)
                (mixes, mixesFrom) = (PaletteMixes.Of(window), readFrom);

            return mixes;
        }

        // Every colour of the image, and the place in the palette of the one it takes: -1 for one that stays. Without the
        // blends on smooth edges and the shades that follow a main colour: see Matched.
        private List<(Color32 colour, int place)> Places (RecolorPalettes.Imported import)
        {
            var colours = groups.SelectMany(group => group.All).ToList();
            var mode = ModeOf(import);
            var places = new Dictionary<int, int>();

            if (mode == MatchMode.Index)
            {
                var index = IndexOf(import);

                for (var i = 0; i < index.Count && i < import.colours.Count; i++)
                    places[PaletteMath.Key(index[i])] = i;

                return colours.Where(colour => places.ContainsKey(PaletteMath.Key(colour)) || !(Mixes().Has(colour) || (Follows(colour, out var main) && PaletteMath.Key(main) != PaletteMath.Key(colour))))
                    .Select(colour => (colour, places.TryGetValue(PaletteMath.Key(colour), out var place) ? place : -1)).ToList();
            }

            colours.RemoveAll(Mixes().Has);

            // A repeated one would take the place of two.
            var each = import.colours.GroupBy(PaletteMath.Key).Select(same => same.First()).ToList();
            var matched = mode == MatchMode.Brightness ? PaletteMath.ByBrightness(colours, each) : PaletteMath.Nearest(colours, each);

            for (var i = import.colours.Count - 1; i >= 0; i--)
                places[PaletteMath.Key(import.colours[i])] = i;

            return colours.Select((colour, i) => (colour, places[PaletteMath.Key(matched[i])])).ToList();
        }

        // With Keep colours, the blends beside them change with what is kept, and the palette is still the same one.
        private HashSet<(int, int)> Changes (IEnumerable<RecolorPalettes.Swap> list)
            => new(list.Where(swap => window.keptColours.Count == 0 || !Mixes().Has(swap.from)).Select(swap => (from: PaletteMath.Key(swap.from), to: PaletteMath.Key(swap.to))).Where(swap => swap.from != swap.to));

        // Nothing would be lost with the table: it has no new colours, or the ones of an imported or a saved palette.
        internal bool IsTableKept ()
        {
            var now = Changes(Swaps());

            return now.Count == 0 || imports.Any(import => now.SetEquals(Changes(Matched(import)))) || SavedHere().Any(palette => now.SetEquals(Changes(SwapsWith(palette))));
        }

        // Saves the image once with each palette that is on: a file each, or all in one sheet.
        private void DrawOutput (List<ImageSet.Item> items, ref Action action)
        {
            EditorGUILayout.Space(8f);

            var problem = ImageSet.NamesProblem(items.Select(item => item.name), "palette");

            if (problem != null)
                EditorGUILayout.HelpBox(problem, MessageType.Warning);

            EditorGUI.BeginChangeCheck();

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(problem != null || items.Count == 0))
                    if (GUILayout.Button(new GUIContent(items.Count == 1 ? "Generate 1 image" : $"Generate {items.Count} images",
                            "Saves the image once with each palette that is on, named after the palette.")))
                        action = () => ImageSet.SaveEach(window, items, ImageSet.FolderOr(output.folder, AssetDatabase.GetAssetPath(window.source)), "palettes");

                showImageOptions = RecolorShared.OptionsToggle(showImageOptions, "The images' settings.");
            }

            if (showImageOptions)
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    output.imageName = EditorGUILayout.Toggle(new GUIContent("Image name first",
                        "On, the file has the image's name and the palette's, as hero_red.png. Off, only the palette's, as red.png. A palette whose name starts with the image's doesn't repeat it."), output.imageName);

                    EditorGUILayout.LabelField(" ", string.Join(", ", items.Take(2).Select(item => $"{item.name}.png")) + (items.Count > 2 ? "..." : ""), EditorStyles.miniLabel);
                    output.folder = ImageSet.DrawFolder(window, output.folder, "Where the images are saved.", "Palettes folder");
                }

            var sheetProblem = problem ?? output.sheet.Problem(window, RecolorPalettes.Output.SheetEnding, items.Count);

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(sheetProblem != null || items.Count == 0))
                    if (GUILayout.Button(new GUIContent("Generate sheet",
                            "Saves the image with every palette that is on in one sprite sheet, sliced into one sprite per palette, or into the image's sprites on each palette.")))
                        action = () => ImageSet.SaveSheet(window, items, output.sheet, RecolorPalettes.Output.SheetEnding, "palettes");

                showSheetOptions = RecolorShared.OptionsToggle(showSheetOptions, "The sheet's settings.");
            }

            if (problem == null && sheetProblem != null)
                EditorGUILayout.HelpBox(sheetProblem, MessageType.Info);

            if (showSheetOptions)
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    output.sheet.Draw(window, RecolorPalettes.Output.SheetEnding, "palette", items.Count);
                }

            if (!EditorGUI.EndChangeCheck())
                return;

            window.dirty = true;
            window.Repaint();
            Keep();
        }

        // The image with each palette that is on, in the order of the list. Two with the same name, one imported and
        // one from the table, are saved as Ocean and Ocean 2.
        internal List<ImageSet.Item> Versions ()
        {
            var image = window.SourceName();
            var items = imports.Where(IsOn).Select(import => new ImageSet.Item { name = FileName(import.name, image), pixels = () => PixelsWith(import) }).ToList();
            var made = Items(SavedHere().Where(palette => !palette.off));

            foreach (var item in made)
            {
                var free = item.name;

                for (var i = 2; free.Length > 0 && items.Any(other => string.Equals(other.name, free, StringComparison.OrdinalIgnoreCase)); i++)
                    free = $"{item.name} {i}";

                items.Add(new ImageSet.Item { name = free, pixels = item.pixels });
            }

            return items;
        }

        internal List<ImageSet.Item> Items (IEnumerable<RecolorPalettes.Palette> made)
        {
            var image = window.SourceName();

            return made.Select(palette => new ImageSet.Item { name = FileName(palette.name, image), pixels = () => PixelsWith(palette) }).ToList();
        }

        // The image's name and the palette's, as hero_red, or the palette's alone. Hero red doesn't become hero_Hero red.
        private string FileName (string name, string image)
        {
            name = RecolorWindow.Clean(name).Trim();

            var hasImage = name.Length > image.Length && name.StartsWith(image, StringComparison.OrdinalIgnoreCase) && !char.IsLetterOrDigit(name[image.Length]);

            return name.Length == 0 || !output.imageName || hasImage ? name : $"{image}_{name.TrimStart('_')}";
        }

        // The saved palettes of the image that change any colour. One can have only groups and settings.
        internal List<RecolorPalettes.Palette> SavedHere ()
        {
            var guid = ImageGuid();

            return RecolorPalettes.instance.palettes.Where(palette => palette.imageGuid == guid && palette.swaps.Count > 0).ToList();
        }

        internal void ShowSheet (bool on)
        {
            sheetInResult = on;
            pickedInPreview = false;
            window.dirty = true;

            if (on)
                TellOthers();
        }

        private void TellOthers ()
        {
            foreach (var addon in window.Addons)
                addon.OnPaletteShown();
        }

        private bool ShowsSheet () => sheetInResult && showPalette && window.original != null && Versions().Count is > 0 and var count && output.sheet.TooLarge(window, count) == null;

        private void MakeSheetPreview ()
        {
            if (!ShowsSheet())
            {
                Release();

                return;
            }

            ReadColours();

            var state = $"{output.sheet.columns} {output.sheet.includeOriginal} {window.keepTolerance} {string.Join(" ", window.keptColours)}\n{string.Join("\n", imports.Where(IsOn).Select(import => $"{ModeOf(import)} {JsonUtility.ToJson(import)}").Concat(SavedHere().Where(palette => !palette.off).Select(JsonUtility.ToJson)))}";

            var region = window.Mask();

            if (sheetPreview != null && sheetPixels == readFrom && sheetState == state && (sheetRegion == region || (sheetRegion != null && region != null && sheetRegion.SequenceEqual(region))))
                return;

            Release();
            sheetPreview = ImageSet.BuildSheet(window, Versions(), output.sheet, null, false);
            sheetPreview.hideFlags = HideFlags.HideAndDontSave;
            sheetPixels = readFrom;
            sheetState = state;
            sheetRegion = region;
        }

        // Under the title of the preview: only the table being edited, or every palette that is on. None of them is
        // pressed while it shows the From and To colours.
        internal override float ResultHeaderHeight => HasPreviewChoice ? EditorGUIUtility.singleLineHeight : 0f;

        internal override float ResultHeaderWidth => 230f;

        private bool HasPreviewChoice => showPalette && window.original != null && (Swaps().Count > 0 || Versions().Count > 0);

        internal override void DrawResultHeader (Rect row)
        {
            var count = Versions().Count;
            var tooLarge = output.sheet.TooLarge(window, count);
            var showsAll = ShowsSheet();
            var showsTable = InUse && !showsAll;
            var left = new Rect(row.x, row.y, Mathf.Min(ResultHeaderWidth, row.width) * 0.5f, row.height);
            var right = new Rect(left.xMax, row.y, left.width, row.height);

            using (new EditorGUI.DisabledScope(Swaps().Count == 0 && tableFrom.Length == 0))
                if (GUI.Toggle(left, showsTable, new GUIContent("Only the table", "The image with the colours of the table, the ones you're editing."), EditorStyles.miniButtonLeft) && !showsTable)
                    Later("Show the table", Show);

            using (new EditorGUI.DisabledScope(count == 0 || tooLarge != null))
                if (GUI.Toggle(right, showsAll, new GUIContent($"All palettes ({count})", tooLarge ?? "The image with each palette that is on in the list, as Generate sheet saves it. Click one to see only that one. Changes in the table are not in it until they're stored."), EditorStyles.miniButtonRight) && !showsAll)
                    Later("Show all palettes", () => ShowSheet(true));
        }

        // Once the window is drawn, as it changes what there is to draw. It needs its own undo entry then.
        private void Later (string undo, Action action) => EditorApplication.delayCall += () =>
        {
            if (window == null || window.original == null)
                return;

            Undo.RecordObject(window, undo);
            action();
            window.Repaint();
        };

        internal override bool DrawResult (Rect area)
        {
            if (sheetPreview == null || !ShowsSheet())
            {
                if (pickedInPreview && InUse && GUI.Button(Fitted(area, window.original), new GUIContent("", "Click to go back to all palettes."), GUIStyle.none))
                    Later("Show all palettes", () => ShowSheet(true));

                return false;
            }

            EditorGUI.DrawTextureTransparent(area, sheetPreview, ScaleMode.ScaleToFit);
            HandleVersions(Fitted(area, sheetPreview));

            return true;
        }

        // Where an image goes in an area, drawn with ScaleToFit.
        private static Rect Fitted (Rect area, Texture2D image)
        {
            var scale = Mathf.Min(area.width / image.width, area.height / image.height);
            var size = new Vector2(image.width, image.height) * scale;

            return new Rect(area.center - size * 0.5f, size);
        }

        // The palette under the mouse in the sheet has its name over it, and a click shows only that one.
        private void HandleVersions (Rect sheet)
        {
            var current = Event.current;

            // In the order of Versions.
            var shown = imports.Where(IsOn).Select(import => (import.name, pick: (Action) (() => Pick(import))))
                .Concat(SavedHere().Where(palette => !palette.off).Select(palette => (palette.name, pick: (Action) (() => Pick(palette))))).ToList();

            output.sheet.Layout(shown.Count, out var across, out var down);

            var block = new Rect();
            var index = -1;

            if (sheet.Contains(current.mousePosition))
            {
                var size = new Vector2(sheet.width / across, sheet.height / down);
                var (x, y) = (Mathf.FloorToInt((current.mousePosition.x - sheet.x) / size.x), Mathf.FloorToInt((current.mousePosition.y - sheet.y) / size.y));

                index = y * across + x - (output.sheet.includeOriginal ? 1 : 0);

                if (index >= 0 && index < shown.Count)
                    block = new Rect(sheet.position + new Vector2(x, y) * size, size);
            }

            // Always there, with no size when the mouse is on none, so the controls after it keep their IDs.
            var clicked = GUI.Button(block, new GUIContent("", block.width > 0f ? "Click to see only this palette." : ""), GUIStyle.none);

            if (current.type == EventType.MouseMove)
                window.Repaint();

            if (block.width <= 0f)
                return;

            if (current.type == EventType.Repaint)
            {
                var name = new GUIContent(shown[index].name);
                var label = new Rect(block.x, block.y, EditorStyles.miniLabel.CalcSize(name).x + 6f, EditorGUIUtility.singleLineHeight);

                RecolorShared.DrawOutline(block);
                EditorGUI.DrawRect(label, new Color(0f, 0f, 0f, 0.7f));
                EditorStyles.whiteMiniLabel.Draw(new Rect(label.x + 3f, label.y, label.width, label.height), name, false, false, false, false);
            }

            if (clicked)
                Later("Show palette", () =>
                {
                    shown[index].pick();
                    pickedInPreview = InUse && !ShowsSheet();
                });
        }

        internal override void Release ()
        {
            if (sheetPreview != null)
                UnityEngine.Object.DestroyImmediate(sheetPreview);

            sheetPreview = null;
        }

        // Colours side by side.
        private static void DrawStrip (Rect rect, List<Color32> strip, float inset)
        {
            if (Event.current.type != EventType.Repaint)
                return;

            for (var i = 0; i < strip.Count; i++)
                EditorGUI.DrawRect(new Rect(rect.x + i * rect.width / strip.Count, rect.y + inset, rect.width / strip.Count, rect.height - inset * 2f),
                    new Color32(strip[i].r, strip[i].g, strip[i].b, 255));
        }

        private string ImageGuid () => AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(window.source));

        // The table as it was stored. On an image with other colours, only the new colours it has and what is
        // locked come back, in groups made with the same settings.
        internal void Load (RecolorPalettes.Palette palette)
        {
            Restore(palette);
            Changed();
            Show();
            tableOf = palette.name;
            tableFrom = "";
        }

        private void Restore (RecolorPalettes.Palette stored)
        {
            ReadColours();

            var palette = Recoloured(stored);

            exact = palette.exact || NoShades;
            similarity = palette.similarity;
            outline = palette.outline;
            greys = palette.greys;
            moves = new List<PaletteMove>(palette.moves);
            leads = new List<Color32>(palette.leads);

            // Stored with Recolor Pro, and without it now: where it took each colour, shades too.
            if (NoShades && !palette.exact)
                Take(palette.swaps);
            // The other way around: the colours are still to be grouped.
            else if (palette.flat && !NoShades)
            {
                groups = new List<PaletteGroup>();
                pins = new List<PalettePin>(palette.pins);
                readFrom = null;
                ReadColours();
            }
            else if (SameColours(palette.groups))
            {
                groups = palette.groups.Select(group => group.Copy()).ToList();
                pins = new List<PalettePin>(palette.pins);

                // The shades of the colours it has now aren't quite the ones it had, so following would take
                // them near the stored colours, not to them.
                if (palette != stored)
                    Settle(new HashSet<int>(pixelsOf.Keys), palette.swaps);
            }
            else
            {
                groups = palette.groups.Select(group => group.Copy()).ToList();
                pins = new List<PalettePin>(palette.pins);
                readFrom = null;
                ReadColours();
            }

            swaps = null;
        }

        // How much of a palette's pixels have to agree on what each of its colours is now.
        private const float SureShare = 0.8f;

        private bool IsSameDrawing (RecolorPalettes.Palette palette) => ColoursNow(palette) != null;

        // What the colours of a palette's image are now, by the pixels they were stored with, for the ones that
        // changed. Null when it's from another drawing, where the pixels say nothing.
        private Dictionary<int, Color32> ColoursNow (RecolorPalettes.Palette palette)
        {
            const int each = RecolorPalettes.PointsPerColour;

            ReadColours();

            if (string.IsNullOrEmpty(palette.drawing) || palette.points.Count != palette.groups.Sum(group => group.shades.Count + 1) * each ||
                palette.width != readWidth || palette.drawing != (drawing ??= RecolorShared.Drawing(readFrom)))
                return null;

            var now = new Dictionary<int, Color32>();
            var (at, asked, agreed) = (0, 0, 0);

            foreach (var colour in palette.groups.SelectMany(group => group.All))
            {
                var votes = palette.points.GetRange(at, each).Distinct().Select(point => readFrom[point]).GroupBy(PaletteMath.Key).OrderByDescending(vote => vote.Count()).ToList();
                var most = votes[0].First();

                at += each;
                asked += votes.Sum(vote => vote.Count());
                agreed += votes[0].Count();

                // As many that still have it as that don't: it stays.
                if (votes.All(vote => vote.Key != PaletteMath.Key(colour) || vote.Count() < votes[0].Count()))
                    now[PaletteMath.Key(colour)] = new Color32(most.r, most.g, most.b, 255);
            }

            // Two images with no clear pixels have the same ones, whatever is drawn. In a recolour, the pixels of
            // one colour go to one colour; in another drawing, to several.
            return agreed >= asked * SureShare ? now : null;
        }

        // The palette with each colour of the image it was stored from as it is now: blue clothes stored to turn
        // green, and red in the file since, are red ones to turn green. The same one when none changed.
        private RecolorPalettes.Palette Recoloured (RecolorPalettes.Palette palette)
        {
            var now = ColoursNow(palette);

            if (now == null || now.Count == 0)
                return palette;

            Color32 Now (Color32 colour) => now.TryGetValue(PaletteMath.Key(colour), out var other) ? other : colour;

            // Two colours can be one now: the first of them, a main one or the most used, says what it does.
            var taken = new HashSet<int>();
            var left = palette.groups.Select(group => (group, colours: group.All.Select(Now).Where(colour => taken.Add(PaletteMath.Key(colour))).ToList())).Where(part => part.colours.Count > 0);

            List<T> Once<T> (IEnumerable<T> list, Func<T, Color32> of)
            {
                var seen = new HashSet<int>();

                return list.Where(item => seen.Add(PaletteMath.Key(of(item)))).ToList();
            }

            return new RecolorPalettes.Palette
            {
                groups = left.Select(part => new PaletteGroup { main = part.colours[0], shades = part.colours.Skip(1).ToList(), open = part.group.open }).ToList(),
                swaps = Once(palette.swaps.Select(swap => new RecolorPalettes.Swap { from = Now(swap.from), to = swap.to }), swap => swap.from),
                // One set to stay as it is stays as it is now.
                pins = Once(palette.pins.Select(pin => new PalettePin { from = Now(pin.from), to = PaletteMath.Key(pin.from) == PaletteMath.Key(pin.to) ? Now(pin.to) : pin.to, kind = pin.kind }), pin => pin.from),
                moves = Once(palette.moves.Select(move => new PaletteMove { colour = Now(move.colour), with = Now(move.with) }), move => move.colour),
                leads = Once(palette.leads.Select(Now), lead => lead),
                exact = palette.exact,
                flat = palette.flat,
                similarity = palette.similarity,
                outline = palette.outline,
                greys = palette.greys
            };
        }

        // For each colour of the groups, in order, a few of the pixels that have it, spread from the first to the last.
        private List<int> Points ()
        {
            const int each = RecolorPalettes.PointsPerColour;
            var order = new Dictionary<int, int>();

            foreach (var colour in groups.SelectMany(group => group.All))
                order[PaletteMath.Key(colour)] = order.Count;

            var total = new int[order.Count];
            var seen = new int[order.Count];
            var found = new int[order.Count * each];

            foreach (var (key, k) in order)
                total[k] = pixelsOf.TryGetValue(key, out var pixels) ? pixels : 0;

            for (var i = 0; i < readFrom.Length; i++)
            {
                if (readFrom[i].a == 0 || !order.TryGetValue(PaletteMath.Key(readFrom[i]), out var k))
                    continue;

                for (var n = 0; n < each; n++)
                    if (seen[k] == (int) ((long) n * (total[k] - 1) / (each - 1)))
                        found[k * each + n] = i;

                seen[k]++;
            }

            return found.ToList();
        }

        private void StoreByName ()
        {
            var store = RecolorPalettes.instance;
            var name = paletteName.Trim();
            var guid = ImageGuid();
            var existing = store.palettes.FirstOrDefault(each => each.imageGuid == guid && string.Equals(each.name, name, StringComparison.OrdinalIgnoreCase));

            if (existing != null && !EditorUtility.DisplayDialog("Recolor", $"Replace the palette '{existing.name}'?", "Replace", "Cancel"))
                return;

            var palette = existing ?? new RecolorPalettes.Palette();

            Undo.RecordObject(store, "Store palette");
            palette.name = name;
            Store(palette);
            window.dirty = true;
            paletteName = "";
            GUI.FocusControl(null);
        }

        // The table into a palette of this image, a new one or one already saved.
        internal void Store (RecolorPalettes.Palette palette)
        {
            var store = RecolorPalettes.instance;

            Undo.RecordObject(store, "Store palette");

            if (!store.palettes.Contains(palette))
                store.palettes.Add(palette);

            Write(palette);
            palette.imageGuid = ImageGuid();
            store.Save();
            tableOf = palette.name;
            Keep();
        }

        private void Write (RecolorPalettes.Palette palette)
        {
            palette.swaps = PaletteGroups.Resolve(groups, pins, !exact);
            palette.groups = groups.Select(group => group.Copy()).ToList();
            palette.pins = new List<PalettePin>(pins);
            palette.moves = new List<PaletteMove>(moves);
            palette.leads = new List<Color32>(leads);
            palette.exact = exact;
            palette.flat = flat;
            palette.similarity = similarity;
            palette.outline = outline;
            palette.greys = greys;

            // From the pixels the table was read from, not the window's: it can be kept just after the image was
            // loaded again, before it's read.
            palette.width = readWidth;
            palette.drawing = readFrom == null ? "" : drawing ??= RecolorShared.Drawing(readFrom);
            palette.points = readFrom == null ? new List<int>() : Points();
        }

        // Undo and redo change the palettes in memory; the file follows.
        internal override void OnUndoRedo ()
        {
            swaps = null;
            Keep();

            if (File.Exists(RecolorPalettes.Path) || RecolorPalettes.instance.palettes.Count > 0)
                RecolorPalettes.instance.Save();
        }

        internal override void LoadDebugState (string json)
        {
            base.LoadDebugState(json);
            OnEnable();
            swaps = null;
            readFrom = null;
            loadedGuid = "";
            fromReport = true;
            saveAt = -1;
        }

        // Reads the colours of the image, and groups them unless they're already the ones in the groups.
        // Clear pixels don't count: their colour never shows.
        private void ReadColours ()
        {
            var w = window;

            w.CachePixels();

            if (pixelsOf != null && readFrom == w.pixelCache)
                return;

            var counts = new int[w.colours.Length];

            for (var i = 0; i < w.pixelCache.Length; i++)
                if (w.pixelCache[i].a > 0)
                    counts[w.colourOf[i]]++;

            var used = Enumerable.Range(0, counts.Length).Where(k => counts[k] > 0).OrderByDescending(k => counts[k]).ToList();

            readFrom = w.pixelCache;
            readWidth = w.original.width;
            drawing = null;
            allColours = used.Count;
            pixelsOf = used.Take(MaxColours).ToDictionary(k => PaletteMath.Key(w.colours[k]), k => counts[k]);
            mostUsed = new HashSet<int>(used.Take(MaxRows).Select(k => PaletteMath.Key(w.colours[k])));

            if (SameColours(groups))
                return;

            // Other colours, such as another step's: new groups, with the new colours set so far. In Exact
            // colours, one the image didn't have stays as it is, like any other nobody changed.
            var held = PaletteGroups.Resolve(groups, pins, !exact);
            var before = groups;

            isTableChanged = null;
            groups = MakeGroups(used.Take(MaxColours).Select(k => (w.colours[k], counts[k])).ToList());

            if (exact || before.Count == 0)
                Take(held);
            else
                Adopt(before, held);

            if (hasSelected && !pixelsOf.ContainsKey(PaletteMath.Key(selected)))
                hasSelected = false;
        }

        private bool SameColours (List<PaletteGroup> others)
            => others != null && others.Sum(group => group.shades.Count + 1) == pixelsOf.Count &&
               others.All(group => group.All.All(colour => pixelsOf.ContainsKey(PaletteMath.Key(colour))));
    }
}
