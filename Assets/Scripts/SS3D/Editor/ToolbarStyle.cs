#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Editor
{
    /// <summary>The pictures the SS3D toolbar tools draw, one per kind of control.</summary>
    internal enum ToolbarGlyph
    {
        Play,
        Stop,
        Map,
        Window,
        Network,
        Eye,
        EyeSlashed,
        Sun,
        Camera,
        Figure,
        Shield,
    }

    /// <summary>
    /// The colours the SS3D toolbar tools share, so one colour always means one thing, and the icons that carry them.
    /// Unity's native main toolbar takes only text, an icon and a tooltip, so a tinted icon is the one way to
    /// colour-code a control. The icons are drawn here from shapes (no art files) at 2x the toolbar's size.
    /// <list type="bullet">
    /// <item><see cref="Go"/> (green): on, or the way you play by default (the launcher, a host, Quickplay).</item>
    /// <item><see cref="Join"/> (blue): you connect to someone else's game (a client), or a plain view.</item>
    /// <item><see cref="Server"/> (purple): a process with no player of its own (a dedicated server).</item>
    /// <item><see cref="Tool"/> (pink): a tool that opens a window (the item icon baker).</item>
    /// <item><see cref="Anim"/> (teal): the animation tools (the procedural animation viewer).</item>
    /// <item><see cref="Caution"/> (amber): something is changed from normal (simulated lag, a view switched off).</item>
    /// <item><see cref="Stop"/> (red): stop, or something is broken.</item>
    /// <item><see cref="Off"/> (grey): off, and nothing to mind.</item>
    /// </list>
    /// </summary>
    internal static class ToolbarStyle
    {
        public static readonly Color Go = new(0.30f, 0.80f, 0.42f);
        public static readonly Color Join = new(0.35f, 0.62f, 1.00f);
        public static readonly Color Server = new(0.72f, 0.52f, 1.00f);
        public static readonly Color Tool = new(0.95f, 0.50f, 0.78f);
        public static readonly Color Anim = new(0.25f, 0.85f, 0.82f);
        public static readonly Color Caution = new(1.00f, 0.70f, 0.22f);
        public static readonly Color Stop = new(0.95f, 0.36f, 0.36f);
        public static readonly Color Off = new(0.58f, 0.58f, 0.62f);

        private const int IconSize = 32;

        private static readonly Dictionary<(ToolbarGlyph, Color), Texture2D> Icons = new();

        /// <summary>The <paramref name="glyph"/> drawn in <paramref name="color"/>, cached for the session.</summary>
        public static Texture2D Icon(ToolbarGlyph glyph, Color color)
        {
            if (Icons.TryGetValue((glyph, color), out Texture2D cached) && cached != null)
            {
                return cached;
            }

            Texture2D texture = new(IconSize, IconSize, TextureFormat.RGBA32, false)
            {
                name = $"SS3D toolbar {glyph}",
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };

            // One pixel in the glyphs' -1..1 space, so every edge is anti-aliased the same.
            float pixel = 2f / IconSize;
            Color32[] pixels = new Color32[IconSize * IconSize];

            for (int y = 0; y < IconSize; y++)
            {
                for (int x = 0; x < IconSize; x++)
                {
                    Vector2 point = new(((x + 0.5f) / IconSize * 2f) - 1f, ((y + 0.5f) / IconSize * 2f) - 1f);
                    float coverage = Mathf.Clamp01(0.5f - (Distance(glyph, point) / pixel));

                    pixels[(y * IconSize) + x] = new Color(color.r, color.g, color.b, coverage);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            Icons[(glyph, color)] = texture;

            return texture;
        }

        /// <summary>Signed distance to the glyph's outline at <paramref name="p"/>: negative inside it.</summary>
        private static float Distance(ToolbarGlyph glyph, Vector2 p)
        {
            switch (glyph)
            {
                case ToolbarGlyph.Play:
                    return Triangle(p, new Vector2(-0.5f, -0.72f), new Vector2(-0.5f, 0.72f), new Vector2(0.78f, 0f));

                case ToolbarGlyph.Stop:
                    return Box(p, Vector2.zero, new Vector2(0.62f, 0.62f), 0.14f);

                case ToolbarGlyph.Map:
                    return Mathf.Min(
                        Mathf.Min(Box(p, new Vector2(-0.44f, 0.44f), new Vector2(0.36f, 0.36f), 0.08f), Box(p, new Vector2(0.44f, 0.44f), new Vector2(0.36f, 0.36f), 0.08f)),
                        Mathf.Min(Box(p, new Vector2(-0.44f, -0.44f), new Vector2(0.36f, 0.36f), 0.08f), Box(p, new Vector2(0.44f, -0.44f), new Vector2(0.36f, 0.36f), 0.08f)));

                case ToolbarGlyph.Window:
                    // A frame with a filled title bar.
                    return Mathf.Min(
                        Mathf.Abs(Box(p, Vector2.zero, new Vector2(0.82f, 0.66f), 0.12f)) - 0.07f,
                        Box(p, new Vector2(0f, 0.5f), new Vector2(0.82f, 0.22f), 0.08f));

                case ToolbarGlyph.Network:
                    return NetworkDistance(p);

                case ToolbarGlyph.Eye:
                    return EyeDistance(p);

                case ToolbarGlyph.EyeSlashed:
                    // The slash is cut out of a gap round it, so it reads over the eye.
                    float slash = Segment(p, new Vector2(-0.8f, -0.8f), new Vector2(0.8f, 0.8f));
                    return Mathf.Min(Mathf.Max(EyeDistance(p), 0.14f - slash), slash - 0.07f);

                case ToolbarGlyph.Sun:
                    return SunDistance(p);

                case ToolbarGlyph.Camera:
                    return CameraDistance(p);

                case ToolbarGlyph.Figure:
                    return FigureDistance(p);

                case ToolbarGlyph.Shield:
                    // A heater shield: two big circles meet in its point, and a straight top cuts them.
                    return Mathf.Max(Mathf.Max(Circle(p, new Vector2(-0.55f, 0.35f), 1.2f), Circle(p, new Vector2(0.55f, 0.35f), 1.2f)), p.y - 0.72f);

                default:
                    return 1f;
            }
        }

        private static float NetworkDistance(Vector2 p)
        {
            Vector2 top = new(0f, 0.6f);
            Vector2 left = new(-0.66f, -0.5f);
            Vector2 right = new(0.66f, -0.5f);
            float links = Mathf.Min(Segment(p, top, left), Mathf.Min(Segment(p, top, right), Segment(p, left, right))) - 0.07f;
            float nodes = Mathf.Min(Circle(p, top, 0.25f), Mathf.Min(Circle(p, left, 0.25f), Circle(p, right, 0.25f)));

            return Mathf.Min(links, nodes);
        }

        private static float EyeDistance(Vector2 p)
        {
            // An almond: two arcs, as the overlap of two big circles; a pupil sits in it.
            float almond = Mathf.Max(Circle(p, new Vector2(0f, -0.75f), 1.2f), Circle(p, new Vector2(0f, 0.75f), 1.2f));
            float outline = Mathf.Abs(almond) - 0.08f;

            return Mathf.Min(outline, Circle(p, Vector2.zero, 0.26f));
        }

        private static float SunDistance(Vector2 p)
        {
            float rays = float.MaxValue;

            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI / 4f;
                Vector2 direction = new(Mathf.Cos(angle), Mathf.Sin(angle));

                rays = Mathf.Min(rays, Segment(p, direction * 0.56f, direction * 0.88f) - 0.07f);
            }

            return Mathf.Min(rays, Circle(p, Vector2.zero, 0.36f));
        }

        private static float FigureDistance(Vector2 p)
        {
            // A walking stick figure: head, spine, arms and two striding legs.
            Vector2 neck = new(0f, 0.38f);
            Vector2 hip = new(0f, -0.18f);
            float limbs = Mathf.Min(
                Mathf.Min(Segment(p, neck, hip), Segment(p, new Vector2(-0.55f, 0.05f), new Vector2(0.55f, 0.2f))),
                Mathf.Min(Segment(p, hip, new Vector2(-0.45f, -0.85f)), Segment(p, hip, new Vector2(0.45f, -0.85f)))) - 0.09f;

            return Mathf.Min(limbs, Circle(p, new Vector2(0f, 0.65f), 0.22f));
        }

        private static float CameraDistance(Vector2 p)
        {
            float body = Box(p, new Vector2(0f, -0.08f), new Vector2(0.82f, 0.52f), 0.14f);
            float bump = Box(p, new Vector2(-0.3f, 0.5f), new Vector2(0.3f, 0.16f), 0.06f);
            // The lens is a hole in the body with a smaller disc in it.
            float lens = Circle(p, new Vector2(0f, -0.08f), 0.34f);
            float shape = Mathf.Max(Mathf.Min(body, bump), -lens);

            return Mathf.Min(shape, Circle(p, new Vector2(0f, -0.08f), 0.17f));
        }

        private static float Circle(Vector2 p, Vector2 centre, float radius) => Vector2.Distance(p, centre) - radius;

        private static float Box(Vector2 p, Vector2 centre, Vector2 half, float rounding)
        {
            Vector2 d = new Vector2(Mathf.Abs(p.x - centre.x), Mathf.Abs(p.y - centre.y)) - half + new Vector2(rounding, rounding);

            return Vector2.Max(d, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(d.x, d.y), 0f) - rounding;
        }

        private static float Segment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 pa = p - a;
            Vector2 ba = b - a;
            float along = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));

            return (pa - (ba * along)).magnitude;
        }

        /// <summary>A triangle's signed distance, for a convex one of any winding: the nearest edge, negative inside.</summary>
        private static float Triangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float outside = Mathf.Min(Segment(p, a, b), Mathf.Min(Segment(p, b, c), Segment(p, c, a)));
            float winding = Mathf.Sign(Cross(b - a, c - a));
            bool inside = Cross(b - a, p - a) * winding >= 0f && Cross(c - b, p - b) * winding >= 0f && Cross(a - c, p - c) * winding >= 0f;

            return inside ? -outside : outside;
        }

        private static float Cross(Vector2 a, Vector2 b) => (a.x * b.y) - (a.y * b.x);
    }
}
#endif
