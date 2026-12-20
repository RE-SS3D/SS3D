#pragma warning disable SS3D0014 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt N1)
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
        /// <summary>A pointing hand: the half-second confirmation after a point click (middle click), tilting and coming back.</summary>
        Point = 6,
        /// <summary>A finger pointing up: a click would operate what is under the pointer (its panel, door, lid or switch).</summary>
        HandUse = 7,
        /// <summary>A wrench: a click with the held tool or material would work on what is under the pointer.</summary>
        Tool = 8,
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
        /// reticle is the cursor, so the pointer hides. Over a world object a click would grab, drag, operate or work on
        /// with the held tool, the dot becomes the matching hand or the wrench (<paramref name="hand"/>), and where a click
        /// would put the held item down it becomes the
        /// placing cross (<paramref name="place"/>); both come from the interaction controller's hover probes. While a
        /// throw or an aimed drop is on (<see cref="PlaceCursor.Aim"/>) the cross comes first, since the view hides the
        /// reticle then. While something the owner just did is being confirmed (<paramref name="confirm"/>: a point click,
        /// the owner 2026-12-05, "show this icon on the cursor when you click to point ... just a confirmation"; a grab, a
        /// let-go, a placing, a use or tool work, 2026-12-08) the cursor is that confirmation's icon (<see cref="ConfirmMode"/>), ahead of the
        /// reticle's hiding and of the hover hands. Outside a round the system arrow stays.
        /// </summary>
        public static GameCursorMode Resolve(
            bool inRound,
            bool reticleDrawnOverWorld,
            HoverHand hand = HoverHand.None,
            PlaceCursor place = PlaceCursor.None,
            CursorConfirm confirm = CursorConfirm.None)
        {
            if (!inRound)
            {
                return GameCursorMode.System;
            }

            if (place == PlaceCursor.Aim)
            {
                return GameCursorMode.Place;
            }

            if (confirm != CursorConfirm.None)
            {
                return ConfirmMode(confirm);
            }

            if (reticleDrawnOverWorld)
            {
                return GameCursorMode.Hidden;
            }

            return hand switch
            {
                HoverHand.Open => GameCursorMode.HandOpen,
                HoverHand.Closed => GameCursorMode.HandClosed,
                HoverHand.Use => GameCursorMode.HandUse,
                HoverHand.Tool => GameCursorMode.Tool,
                _ => place == PlaceCursor.Hover ? GameCursorMode.Place : GameCursorMode.Dot,
            };
        }

        /// <summary>
        /// The icon a confirmation shows: the closed hand for a grab, the open hand for a let-go, the cross for a placing,
        /// the pointing hand for a point, the pressing finger for a use, the wrench for tool work; the system arrow for
        /// none, which no confirmation draws.
        /// </summary>
        public static GameCursorMode ConfirmMode(CursorConfirm confirm) => confirm switch
        {
            CursorConfirm.Grab => GameCursorMode.HandClosed,
            CursorConfirm.Release => GameCursorMode.HandOpen,
            CursorConfirm.Place => GameCursorMode.Place,
            CursorConfirm.Point => GameCursorMode.Point,
            CursorConfirm.Use => GameCursorMode.HandUse,
            CursorConfirm.Tool => GameCursorMode.Tool,
            _ => GameCursorMode.System,
        };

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
        /// <paramref name="source"/> (a <paramref name="size"/> square, row 0 at the bottom, like a texture) turned
        /// <paramref name="clockwiseDegrees"/> as the screen shows it, about the middle of the square, which is the cursor's
        /// hotspot. Each result pixel is sampled bilinearly from where it came from, on premultiplied colour so the edge
        /// does not darken, and whatever the turn brings in from outside the square is clear.
        /// </summary>
        public static Color32[] Rotate(Color32[] source, int size, float clockwiseDegrees)
        {
            Color32[] result = new Color32[size * size];
            float theta = -clockwiseDegrees * Mathf.Deg2Rad; // anticlockwise, in the texture's y-up space
            float cos = Mathf.Cos(theta);
            float sin = Mathf.Sin(theta);
            float centre = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // The same offset from the middle, turned back: where this pixel's colour was before the turn
                    // (in pixel-index space, where a pixel's centre is a whole number).
                    float dx = x + 0.5f - centre;
                    float dy = y + 0.5f - centre;
                    float sourceX = centre + (cos * dx) + (sin * dy) - 0.5f;
                    float sourceY = centre - (sin * dx) + (cos * dy) - 0.5f;
                    result[(y * size) + x] = SampleBilinear(source, size, sourceX, sourceY);
                }
            }

            return result;
        }

        /// <summary>
        /// How a press of <paramref name="pixels"/> whole pixels shows on <paramref name="mode"/>'s icon: the pressing
        /// finger jabs up, toward what it points at (<see cref="MoveUp"/>); every other icon closes in on the hotspot
        /// (<see cref="CloseIn"/>), which splitting the finger at the middle would cut in two.
        /// </summary>
        public static Color32[] Press(Color32[] source, int size, GameCursorMode mode, int pixels) =>
            mode == GameCursorMode.HandUse ? MoveUp(source, size, pixels) : CloseIn(source, size, pixels);

        /// <summary>
        /// <paramref name="source"/> (a <paramref name="size"/> square, row 0 at the bottom) moved <paramref name="pixels"/>
        /// whole pixels up the screen; the rows that come in at the bottom are clear.
        /// </summary>
        public static Color32[] MoveUp(Color32[] source, int size, int pixels)
        {
            Color32[] result = new Color32[size * size];
            for (int y = Mathf.Max(0, pixels); y < size; y++)
            {
                int sourceY = y - pixels;
                if (sourceY >= size)
                {
                    continue;
                }

                System.Array.Copy(source, sourceY * size, result, y * size, size);
            }

            return result;
        }

        /// <summary>
        /// <paramref name="source"/> (a <paramref name="size"/> square) with each quarter about the middle, the hotspot,
        /// moved <paramref name="pixels"/> whole pixels toward it: the placing cross's corner marks close in, which is its
        /// press. Whole pixels keep the icon's 1 px lines crisp, where a scale would grey them out. What lay within
        /// <paramref name="pixels"/> of the middle lines is covered by the quarters, and the outer edge comes in clear.
        /// </summary>
        public static Color32[] CloseIn(Color32[] source, int size, int pixels)
        {
            Color32[] result = new Color32[size * size];
            int half = size / 2;
            for (int y = 0; y < size; y++)
            {
                int sourceY = y < half ? y - pixels : y + pixels;
                if (sourceY < 0 || sourceY >= size)
                {
                    continue;
                }

                for (int x = 0; x < size; x++)
                {
                    int sourceX = x < half ? x - pixels : x + pixels;
                    if (sourceX >= 0 && sourceX < size)
                    {
                        result[(y * size) + x] = source[(sourceY * size) + sourceX];
                    }
                }
            }

            return result;
        }

        private static Color32 SampleBilinear(Color32[] source, int size, float x, float y)
        {
            int x0 = Mathf.FloorToInt(x);
            int y0 = Mathf.FloorToInt(y);
            float fx = x - x0;
            float fy = y - y0;
            float red = 0f;
            float green = 0f;
            float blue = 0f;
            float alpha = 0f;
            for (int j = 0; j < 2; j++)
            {
                for (int i = 0; i < 2; i++)
                {
                    int px = x0 + i;
                    int py = y0 + j;
                    if (px < 0 || py < 0 || px >= size || py >= size)
                    {
                        continue;
                    }

                    Color32 pixel = source[(py * size) + px];
                    float weight = (i == 0 ? 1f - fx : fx) * (j == 0 ? 1f - fy : fy) * (pixel.a / 255f);
                    alpha += weight;
                    red += pixel.r * weight;
                    green += pixel.g * weight;
                    blue += pixel.b * weight;
                }
            }

            if (alpha <= 0.0001f)
            {
                return default;
            }

            return new Color32(
                (byte)Mathf.Clamp(Mathf.RoundToInt(red / alpha), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(green / alpha), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(blue / alpha), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(alpha * 255f), 0, 255));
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
