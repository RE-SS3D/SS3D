#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Client: bodies wading through deep floor liquid push it about (liquids.md, Waves). A body's <c>BodySoles</c> adds it
    /// on every client. Once a frame the bodies standing in liquid, nearest the camera first, push the waves
    /// (<see cref="FloorLiquidWaves"/>) up ahead of them and down behind as they move, and the waves run on from there. A
    /// spill landing in deep liquid dents it (<see cref="Dent"/>). Nothing of it is sent: each client stirs its own water.
    /// </summary>
    public static class FloorLiquidStir
    {
        /// <summary>Bodies that push the water at once: past that, the nearest the camera.</summary>
        public const int MostBodies = 8;

        /// <summary>Metres the moving surface may stand over or under its mesh, for culling.</summary>
        internal const float MostRise = 0.2f;

        // Metres a pool stands over its film under which a body stirs nothing: a film isn't stirred.
        private const float LeastLevel = 0.02f;

        // How quickly a body's velocity follows how it moves, per second.
        private const float VelocityEase = 10f;

        private static readonly List<Stirrer> Stirrers = new();
        private static readonly List<Stirrer> Wading = new();
        private static readonly System.Comparison<Stirrer> NearestFirst = (a, b) => a.Away.CompareTo(b.Away);

        private sealed class Stirrer
        {
            public Transform Body;
            public Vector3 Last;

            /// <summary>The map it stood on last and where on it: a shuttle carries its liquid along with the body.</summary>
            public int MapId;
            public Vector3 OnMap;

            public Vector2 Velocity;
            public float Away;
        }

        /// <summary>Client: the water is stirred round <paramref name="body"/> while it wades.</summary>
        public static void Add(Transform body)
        {
            if (body == null || IndexOf(body) >= 0)
            {
                return;
            }

            MapPoint here = MapPoint.Under(body.position);
            Stirrers.Add(new Stirrer { Body = body, Last = body.position, MapId = here.Tile.MapId, OnMap = here.Position });
        }

        public static void Remove(Transform body)
        {
            int index = IndexOf(body);
            if (index >= 0)
            {
                Stirrers.RemoveAt(index);
            }
        }

        /// <summary>
        /// Client: something hit the liquid at <paramref name="at"/> (a spill's drops landing), so its surface dents there and
        /// the dent runs out as a wave, deeper the nearer <paramref name="strength"/> is to 1. Nothing where it is shallower
        /// than wading.
        /// </summary>
        public static void Dent(Vector3 at, float strength)
        {
            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            if (catalog != null && strength > 0f && FloorLiquidView.LevelAt(at, catalog) >= LeastLevel)
            {
                FloorLiquidWaves.Drop(at, strength);
            }
        }

        internal static void Tick(float deltaTime)
        {
            Wading.Clear();
            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            if (catalog != null && deltaTime > 0f && FloorLiquidView.HasAny)
            {
                Follow(catalog, deltaTime);
            }

            Wading.Sort(NearestFirst);
            for (int i = 0; i < Wading.Count && i < MostBodies; i++)
            {
                FloorLiquidWaves.Push(Wading[i].Last, Wading[i].Velocity);
            }

            FloorLiquidWaves.Tick(deltaTime, Wading.Count > 0 ? Wading[0].Last : null);
        }

        private static void Follow(FloorLiquidCatalog catalog, float deltaTime)
        {
            Camera camera = Camera.main;
            Vector3 eye = camera != null ? camera.transform.position : Vector3.zero;
            float ease = 1f - Mathf.Exp(-VelocityEase * deltaTime);
            for (int i = Stirrers.Count - 1; i >= 0; i--)
            {
                Stirrer stirrer = Stirrers[i];
                if (stirrer.Body == null)
                {
                    Stirrers.RemoveAt(i);
                    continue;
                }

                Vector3 at = stirrer.Body.position;
                MapPoint here = MapPoint.Under(at);
                Vector3 moved = here.Tile.MapId == stirrer.MapId ? here.Position - stirrer.OnMap : Vector3.zero;
                (stirrer.Last, stirrer.MapId, stirrer.OnMap) = (at, here.Tile.MapId, here.Position);

                // Put somewhere else (a respawn, a teleport) it didn't wade there.
                Vector2 flat = moved.sqrMagnitude < 1f ? new Vector2(moved.x, moved.z) / deltaTime : Vector2.zero;
                stirrer.Velocity = Vector2.Lerp(stirrer.Velocity, flat, ease);
                if (FloorLiquidView.LevelAt(at, catalog) < LeastLevel)
                {
                    continue;
                }

                stirrer.Away = (at - eye).sqrMagnitude;
                Wading.Add(stirrer);
            }
        }

        private static int IndexOf(Transform body)
        {
            for (int i = 0; i < Stirrers.Count; i++)
            {
                if (Stirrers[i].Body == body)
                {
                    return i;
                }
            }

            return -1;
        }

        [SessionReset(StateScope.Round)]
        private static int ResetStatics()
        {
            int found = Stirrers.Count + Wading.Count;
            Stirrers.Clear();
            Wading.Clear();
            return found;
        }
    }
}
