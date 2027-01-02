using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Nefisto.Recolor
{
    // Several images made from the one in the window, each with a name: its variants, or its saved palettes.
    // Saves them in a file each, or all in one sprite sheet.
    internal static class ImageSet
    {
        internal struct Item
        {
            // The file name, without the extension. In a sheet, its sprites are named after it.
            public string name;

            // The whole image, made only when it's its turn.
            public Func<Color32[]> pixels;
        }

        // What keeps the names from being file names, or null. One is what each image is, such as variant.
        internal static string NamesProblem (IEnumerable<string> names, string one)
        {
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var name in names)
            {
                if (name.Length == 0)
                    return $"Every {one} needs a name. It goes in the file name.";

                if (!taken.Add(name))
                    return $"Two {one}s would both be saved as '{name}.png'. Each one needs its own file name.";
            }

            return null;
        }

        // One image per item, with the image's import settings.
        internal static void SaveEach (RecolorWindow w, IReadOnlyList<Item> items, string folder, string what)
        {
            var sourcePath = AssetDatabase.GetAssetPath(w.source);
            var paths = items.Select(item => $"{folder}/{item.name}.png").ToList();

            if (paths.FirstOrDefault(path => string.Equals(path, sourcePath, StringComparison.OrdinalIgnoreCase)) is { } same)
            {
                EditorUtility.DisplayDialog("Recolor", $"'{Path.GetFileName(same)}' would replace the original image. Use another name.", "OK");

                return;
            }

            var existing = paths.Where(File.Exists).ToList();

            if (existing.Count > 0)
            {
                var list = string.Join("\n", existing.Take(8).Select(Path.GetFileName)) + (existing.Count > 8 ? "\n..." : "");

                if (!EditorUtility.DisplayDialog("Recolor", $"These files already exist and will be replaced:\n\n{list}", "Replace", "Cancel"))
                    return;
            }

            var image = new Texture2D(w.original.width, w.original.height, TextureFormat.RGBA32, false);

            try
            {
                for (var i = 0; i < items.Count; i++)
                {
                    EditorUtility.DisplayProgressBar("Recolor", $"Generating {Path.GetFileName(paths[i])}", (float) i / items.Count);

                    image.SetPixels32(items[i].pixels());
                    File.WriteAllBytes(paths[i], image.EncodeToPNG());
                }

                for (var i = 0; i < paths.Count; i++)
                {
                    EditorUtility.DisplayProgressBar("Recolor", $"Importing {Path.GetFileName(paths[i])}", (float) i / paths.Count);

                    AssetDatabase.ImportAsset(paths[i]);
                    w.CopyImportSettings(sourcePath, paths[i]);
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                UnityEngine.Object.DestroyImmediate(image);
            }

            EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<Texture2D>(paths[0]));
            Debug.Log($"[Recolor] Saved {paths.Count} {what} in {folder}.");
        }

        // Every item in one image, left to right and top to bottom, each the whole image. It's sliced into
        // the image's sprites on every item, or into one sprite per item when the image has one.
        internal static void SaveSheet (RecolorWindow w, IReadOnlyList<Item> items, SheetSettings settings, string ending, string what)
        {
            var sourcePath = AssetDatabase.GetAssetPath(w.source);
            var path = settings.SavePath(sourcePath, ending);
            var problem = settings.Problem(w, ending, items.Count);

            if (problem != null)
            {
                EditorUtility.DisplayDialog("Recolor", problem, "OK");

                return;
            }

            if (File.Exists(path) && !EditorUtility.DisplayDialog("Recolor", $"{Path.GetFileName(path)} already exists and will be replaced.", "Replace", "Cancel"))
                return;

            var slices = new List<SpriteMetaData>();
            var sheet = BuildSheet(w, items, settings, slices, true);
            var (width, height) = (sheet.width, sheet.height);

            try
            {
                File.WriteAllBytes(path, sheet.EncodeToPNG());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(sheet);
            }

            AssetDatabase.ImportAsset(path);
            w.CopyImportSettings(sourcePath, path);

            if (AssetImporter.GetAtPath(path) is TextureImporter importer)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Multiple;
                RecolorShared.FitMaxSize(importer, width, height);
    #pragma warning disable CS0618
                importer.spritesheet = slices.ToArray();
    #pragma warning restore CS0618
                // Setting the sprites alone doesn't mark the importer as changed, so the reimport would skip them.
                EditorUtility.SetDirty(importer);
                importer.SaveAndReimport();
            }

            EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<Texture2D>(path));
            Debug.Log($"[Recolor] Saved {items.Count} {what} in one sheet, {path}.");
        }

        // The sheet, and its sprites into slices when given.
        internal static Texture2D BuildSheet (RecolorWindow w, IReadOnlyList<Item> items, SheetSettings settings, List<SpriteMetaData> slices, bool progress)
        {
            var sourcePath = AssetDatabase.GetAssetPath(w.source);
            var image = Path.GetFileNameWithoutExtension(sourcePath);
            var blocks = items.ToList();

            // The original comes first, with the image's own name.
            if (settings.includeOriginal)
                blocks.Insert(0, new Item { name = image, pixels = () => w.original.GetPixels32() });

            settings.Layout(items.Count, out var columns, out var rows);

            var width = w.original.width;
            var height = w.original.height;
            var sprites = slices != null ? SourceSprites(w, sourcePath, image) : null;
            var sheet = new Texture2D(columns * width, rows * height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var taken = new HashSet<string>(StringComparer.Ordinal);

            sheet.SetPixels32(new Color32[sheet.width * sheet.height]);

            try
            {
                for (var i = 0; i < blocks.Count; i++)
                {
                    var name = blocks[i].name;

                    if (progress)
                        EditorUtility.DisplayProgressBar("Recolor", $"Generating {name}", (float) i / blocks.Count);

                    // Texture rows count from the bottom.
                    var x = i % columns * width;
                    var y = (rows - 1 - i / columns) * height;

                    sheet.SetPixels32(x, y, width, height, blocks[i].pixels());

                    if (sprites == null)
                        continue;

                    for (var s = 0; s < sprites.Count; s++)
                    {
                        var sprite = sprites[s];

                        slices.Add(new SpriteMetaData
                        {
                            // Named after the item's file: hero_blue, or hero_blue_0, hero_blue_1... on a sliced sheet.
                            name = Unique(sprites.Count == 1 ? name : $"{name}_{s}", taken),
                            rect = new Rect(sprite.rect.x + x, sprite.rect.y + y, sprite.rect.width, sprite.rect.height),
                            alignment = sprite.alignment,
                            pivot = sprite.pivot,
                            border = sprite.border
                        });
                    }
                }

                sheet.Apply();
            }
            finally
            {
                if (progress)
                    EditorUtility.ClearProgressBar();
            }

            return sheet;
        }

        // Where something is saved: ... picks a folder inside Assets, and X goes back to next to the image.
        internal static string DrawFolder (RecolorWindow window, string folder, string tooltip, string title)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(new GUIContent("Folder", tooltip),
                    new GUIContent(string.IsNullOrEmpty(folder) ? "Next to the image" : folder), EditorStyles.miniLabel);

                if (GUILayout.Button(new GUIContent("...", "Pick a folder inside Assets."), EditorStyles.miniButton, GUILayout.Width(28f)))
                    folder = PickFolder(window, folder, title);

                if (!string.IsNullOrEmpty(folder) &&
                    GUILayout.Button(new GUIContent("X", "Save next to the image again."), EditorStyles.miniButton, GUILayout.Width(22f)))
                    folder = "";
            }

            return folder;
        }

        // The folder picked, as a path from the project, or the one there was when none is picked.
        private static string PickFolder (RecolorWindow window, string folder, string title)
        {
            var start = string.IsNullOrEmpty(folder) ? Path.GetDirectoryName(AssetDatabase.GetAssetPath(window.source)) : folder;
            var picked = EditorUtility.OpenFolderPanel(title, start, "");

            if (string.IsNullOrEmpty(picked))
                return folder;

            var project = Path.GetFullPath(Path.Combine(Application.dataPath, "..")).Replace('\\', '/').TrimEnd('/') + "/";
            picked = Path.GetFullPath(picked).Replace('\\', '/');

            if (!picked.StartsWith(project + "Assets", StringComparison.OrdinalIgnoreCase))
            {
                EditorUtility.DisplayDialog("Recolor", "Pick a folder inside the project's Assets folder.", "OK");

                return folder;
            }

            return picked.Substring(project.Length);
        }

        internal static string FolderOr (string folder, string sourcePath)
        {
            if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
                return folder.TrimEnd('/');

            return Path.GetDirectoryName(sourcePath)?.Replace('\\', '/');
        }

        // A sprite of the image, in the pixels of the image being edited.
        private struct SheetSprite
        {
            public string name;
            public Rect rect;
            public int alignment;
            public Vector2 pivot;
            public Vector4 border;
        }

        // The image's sprites, or the whole image as one sprite when it isn't sliced.
        private static List<SheetSprite> SourceSprites (RecolorWindow w, string sourcePath, string image)
        {
            var whole = new Rect(0, 0, w.original.width, w.original.height);

            if (AssetImporter.GetAtPath(sourcePath) is TextureImporter importer)
            {
                var settings = new TextureImporterSettings();

                importer.ReadTextureSettings(settings);
    #pragma warning disable CS0618
                var sliced = importer.spriteImportMode == SpriteImportMode.Multiple ? importer.spritesheet : Array.Empty<SpriteMetaData>();
    #pragma warning restore CS0618

                if (sliced.Length > 0)
                    return sliced.Select(each => new SheetSprite
                    {
                        name = each.name, rect = w.Shifted(each.rect), alignment = each.alignment, pivot = each.pivot, border = each.border
                    }).ToList();

                return new List<SheetSprite>
                {
                    new() { name = image, rect = whole, alignment = settings.spriteAlignment, pivot = settings.spritePivot, border = importer.spriteBorder }
                };
            }

            // From an Aseprite or PSD file: the sprites it makes.
            var sprites = AssetDatabase.LoadAllAssetsAtPath(sourcePath).OfType<Sprite>().Where(sprite => sprite.texture == w.source).ToArray();

            if (sprites.Length == 0)
                return new List<SheetSprite> { new() { name = image, rect = whole, alignment = (int) SpriteAlignment.Center, pivot = new Vector2(0.5f, 0.5f) } };

            return sprites.Select(sprite => new SheetSprite
            {
                name = sprite.name, rect = w.Shifted(sprite.rect), alignment = (int) SpriteAlignment.Custom, pivot = RecolorWindow.PivotOf(sprite), border = sprite.border
            }).ToList();
        }

        private static string Unique (string name, HashSet<string> taken)
        {
            var unique = name;

            for (var i = 2; !taken.Add(unique); i++)
                unique = $"{name} {i}";

            return unique;
        }
    }

    // How a sheet of several images is laid out, named and saved.
    [Serializable]
    internal class SheetSettings
    {
        // How many images go in each row. 0 puts them all in one row.
        public int columns;

        // The sheet starts with the image as it is.
        public bool includeOriginal;

        // The file name, like the File name of Save as new image: Suffix saves <image><text>, Prefix
        // <text><ending>, Custom name the text alone. Each mode keeps its own text.
        public RecolorWindow.NameMode nameMode = RecolorWindow.NameMode.Suffix;
        public string suffix = "";
        public string prefix = "";
        public string customName = "";

        // Where it's saved. Empty means next to the image.
        public string folder = "";

        [NonSerialized]
        private bool focusName;

        // One is what each image is, such as variant, and count how many there are, without the original.
        internal void Draw (RecolorWindow window, string ending, string one, int count)
        {
            var image = window.SourceName();
            var field = RecolorWindow.FileNameRow(new GUIContent("Sheet name",
                "What the sheet's file is called. Pick how with the menu button.\n\n" +
                $"Suffix: the image's name, then your text ({ending} to start with).\n" +
                $"Prefix: your text, then {ending}.\n" +
                "Custom name: your text only."), ref nameMode, ref focusName);

            const string control = "Nefisto.Recolor.SheetName";

            switch (nameMode)
            {
                case RecolorWindow.NameMode.Prefix:
                {
                    var (text, kept) = RecolorWindow.SplitField(field, ending, false);
                    prefix = RecolorWindow.TextWithHint(text, prefix, "e.g. hero_colors", control + ending, ref focusName, window);
                    RecolorWindow.KeptField(kept, ending);
                    break;
                }
                case RecolorWindow.NameMode.CustomName:
                    customName = RecolorWindow.TextWithHint(field, customName, "Name, e.g. hero_palette", control + ending, ref focusName, window);
                    break;
                default:
                {
                    var (text, kept) = RecolorWindow.SplitField(field, image, true);
                    RecolorWindow.KeptField(kept, image);
                    suffix = RecolorWindow.TextWithHint(text, suffix, "e.g. _palette", control + ending, ref focusName, window);
                    break;
                }
            }

            var blocks = Blocks(count);

            // More columns than there are images are kept, for when there are more.
            var shown = Mathf.Clamp(columns, 0, blocks);
            var picked = EditorGUILayout.IntSlider(new GUIContent("Columns",
                $"How many {one}s go in each row. 0 puts them all in one row, 1 puts each one in a row of its own."), shown, 0, blocks);

            if (picked != shown)
                columns = picked;

            includeOriginal = EditorGUILayout.Toggle(new GUIContent("Include original",
                $"The image as it is comes first, before the {one}s."), includeOriginal);

            folder = ImageSet.DrawFolder(window, folder, "Where the sheet is saved.", "Sheet folder");
        }

        // The file name, without the extension. An empty text saves <image><ending>.
        private string FileName (string image, string ending)
        {
            var name = nameMode switch
            {
                RecolorWindow.NameMode.Prefix => RecolorWindow.Clean(prefix ?? "").Trim(),
                RecolorWindow.NameMode.CustomName => RecolorWindow.Clean(customName ?? "").Trim(),
                _ => RecolorWindow.Clean(suffix ?? "").TrimEnd()
            };

            if (name.Length == 0)
                return image + ending;

            return nameMode switch
            {
                RecolorWindow.NameMode.Prefix => name + ending,
                RecolorWindow.NameMode.CustomName => name,
                _ => image + name
            };
        }

        internal string SavePath (string sourcePath, string ending)
            => $"{ImageSet.FolderOr(folder, sourcePath)}/{FileName(Path.GetFileNameWithoutExtension(sourcePath), ending)}.png";

        // What keeps the sheet from being saved, or null.
        internal string Problem (RecolorWindow window, string ending, int count)
        {
            if (TooLarge(window, count) is { } size)
                return size;

            var sourcePath = AssetDatabase.GetAssetPath(window.source);

            return string.Equals(SavePath(sourcePath, ending), sourcePath, StringComparison.OrdinalIgnoreCase)
                ? "The sheet would replace the original image. Change its Sheet name."
                : null;
        }

        // How many copies of the image the sheet holds.
        private int Blocks (int count) => count + (includeOriginal ? 1 : 0);

        internal void Layout (int count, out int across, out int down)
        {
            var blocks = Blocks(count);

            across = Mathf.Max(1, columns <= 0 ? blocks : Mathf.Min(columns, blocks));
            down = Mathf.CeilToInt((float) blocks / across);
        }

        internal string TooLarge (RecolorWindow window, int count)
        {
            if (window.original == null)
                return null;

            Layout(count, out var across, out var down);

            var width = across * window.original.width;
            var height = down * window.original.height;

            return width > 16384 || height > 16384
                ? $"The sheet would be {width} x {height} pixels, more than 16384 on a side. Change Columns in the sheet's settings (▾) or put less in it."
                : null;
        }
    }
}
