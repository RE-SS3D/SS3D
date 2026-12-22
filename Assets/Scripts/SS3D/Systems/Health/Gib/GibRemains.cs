#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using Coimbra;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Rendering.URP;
using SS3D.Systems.Inventory.Items;
using Unity.Profiling;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// What a gibbed body leaves on each machine (<see cref="HumanGibbing"/>): the body hidden at once, its blood standing
    /// in its shape and coming down (<see cref="BloodFall"/>), chunks of it that stick where they hit
    /// (<see cref="GibChunks"/>), a spray of drops that splat where they land, and blood on what stands round it
    /// (<see cref="GibSpatter"/>). The organs, intestines, limbs and pools of blood are the server's (networked items and
    /// floor liquid); this is only the look, so a player who joins later sees none of it. The newest
    /// <see cref="MostLying"/> stay; older ones are cleared.
    /// </summary>
    [AddComponentMenu("")]
    internal sealed class GibRemains : MonoBehaviour
    {
        private const int MostLying = 8;

        private static readonly List<GibRemains> Lying = new();

        /// <summary>
        /// Bursts the body: hides it (its items aside), stands its blood in its place, and throws its chunks and drops from
        /// inside the box at <paramref name="centre"/>, <paramref name="extents"/> to each side. <paramref name="seed"/> makes the burst
        /// the same on every machine, as far as physics lets it. <paramref name="share"/> is how big the body was next to a
        /// person's: fewer, smaller chunks and drops, and less spatter round it.
        /// </summary>
        public static void Burst(GameObject body, Vector3 centre, Vector3 extents, int seed, float share = 1f)
        {
            using ProfilerMarker.AutoScope scope = GibProfiling.Burst.Auto();
            GibVfxCatalog catalog = GibVfxCatalog.Instance;
            bool shown = catalog != null && UnityEngine.Application.isPlaying;
            Bounds whole = new(centre, extents * 2f);
            if (body != null)
            {
                if (shown)
                {
                    float blood = body.TryGetComponent(out HumanHealthController health) ? health.Snapshot.Pools.BloodVolumeRatio : 1f;
                    BloodFall.Add(catalog, body, whole, blood, Mathf.Repeat(seed * 0.137f, 61f));
                }

                Hide(body);
            }

            if (!shown)
            {
                return;
            }

            while (Lying.Count >= MostLying)
            {
                GibRemains oldest = Lying[0];
                Lying.RemoveAt(0);
                if (oldest != null)
                {
                    oldest.gameObject.Dispose(true);
                }
            }

            GameObject root = new("Gib Remains");
            GibRemains remains = root.AddComponent<GibRemains>();
            Lying.Add(remains);
            System.Random random = new(seed);
            float spread = Spread(share);
            Throw(catalog, whole, random, spread);
            GibChunks.Burst(catalog, whole, random, spread);
            GibSpatter.Spray(centre, catalog, body, spread);
        }

        /// <summary>
        /// What a body's size makes of a person's burst: the square root of its <paramref name="share"/>, so a rat (about 2%
        /// of a person) still throws a few pieces. 1 for a person.
        /// </summary>
        internal static float Spread(float share) => Mathf.Sqrt(Mathf.Clamp01(share));

        /// <summary>How many of a person's <paramref name="count"/> pieces a body with this <paramref name="spread"/> throws: one at least.</summary>
        internal static int Scaled(int count, float spread) => count <= 0 ? 0 : Mathf.Max(1, Mathf.CeilToInt(count * spread));

        /// <summary>Takes every gibbed body's remains away (a round's end).</summary>
        /// <summary>Removes every remain and the gib effects still running; returns how many remains there were.</summary>
        public static int ClearAll()
        {
            int count = Lying.Count;
            // A copy: outside play the remains go at once, and each takes itself off the list as it goes.
            foreach (GibRemains remains in Lying.ToArray())
            {
                if (remains != null)
                {
                    remains.gameObject.Dispose(true);
                }
            }

            Lying.Clear();
            BloodFall.Clear();
            BloodDrops.Clear();
            GibChunks.Clear();
            GibSpatter.Clear();
            return count;
        }

        internal static Vector3 OnSphere(System.Random random)
        {
            Vector3 point = InsideSphere(random);
            return point.sqrMagnitude > 1e-6f ? point.normalized : Vector3.up;
        }

        internal static Vector3 InsideSphere(System.Random random)
        {
            for (int tries = 0; tries < 16; tries++)
            {
                Vector3 point = new(Range(random, -1f, 1f), Range(random, -1f, 1f), Range(random, -1f, 1f));
                if (point.sqrMagnitude <= 1f)
                {
                    return point;
                }
            }

            return Vector3.zero;
        }

        internal static float Range(System.Random random, float min, float max)
        {
            return min + (float)random.NextDouble() * (max - min);
        }

        private static void Throw(GibVfxCatalog catalog, Bounds inside, System.Random random, float spread)
        {
            // The spray: outwards from all over the body, thrown up so it rains down around it.
            int drops = Scaled(catalog.BurstDrops, spread);
            for (int i = 0; i < drops; i++)
            {
                Vector3 from = inside.center + Vector3.Scale(InsideSphere(random), inside.extents);
                Vector3 outwards = OnSphere(random);
                outwards.y = Mathf.Abs(outwards.y) * 0.6f;
                Vector3 velocity = outwards.normalized * Range(random, catalog.DropSpeed.x, catalog.DropSpeed.y)
                                   + Vector3.up * (catalog.Lift * Range(random, 0.3f, 1f));
                // The drop's path is traced to a landing that ignores the ceiling, and the walls are lower: it mustn't clear them
                // or start over them and land on their tops.
                from = StationBounds.BelowWallTops(from);
                velocity = StationBounds.UnderWallTops(from, velocity, Physics.gravity);
                BloodDrops.Throw(from, velocity, Range(random, catalog.DropSize.x, catalog.DropSize.y));
            }
        }

        private void OnDestroy()
        {
            Lying.Remove(this);
        }

        // The body goes at once on every machine; what it carried stays to be thrown, and the server despawns it soon.
        private static void Hide(GameObject body)
        {
            foreach (Renderer renderer in body.GetComponentsInChildren<Renderer>())
            {
                if (renderer.GetComponentInParent<Item>() == null)
                {
                    RendererHiding.Set(renderer, RendererHiding.Reason.Gibbed, true);
                }
            }

            foreach (Collider collider in body.GetComponentsInChildren<Collider>())
            {
                if (collider.GetComponentInParent<Item>() == null)
                {
                    collider.enabled = false;
                }
            }
        }

        /// <summary>Play keeps no remains from the last session.</summary>
        [SessionReset(StateScope.Round)]
        private static int ResetStatics()
        {
            int found = Lying.Count;
            Lying.Clear();
            return found;
        }
    }
}
