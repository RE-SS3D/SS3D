using SS3D.Systems.Interactions;
using UnityEngine;

namespace SS3D.UI.MainHud.Components
{
    /// <summary>What the OS pointer is showing.</summary>
    public enum GameCursorMode
    {
        /// <summary>Windows' own arrow: lobby, menus, anything outside a round.</summary>
        System = 0,
        /// <summary>The game's dot, drawn by the OS so it sits above every UI panel and has no lag.</summary>
        Dot = 1,
        /// <summary>No pointer: the zone reticle is the cursor and draws its own centre dot.</summary>
        Hidden = 2,
        /// <summary>An open hand: a click would pick up the item under the pointer.</summary>
        HandOpen = 3,
        /// <summary>A closed hand: Ctrl is held and a click would start dragging what is under the pointer.</summary>
        HandClosed = 4,
        /// <summary>The placing cross: a throw or an aimed drop is on, or a click would put the held item down here.</summary>
        Place = 5,
    }

    /// <summary>The pure half of <see cref="GameCursor"/>: which pointer to show, and what the dot looks like.</summary>
    public static class GameCursorRules
    {
        /// <summary>
        /// The reticle's centre dot (<c>.zone-target-reticle__dot</c> in MainHud.uss: 6 wide, 1 of dark border), in panel
        /// units. The pointer dot is built to the same size so the dot does not change size when the pointer hides
        /// under the reticle.
        /// </summary>
        public const float DotDiameterPanelPx = 6f;
        public const float RimPanelPx = 1f;

        /// <summary>
        /// Side of the cursor texture. Windows cursors are 32 px and Unity stretches any other texture to that size
        /// (measured in the Editor: a 14 px texture came out as a 32 px cursor, so a dot meant to be 11 px was drawn
        /// about 25 px across). So the texture is exactly the OS size and the dot is drawn at its true size inside it,
        /// centred on a pixel boundary.
        /// </summary>
        public const int TexturePx = 32;

        private const float MinScale = 0.5f;
        private const float MaxScale = 4f;
        private const int ScaleStepsPerUnit = 20;

        private static readonly Color32 DotColor = new(232, 230, 227, 255);
        private static readonly Color32 OutlineColor = new(20, 20, 26, 255);

        /// <summary>
        /// Dot over everything while a round is on, except where the zone reticle is drawn over the world: there the
        /// reticle is the cursor, so the pointer hides. Over a world object a click would grab or drag, the dot becomes
        /// the matching hand (<paramref name="hand"/>), and where a click would put the held item down it becomes the
        /// placing cross (<paramref name="place"/>); both come from the interaction controller's hover probes. While a
        /// throw or an aimed drop is on (<see cref="PlaceCursor.Aim"/>) the cross comes first, since the view hides the
        /// reticle then. Outside a round the system arrow stays.
        /// </summary>
        public static GameCursorMode Resolve(
            bool inRound,
            bool reticleDrawnOverWorld,
            HoverHand hand = HoverHand.None,
            PlaceCursor place = PlaceCursor.None)
        {
            if (!inRound)
            {
                return GameCursorMode.System;
            }

            if (place == PlaceCursor.Aim)
            {
                return GameCursorMode.Place;
            }

            if (reticleDrawnOverWorld)
            {
                return GameCursorMode.Hidden;
            }

            return hand switch
            {
                HoverHand.Open => GameCursorMode.HandOpen,
                HoverHand.Closed => GameCursorMode.HandClosed,
                _ => place == PlaceCursor.Hover ? GameCursorMode.Place : GameCursorMode.Dot,
            };
        }

        /// <summary>
        /// The HUD panel scales with the screen, so a panel unit is more than a screen pixel on a big window. The scale
        /// is quantised to a key so a window drag does not rebuild the cursor texture every frame. A scale that makes
        /// no sense (NaN, zero, negative) falls back to 1.
        /// </summary>
        public static int ScaleKey(float pixelsPerPanelUnit)
        {
            float scale = pixelsPerPanelUnit > 0f ? pixelsPerPanelUnit : 1f;
            return Mathf.RoundToInt(Mathf.Clamp(scale, MinScale, MaxScale) * ScaleStepsPerUnit);
        }

        public static float ScaleFromKey(int scaleKey)
        {
            return scaleKey / (float)ScaleStepsPerUnit;
        }

        /// <summary>
        /// The dot's pixels: a light disc with a thin dark outline, anti-aliased, transparent outside. The disc is
        /// <see cref="DotDiameterPanelPx"/> × <paramref name="scale"/> pixels across, centred in the
        /// <paramref name="size"/> square. At the largest scale it still leaves a clear margin.
        /// </summary>
        public static Color32[] BuildPixels(int size, float scale)
        {
            Color32[] pixels = new Color32[size * size];
            float centre = (size - 1) * 0.5f;
            float outerRadius = DotDiameterPanelPx * scale * 0.5f;
            float innerRadius = Mathf.Max(0f, outerRadius - Mathf.Max(1f, RimPanelPx * scale));
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - centre;
                    float dy = y - centre;
                    float distance = Mathf.Sqrt((dx * dx) + (dy * dy));
                    float outline = Mathf.Clamp01(outerRadius + 0.5f - distance);
                    float fill = Mathf.Clamp01(innerRadius + 0.5f - distance);
                    if (outline <= 0f)
                    {
                        continue;
                    }

                    Color32 rgb = Color32.Lerp(OutlineColor, DotColor, fill);
                    pixels[(y * size) + x] = new Color32(rgb.r, rgb.g, rgb.b, (byte)Mathf.RoundToInt(outline * 255f));
                }
            }

            return pixels;
        }
    }
}
