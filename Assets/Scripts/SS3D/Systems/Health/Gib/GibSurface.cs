#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Moves what a gib leaves on a surface (a stuck chunk, a splat) from where the physics hit met it to where the model
    /// is drawn. A collider need not match its model: a wall collides as its whole 1 m tile, and its face is drawn 0.22 m
    /// from the tile's middle, so a piece stuck at the collider's face floats 28 cm off the wall; furniture's boxes stand
    /// off their models too. The drawn surface is found cheaply: a short ray back into the thing meets the bounding box of
    /// each of its meshes (in the mesh's own space, so a turned or squashed thing is right), and the nearest face is taken.
    /// No mesh is read and nothing is drawn: <c>BulletHoleSurface</c>'s exact GPU probe answers a frame or more later
    /// and would cost a draw and a readback for each of a body's 44 chunks. A model that isn't a box (a chair) still
    /// floats a little off its curves, never more than before.
    /// </summary>
    public static class GibSurface
    {
        // Metres out from the hit the look starts, so a box face that is the hit's own is still entered.
        private const float Start = 0.02f;

        // The furthest a surface is taken back from the collider's, and the furthest the look goes (a wall's is 0.28 m).
        private const float MostBack = 0.4f;
        private const float Reach = MostBack + Start;

        // Less than this is the collider's own face: left alone.
        private const float Noticed = 0.005f;

        private const int MostRenderers = 64;

        private static readonly List<MeshRenderer> Renderers = new();

        /// <summary>
        /// Where, on the thing <paramref name="collider"/> belongs to, the surface drawn there lies: <paramref name="point"/>
        /// (a hit on the collider, facing <paramref name="normal"/>) taken back into the thing, or left where it is when no
        /// drawn mesh lies behind it or the model stands out of its collider.
        /// </summary>
        public static Vector3 Seen(Vector3 point, Vector3 normal, Collider collider)
        {
            if (collider == null || normal.sqrMagnitude < 0.5f)
            {
                return point;
            }

            PlacedTileObject placed = collider.GetComponentInParent<PlacedTileObject>();
            (placed != null ? placed.transform : collider.transform).GetComponentsInChildren(false, Renderers);

            Vector3 origin = point + (normal * Start);
            Vector3 way = -normal;
            float nearest = float.PositiveInfinity;
            int looked = Mathf.Min(Renderers.Count, MostRenderers);
            for (int i = 0; i < looked; i++)
            {
                MeshRenderer renderer = Renderers[i];
                if (renderer.enabled && !renderer.forceRenderingOff
                    && BoxEntry(origin, way, renderer.worldToLocalMatrix, renderer.localBounds, out float entry))
                {
                    nearest = Mathf.Min(nearest, entry);
                }
            }

            Renderers.Clear();
            float back = nearest - Start;
            return back > Noticed && nearest <= Reach ? point + (way * back) : point;
        }

        /// <summary>
        /// How far along a ray (<paramref name="direction"/> a unit vector, in the world) it enters a box: <paramref name="bounds"/>
        /// in the space <paramref name="worldToLocal"/> leads to. 0 when it starts inside, and false when it never does.
        /// </summary>
        public static bool BoxEntry(Vector3 origin, Vector3 direction, Matrix4x4 worldToLocal, Bounds bounds, out float entry)
        {
            Vector3 from = worldToLocal.MultiplyPoint3x4(origin) - bounds.center;
            // Not a unit vector once the mesh is scaled: the distances along it stay the world's.
            Vector3 along = worldToLocal.MultiplyVector(direction);
            Vector3 half = bounds.extents;

            float near = 0f;
            float far = float.PositiveInfinity;
            for (int axis = 0; axis < 3; axis++)
            {
                if (Mathf.Abs(along[axis]) < 1e-8f)
                {
                    if (Mathf.Abs(from[axis]) > half[axis])
                    {
                        entry = 0f;
                        return false;
                    }

                    continue;
                }

                float a = (-half[axis] - from[axis]) / along[axis];
                float b = (half[axis] - from[axis]) / along[axis];
                near = Mathf.Max(near, Mathf.Min(a, b));
                far = Mathf.Min(far, Mathf.Max(a, b));
            }

            entry = near;
            return near <= far;
        }
    }
}
