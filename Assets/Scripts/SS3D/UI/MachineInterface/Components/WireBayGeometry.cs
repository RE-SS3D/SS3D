#pragma warning disable SS3D0014 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt N1)
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Components
{
    /// <summary>Curve and drawing helpers for <see cref="WireBay"/>: cubic Béziers (evaluate, split, cut a piece), rotation, a rounded rectangle path, hex colours and colour names.</summary>
    internal static class WireBayGeometry
    {
        internal static Vector2 Cubic(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
        {
            float u = 1f - t;
            return (u * u * u * p0) + (3f * u * u * t * p1) + (3f * u * t * t * p2) + (t * t * t * p3);
        }

        /// <summary>The piece of a cubic between parameters a and b, as a cubic of its own (de Casteljau).</summary>
        internal static void SubCubic(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float a, float b,
            out Vector2 q0, out Vector2 q1, out Vector2 q2, out Vector2 q3)
        {
            Split(p0, p1, p2, p3, b, out Vector2 l0, out Vector2 l1, out Vector2 l2, out Vector2 l3);
            float t = b <= 0f ? 0f : a / b;
            Split(l0, l1, l2, l3, t, out _, out _, out _, out _, out q0, out q1, out q2, out q3);
        }

        internal static void Split(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t,
            out Vector2 l0, out Vector2 l1, out Vector2 l2, out Vector2 l3)
        {
            Split(p0, p1, p2, p3, t, out l0, out l1, out l2, out l3, out _, out _, out _, out _);
        }

        internal static void Split(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t,
            out Vector2 l0, out Vector2 l1, out Vector2 l2, out Vector2 l3,
            out Vector2 r0, out Vector2 r1, out Vector2 r2, out Vector2 r3)
        {
            Vector2 a = Vector2.Lerp(p0, p1, t);
            Vector2 b = Vector2.Lerp(p1, p2, t);
            Vector2 c = Vector2.Lerp(p2, p3, t);
            Vector2 d = Vector2.Lerp(a, b, t);
            Vector2 e = Vector2.Lerp(b, c, t);
            Vector2 f = Vector2.Lerp(d, e, t);
            l0 = p0;
            l1 = a;
            l2 = d;
            l3 = f;
            r0 = f;
            r1 = e;
            r2 = c;
            r3 = p3;
        }

        internal static void RoundedRect(Painter2D painter, Vector2 origin, Vector2 size, float radius)
        {
            float r = Mathf.Min(radius, Mathf.Min(size.x, size.y) / 2f);
            painter.BeginPath();
            painter.MoveTo(origin + new Vector2(r, 0f));
            painter.LineTo(origin + new Vector2(size.x - r, 0f));
            painter.ArcTo(origin + new Vector2(size.x, 0f), origin + new Vector2(size.x, r), r);
            painter.LineTo(origin + new Vector2(size.x, size.y - r));
            painter.ArcTo(origin + size, origin + new Vector2(size.x - r, size.y), r);
            painter.LineTo(origin + new Vector2(r, size.y));
            painter.ArcTo(origin + new Vector2(0f, size.y), origin + new Vector2(0f, size.y - r), r);
            painter.LineTo(origin + new Vector2(0f, r));
            painter.ArcTo(origin, origin + new Vector2(r, 0f), r);
            painter.ClosePath();
        }

        internal static Vector2 Rotate(Vector2 point, Vector2 pivot, float degrees)
        {
            float radians = degrees * Mathf.Deg2Rad;
            Vector2 d = point - pivot;
            float cos = Mathf.Cos(radians);
            float sin = Mathf.Sin(radians);
            return pivot + new Vector2((d.x * cos) - (d.y * sin), (d.x * sin) + (d.y * cos));
        }

        internal static Color Hex(int rgb)
        {
            return new Color(((rgb >> 16) & 0xff) / 255f, ((rgb >> 8) & 0xff) / 255f, (rgb & 0xff) / 255f, 1f);
        }

        internal static string ColourName(byte colour)
        {
            string[] names = { "red", "pink", "yellow", "blue", "purple", "green", "orange", "cyan", "white", "brown" };
            return colour < names.Length ? names[colour] : "other";
        }
    }
}
