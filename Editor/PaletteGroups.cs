using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Nefisto.Recolor
{
    // A main colour and its shades, which follow it when it changes.
    [Serializable]
    internal class PaletteGroup
    {
        public Color32 main;

        // Without the main one, most used first.
        public List<Color32> shades = new();
        public bool open;

        internal IEnumerable<Color32> All => shades.Prepend(main);

        internal PaletteGroup Copy () => new() { main = main, shades = new List<Color32>(shades), open = open };
    }

    // A colour with a new one of its own. A main colour's is the one its shades follow; a shade with one
    // doesn't follow.
    [Serializable]
    internal struct PalettePin
    {
        public Color32 from;
        public Color32 to;

        public PinKind kind;
    }

    // A colour moved by hand, and one of the group it was moved to. Grouping the colours again puts it back
    // beside that one. With itself, it has a group of its own. The other is never one moved to a third.
    [Serializable]
    internal struct PaletteMove
    {
        public Color32 colour;
        public Color32 with;
    }

    // Where a new colour came from, which says when it goes.
    internal enum PinKind
    {
        // Where the colour was with shading, while Exact colours is on. Goes when shading is back, unless a
        // colour of its group was changed there.
        Held,

        // Picked for a main colour. The shades of whatever group it's in follow it.
        Chosen,

        // Picked for a shade, which then doesn't follow its main colour.
        ByHand,

        // One by one, from a palette file, a saved palette or Exact colours. Stays until its main colour
        // changes.
        Exact
    }

    // What makes groups of a main colour and its shades, and takes the shades along: With tolerance. It's in Recolor
    // Pro. Without it, the colours are all in one group, and each one changes on its own.
    internal abstract class PaletteShades
    {
        private static PaletteShades pro;
        private static bool looked;

        // Null without Recolor Pro.
        internal static PaletteShades Pro
        {
            get
            {
                if (looked)
                    return pro;

                looked = true;

                var type = TypeCache.GetTypesDerivedFrom<PaletteShades>().FirstOrDefault(each => !each.IsAbstract);

                return pro = type == null ? null : (PaletteShades) Activator.CreateInstance(type);
            }
        }

        // The colours most used first, with how many pixels have each.
        internal abstract List<PaletteGroup> Make (IReadOnlyList<(Color32 colour, int pixels)> colours, float similarity, float outline, float greys);

        // Where a shade goes when its main colour goes to another.
        internal abstract Color32 Follow (Color32 shade, Color32 main, Color32 to);
    }

    // The groups, the new colours set in them, and what each colour of the image changes to.
    internal static class PaletteGroups
    {
        internal const float DefaultSimilarity = 1f;
        internal const float DefaultOutline = 0.25f;
        internal const float DefaultGreys = 0.065f;

        internal static bool IsOutline (Vector3 lab, float outline) => lab.x < outline;

        internal static bool IsGrey (Vector3 lab, float outline, float greys) => !IsOutline(lab, outline) && new Vector2(lab.y, lab.z).magnitude < greys;

        // The outline and the greys are listed last, in this order.
        internal static int Place (PaletteGroup group, float outline, float greys)
        {
            var lab = PaletteMath.Lab(group.main);

            return IsOutline(lab, outline) ? 1 : IsGrey(lab, outline, greys) ? 2 : 0;
        }

        // The new colour of every colour that changes.
        internal static List<RecolorPalettes.Swap> Resolve (List<PaletteGroup> groups, List<PalettePin> pins, bool follow)
        {
            var pinned = Pinned(pins);
            var swaps = new List<RecolorPalettes.Swap>();
            var seen = new HashSet<int>();

            foreach (var group in groups)
                foreach (var colour in group.All)
                {
                    var to = NewColour(colour, group, pinned, follow);

                    seen.Add(PaletteMath.Key(colour));

                    if (PaletteMath.Key(to) != PaletteMath.Key(colour))
                        swaps.Add(new RecolorPalettes.Swap { from = colour, to = to });
                }

            // From a saved palette, for colours this image doesn't have: kept for when it's stored again.
            foreach (var pin in pins)
                if (seen.Add(PaletteMath.Key(pin.from)) && PaletteMath.Key(pin.from) != PaletteMath.Key(pin.to))
                    swaps.Add(new RecolorPalettes.Swap { from = pin.from, to = pin.to });

            return swaps;
        }

        internal static Dictionary<int, PalettePin> Pinned (List<PalettePin> pins)
        {
            var pinned = new Dictionary<int, PalettePin>();

            foreach (var pin in pins)
                pinned[PaletteMath.Key(pin.from)] = pin;

            return pinned;
        }

        // Its own new colour, or where its main colour takes it when shades follow.
        internal static Color32 NewColour (Color32 colour, PaletteGroup group, Dictionary<int, PalettePin> pinned, bool follow)
        {
            if (pinned.TryGetValue(PaletteMath.Key(colour), out var own))
                return own.to;

            return follow && PaletteShades.Pro != null && pinned.TryGetValue(PaletteMath.Key(group.main), out var main) ? PaletteShades.Pro.Follow(colour, group.main, main.to) : colour;
        }
    }
}
