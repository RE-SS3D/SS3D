#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Server: the blood a burst body leaves on the floor, three pools of it (<see cref="FloorLiquidSubSystem"/>), each
    /// poured as the blood each client sees falling in the body's shape (<see cref="BloodFall"/>) comes down.
    /// </summary>
    internal static class GibPools
    {
        private static readonly List<Pool> Falling = new();

        private readonly struct Pool
        {
            public Pool(float when, Vector3 at, float litres)
            {
                When = when;
                At = at;
                Litres = litres;
            }

            public float When { get; }

            public Vector3 At { get; }

            public float Litres { get; }
        }

        /// <summary>
        /// Server: the blood left in a body that filled <paramref name="whole"/>, of which <paramref name="bloodShare"/> is
        /// how much of a whole body's: the biggest pool where it stood, and two thrown off roughly opposite ways, each
        /// stopped short of a wall in its way. The floor liquid spreads them from there.
        /// </summary>
        public static void Add(Bounds whole, float bloodShare, System.Random random)
        {
            GibVfxCatalog catalog = GibVfxCatalog.Instance;
            if (catalog == null)
            {
                return;
            }

            Vector3 feet = new(whole.center.x, whole.min.y + 0.1f, whole.center.z);
            Falling.Add(new Pool(Time.time + catalog.PoolDelay.x, feet, catalog.PoolLitres.x * bloodShare));

            float turn = GibRemains.Range(random, 0f, 360f);
            for (int pool = 1; pool < 3; pool++)
            {
                float angle = (turn + pool * 180f + GibRemains.Range(random, -50f, 50f)) * Mathf.Deg2Rad;
                Vector3 way = new(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                float reach = GibRemains.Range(random, catalog.PoolReach.x, catalog.PoolReach.y);
                Vector3 low = feet + Vector3.up * 0.2f;
                if (FloorLiquidGround.RaycastSolid(low, way, reach, out RaycastHit wall))
                {
                    reach = Mathf.Max(wall.distance - 0.15f, 0f);
                }

                Falling.Add(new Pool(Time.time + catalog.PoolDelay.y, feet + way * reach, catalog.PoolLitres[pool] * bloodShare));
            }
        }

        /// <summary>Once a frame, from <see cref="GibRunner"/>: pours what has come down.</summary>
        public static void Tick()
        {
            if (Falling.Count == 0)
            {
                return;
            }

            if (!SubSystems.TryGet(out FloorLiquidSubSystem liquids) || !liquids.IsServerInitialized)
            {
                // The server stopped with some still to come.
                Falling.Clear();
                return;
            }

            for (int i = Falling.Count - 1; i >= 0; i--)
            {
                Pool pool = Falling[i];
                if (Time.time >= pool.When)
                {
                    liquids.Moves.Pour(pool.At, MatterSite.External(MatterAccount.Metabolism), CoreReagents.Blood, pool.Litres,
                        FloorLiquidTileHeat.BodyKelvin);
                    Falling.RemoveAt(i);
                }
            }
        }

        /// <summary>Server: pours none of what is still to come (a round's end, as its floors are dried).</summary>
        public static void Clear() => Falling.Clear();

        [SessionReset(StateScope.Domain)]
        private static int ResetStatics()
        {
            Clear();
            return 0;
        }
    }
}
