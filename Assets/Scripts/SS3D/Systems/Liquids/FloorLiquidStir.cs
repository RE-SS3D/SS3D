using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Client: bodies wading through deep floor liquid push it about (liquids.md, Stirring). A body's <c>BodySoles</c> adds
    /// it on every client. Once a frame the bodies standing in liquid, nearest the camera first, go to the liquid shader as
    /// globals (<c>StationLiquid.shader</c>), which lifts a bow wave ahead of each moving one and a trough behind it; and as
    /// each goes it leaves rings behind it that spread and fade. Nothing of it is sent: each client stirs its own water.
    /// </summary>
    public static class FloorLiquidStir
    {
        /// <summary>Bodies the water is stirred round at once: past that, the nearest the camera.</summary>
        public const int MostBodies = 8;

        /// <summary>Rings spreading at once: a new one takes the oldest's place.</summary>
        public const int MostRings = 24;

        /// <summary>Metres the stirred surface may stand over or under its mesh, for culling.</summary>
        internal const float MostRise = 0.2f;

        // Metres a body goes between the rings it leaves.
        private const float RingEvery = 0.4f;

        // Metres a pool stands over its film under which a body stirs nothing: a film isn't stirred.
        private const float LeastLevel = 0.02f;

        // How quickly a body's velocity follows how it moves, per second, and the speed of its strongest rings.
        private const float VelocityEase = 10f;
        private const float FullSpeed = 2f;

        // Seconds a ring is still sent for after it began: longer than the shader's longest.
        private const float RingsLast = 4f;

        private static readonly int BodiesId = Shader.PropertyToID("_LiquidStirBodies");
        private static readonly int RingsId = Shader.PropertyToID("_LiquidStirRings");

        private static readonly List<Stirrer> Stirrers = new();
        private static readonly List<Stirrer> Wading = new();
        private static readonly Vector4[] Bodies = new Vector4[MostBodies];
        private static readonly Vector4[] Rings = new Vector4[MostRings];
        private static readonly System.Comparison<Stirrer> NearestFirst = (a, b) => a.Away.CompareTo(b.Away);
        private static int NextRing;
        private static float LastRing = float.NegativeInfinity;
        private static bool IsSent;

        private sealed class Stirrer
        {
            public Transform Body;
            public Vector3 Last;
            public Vector2 Velocity;
            public float SinceRing;
            public float Away;
        }

        /// <summary>Client: the water is stirred round <paramref name="body"/> while it wades.</summary>
        public static void Add(Transform body)
        {
            if (body == null || IndexOf(body) >= 0)
            {
                return;
            }

            Stirrers.Add(new Stirrer { Body = body, Last = body.position });
        }

        public static void Remove(Transform body)
        {
            int index = IndexOf(body);
            if (index >= 0)
            {
                Stirrers.RemoveAt(index);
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

            bool ringsLast = Time.timeSinceLevelLoad - LastRing < RingsLast;
            if (Wading.Count == 0 && !ringsLast)
            {
                if (IsSent)
                {
                    System.Array.Clear(Bodies, 0, MostBodies);
                    System.Array.Clear(Rings, 0, MostRings);
                    Send();
                    IsSent = false;
                }

                return;
            }

            Wading.Sort(NearestFirst);
            for (int i = 0; i < MostBodies; i++)
            {
                if (i < Wading.Count)
                {
                    Stirrer stirrer = Wading[i];
                    Bodies[i] = new Vector4(stirrer.Last.x, stirrer.Velocity.x, stirrer.Last.z, stirrer.Velocity.y);
                }
                else
                {
                    Bodies[i] = Vector4.zero;
                }
            }

            Send();
            IsSent = true;
        }

        private static void Follow(FloorLiquidCatalog catalog, float deltaTime)
        {
            Camera camera = Camera.main;
            Vector3 eye = camera != null ? camera.transform.position : Vector3.zero;
            float now = Time.timeSinceLevelLoad;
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
                Vector3 moved = at - stirrer.Last;
                stirrer.Last = at;

                // Put somewhere else (a respawn, a teleport) it didn't wade there.
                Vector2 flat = moved.sqrMagnitude < 1f ? new Vector2(moved.x, moved.z) / deltaTime : Vector2.zero;
                stirrer.Velocity = Vector2.Lerp(stirrer.Velocity, flat, ease);
                if (FloorLiquidView.LevelAt(at, catalog) < LeastLevel)
                {
                    stirrer.SinceRing = 0f;
                    continue;
                }

                float speed = stirrer.Velocity.magnitude;
                stirrer.SinceRing += speed * deltaTime;
                if (stirrer.SinceRing >= RingEvery)
                {
                    stirrer.SinceRing = 0f;
                    Rings[NextRing] = new Vector4(at.x, at.z, now, Mathf.Clamp01(speed / FullSpeed));
                    NextRing = (NextRing + 1) % MostRings;
                    LastRing = now;
                }

                stirrer.Away = (at - eye).sqrMagnitude;
                Wading.Add(stirrer);
            }
        }

        private static void Send()
        {
            Shader.SetGlobalVectorArray(BodiesId, Bodies);
            Shader.SetGlobalVectorArray(RingsId, Rings);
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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Stirrers.Clear();
            Wading.Clear();
            System.Array.Clear(Bodies, 0, MostBodies);
            System.Array.Clear(Rings, 0, MostRings);
            NextRing = 0;
            LastRing = float.NegativeInfinity;
            IsSent = false;
        }
    }
}
