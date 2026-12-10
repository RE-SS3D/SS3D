using System;
using System.Collections;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Health;
using SS3D.Systems.Liquids;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:gib: the server gibs a dummy beside a remote body; that client checks it draws the blood on
    /// the floor, live and again after reconnecting, and that a breach's wind then drives it away.
    /// </summary>
    public static class GibAutomation
    {
        private const float BesideMetres = 1.6f;

        // Metres per second of running blood that is plainly the wind's doing.
        private const float BlownRun = 0.2f;

        public static bool Handles(string opcode) => opcode is "gib_beside_client" or "assert_gib_seen" or "assert_blood_blown";

        public static IEnumerator Run(string opcode, float timeoutSeconds)
        {
            switch (opcode)
            {
                case "gib_beside_client":
                    yield return GibBesideClient(timeoutSeconds);
                    break;
                case "assert_gib_seen":
                    yield return Wait(() => FloorLiquidView.DrawnChunks > 0 && FloorLiquidView.ShownLitres > 1f, timeoutSeconds, "assert_gib_seen floor blood");
                    TestSignal.Emit(nameof(GibAutomation), "GibSeen",
                        $"litres={FloorLiquidView.ShownLitres:F2} tiles={FloorLiquidView.WetTiles} drawn={FloorLiquidView.DrawnChunks}");
                    break;
                case "assert_blood_blown":
                    yield return AssertBloodBlown(timeoutSeconds);
                    break;
                default:
                    throw new InvalidOperationException($"GibAutomation has no step {opcode}");
            }
        }

        /// <summary>Server: spawns a dummy on open floor beside the first remote body, and gibs it once it stands.</summary>
        private static IEnumerator GibBesideClient(float timeoutSeconds)
        {
            Entity remote = null;
            foreach (Entity body in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
            {
                if (body != null && !body.IsOwner)
                {
                    remote = body;
                    break;
                }
            }

            if (remote == null)
            {
                throw new InvalidOperationException("gib_beside_client: no remote body");
            }

            Entity dummy = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(OpenFloorBeside(remote.transform.position), Quaternion.identity);
            HumanHealthController health = dummy.GetComponent<HumanHealthController>();
            yield return Wait(() => health.IsServerInitialized, timeoutSeconds, "gib_beside_client dummy");
            yield return new WaitForSeconds(1f);
            if (!HumanGibbing.TryServerGib(health, out string refusal))
            {
                throw new InvalidOperationException($"gib_beside_client: {refusal}");
            }

            TestSignal.Emit(nameof(GibAutomation), "Gibbed", dummy.transform.position.ToString());
        }

        // Away from +X first, where breach_beside_client opens its hole.
        private static Vector3 OpenFloorBeside(Vector3 position)
        {
            ITileQueryService query = SubSystems.Get<TileSubSystem>().QueryService;
            foreach (Vector3 side in new[] { Vector3.left, Vector3.forward, Vector3.back, Vector3.right })
            {
                Vector3 at = position + side * BesideMetres;
                if (query.TryGetOccupancy(query.WorldToTile(at), out TileOccupancy tile) && tile.HasPlenum && !tile.HasWall)
                {
                    return at;
                }
            }

            return position;
        }

        /// <summary>Client: the floor blood is seen to run, and a good part of it leaves.</summary>
        private static IEnumerator AssertBloodBlown(float timeoutSeconds)
        {
            float before = FloorLiquidView.ShownLitres;
            float fastest = 0f;
            yield return Wait(
                () =>
                {
                    fastest = Mathf.Max(fastest, FloorLiquidView.FastestRun);
                    return fastest >= BlownRun && FloorLiquidView.ShownLitres < before * 0.7f;
                },
                timeoutSeconds,
                "assert_blood_blown");
            TestSignal.Emit(nameof(GibAutomation), "BloodBlown", $"litres={before:F2}->{FloorLiquidView.ShownLitres:F2} run={fastest:F2}");
        }

        private static IEnumerator Wait(Func<bool> condition, float timeoutSeconds, string label)
        {
            float startTime = Time.time;
            while (!condition())
            {
                if (Time.time - startTime > timeoutSeconds)
                    throw new TimeoutException($"Timed out after {timeoutSeconds}s waiting for {label}");
                yield return null;
            }
        }
    }
}
