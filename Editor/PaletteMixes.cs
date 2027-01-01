using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Nefisto.Recolor
{
    // On a smooth edge the pixels blend the colours at its sides, and an image can have hundreds of those blends. Matched
    // to a palette as colours of their own, each one goes to whatever colour is at its place in it, such as a brown line
    // between two blues. So they aren't matched: each one blends the new colours of its two sides, as it did the old ones.
    internal class PaletteMixes
    {
        // With this many colours or fewer every one was picked by hand, as in pixel art.
        private const int FewColours = 64;

        // A colour in this share of the pixels is one of the image's own, and not a blend.
        private const float CommonShare = 0.003f;

        // How far off the line between two colours a blend can be, in any channel from 0 to 255.
        private const float Tolerance = 16f;

        // How far from a pixel its two sides are looked for, and in how many pixels of each blend.
        private const int Reach = 2;
        private const int Samples = 64;

        // When the sides aren't beside it, every two colours are tried, if the image has this many or fewer.
        private const int MaxTried = 16;

        private readonly Dictionary<int, (Color32 a, Color32 b, float share)> mixes = new();

        internal bool Has (Color32 colour) => mixes.ContainsKey(PaletteMath.Key(colour));

        // The blend of what its two sides became. One between two that stay is left as it is.
        internal Color32 After (Color32 colour, Func<Color32, Color32> after)
        {
            var (a, b, share) = mixes[PaletteMath.Key(colour)];
            var (newA, newB) = (after(a), after(b));

            return PaletteMath.Key(a) == PaletteMath.Key(newA) && PaletteMath.Key(b) == PaletteMath.Key(newB) ? colour : Color32.Lerp(newA, newB, share);
        }

        // Of the image as it is now, which has its pixels read: see RecolorWindow.CachePixels.
        internal static PaletteMixes Of (RecolorWindow window)
        {
            var found = new PaletteMixes();
            var (pixels, colourOf, colours) = (window.pixelCache, window.colourOf, window.colours);
            var counts = new int[colours.Length];
            var total = 0;

            for (var i = 0; i < pixels.Length; i++)
                if (pixels[i].a > 0)
                {
                    counts[colourOf[i]]++;
                    total++;
                }

            if (counts.Count(count => count > 0) <= FewColours)
                return found;

            var isCommon = counts.Select(count => count > 0 && count >= total * CommonShare).ToArray();
            var common = Enumerable.Range(0, counts.Length).Where(k => isCommon[k]).ToList();
            var beside = Beside(pixels, colourOf, window.original.width, isCommon);

            for (var k = 0; k < counts.Length; k++)
                if (beside[k] != null && !found.Add(colours, k, beside[k]) && common.Count <= MaxTried)
                    found.Add(colours, k, common);

            return found;
        }

        // The common colours near the pixels of each of the others.
        private static List<int>[] Beside (Color32[] pixels, int[] colourOf, int width, bool[] isCommon)
        {
            var beside = new List<int>[isCommon.Length];
            var sampled = new int[isCommon.Length];
            var height = pixels.Length / width;

            for (var i = 0; i < pixels.Length; i++)
            {
                var k = colourOf[i];

                if (pixels[i].a == 0 || isCommon[k] || sampled[k]++ >= Samples)
                    continue;

                var (x, y) = (i % width, i / width);

                beside[k] ??= new List<int>();

                for (var ny = Mathf.Max(0, y - Reach); ny <= Mathf.Min(height - 1, y + Reach); ny++)
                    for (var nx = Mathf.Max(0, x - Reach); nx <= Mathf.Min(width - 1, x + Reach); nx++)
                    {
                        var j = ny * width + nx;

                        if (pixels[j].a > 0 && isCommon[colourOf[j]] && !beside[k].Contains(colourOf[j]))
                            beside[k].Add(colourOf[j]);
                    }
            }

            return beside;
        }

        // The two of these whose line goes closest to the colour. False when none goes close enough.
        private bool Add (Color32[] colours, int k, List<int> sides)
        {
            Vector3 At (int index) => new(colours[index].r, colours[index].g, colours[index].b);

            var colour = At(k);
            var least = Tolerance;
            var isFound = false;

            for (var i = 0; i < sides.Count; i++)
                for (var j = i + 1; j < sides.Count; j++)
                {
                    var a = At(sides[i]);
                    var line = At(sides[j]) - a;
                    var share = Mathf.Clamp01(Vector3.Dot(colour - a, line) / line.sqrMagnitude);
                    var miss = a + line * share - colour;
                    var most = Mathf.Max(Mathf.Abs(miss.x), Mathf.Abs(miss.y), Mathf.Abs(miss.z));

                    if (most > least)
                        continue;

                    least = most;
                    isFound = true;
                    mixes[PaletteMath.Key(colours[k])] = (colours[sides[i]], colours[sides[j]], share);
                }

            return isFound;
        }
    }
}
