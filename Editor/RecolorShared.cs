using UnityEditor;
using UnityEngine;

namespace Nefisto.Recolor
{
    // Bits several features share, in Recolor and in Recolor Pro.
    internal static class RecolorShared
    {
        internal static Color EvenRowColour => RecolorWindow.EvenRowColour;
        internal static Color OddRowColour => RecolorWindow.OddRowColour;
        internal static Color CurrentRowColour => new(0.24f, 0.49f, 0.91f, 0.35f);

        // A line around something under the mouse.
        internal static void DrawOutline (Rect rect)
        {
            var colour = new Color(1f, 1f, 1f, 0.8f);

            EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, 1f), colour);
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - 1f, rect.width, 1f), colour);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, 1f, rect.height), colour);
            EditorGUI.DrawRect(new Rect(rect.xMax - 1f, rect.y, 1f, rect.height), colour);
        }

        // The arrow that opens the options of what's beside it.
        internal static bool OptionsToggle (bool open, string tooltip, GUIStyle style = null)
            => GUILayout.Toggle(open, new GUIContent(open ? "▴" : "▾", tooltip), style ?? GUI.skin.button, GUILayout.Width(24f));

        // A slider that moves in whole numbers while Ctrl is held, or Cmd on a Mac. One that only goes from 0 to 1
        // moves by tenths. A number typed in the field stays as typed.
        internal static float Slider (GUIContent label, float value, float min, float max)
            => Whole(value, EditorGUILayout.Slider(label, value, min, max), min, max);

        internal static float Slider (Rect rect, GUIContent label, float value, float min, float max)
            => Whole(value, EditorGUI.Slider(rect, label, value, min, max), min, max);

        private static float Whole (float value, float moved, float min, float max)
        {
            if (moved == value || GUIUtility.hotControl == 0 || !EditorGUI.actionKey)
                return moved;

            return Mathf.Clamp(max - min > 1f ? Mathf.Round(moved) : Mathf.Round(moved * 10f) / 10f, min, max);
        }

        // A light tint of a hue, from 0 to 1, behind a section, so each one reads as its own box.
        internal static Color SectionTint (float hue)
        {
            var colour = Color.HSVToRGB(hue, 0.6f, 1f);

            colour.a = EditorGUIUtility.isProSkin ? 0.05f : 0.08f;

            return colour;
        }

        // Which pixels aren't clear, as one short text. A change of colours leaves it the same.
        internal static string Drawing (Color32[] pixels)
        {
            var bits = new byte[(pixels.Length + 7) / 8];

            for (var i = 0; i < pixels.Length; i++)
                if (pixels[i].a > 0)
                    bits[i / 8] |= (byte) (1 << i % 8);

            return Hash128.Compute(bits).ToString();
        }

        // A sheet takes the image's import settings, whose Max Size can be smaller than the sheet, which
        // Unity would then shrink. Raises it to fit the sheet.
        internal static void FitMaxSize (TextureImporter importer, int width, int height)
        {
            var size = Mathf.Min(16384, Mathf.NextPowerOfTwo(Mathf.Max(width, height)));

            importer.maxTextureSize = Mathf.Max(importer.maxTextureSize, size);
        }
    }
}
