using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FishNet;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Entities;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:pipe-rupture (overpressure.plan.md): a remote client sees an underfloor pipe strain and burst,
    /// and a client that joins afterwards sees it torn open with its floor tile gone.
    /// </summary>
    public sealed class PipeRuptureAutomation : IRemoteProofSteps
    {
        private const string PipeAsset = "AtmosPipesMixed";
        private const TileLayer PipeLayer = TileLayer.PipeMiddle;

        /// <summary>Twice the rating: ten seconds from sound to burst.</summary>
        private const float FillKpa = 2f * PipeStress.RatingKpa;

        /// <summary>How long a client waits for a stage: the strain takes ten seconds to burst the pipe.</summary>
        private const float StageSeconds = 20f;

        /// <summary>Server: the pipe <c>place_pipe</c> laid.</summary>
        private static PlacedTileObject Placed;

        public bool Handles(string opcode) => opcode is "place_pipe" or "overfill_pipe" or "assert_pipe";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds)
        {
            return opcode switch
            {
                "place_pipe" => Place(),
                "overfill_pipe" => Overfill(timeoutSeconds),
                "assert_pipe" => AssertPipe(args.Length == 1 ? args[0] : string.Empty),
                _ => throw new InvalidOperationException($"PipeRuptureAutomation has no step {opcode}"),
            };
        }

        /// <summary>Server: lays one pipe under the nearest floor tile to the host's body that has none on its layer.</summary>
        private static IEnumerator Place()
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity body))
                throw new InvalidOperationException("place_pipe: the host has no body");

            Placed = null;
            Vector3 origin = body.transform.position;
            for (int ring = 1; ring <= 4 && Placed == null; ring++)
            {
                for (int x = -ring; x <= ring && Placed == null; x++)
                {
                    for (int z = -ring; z <= ring && Placed == null; z++)
                    {
                        Vector3 at = new(Mathf.Round(origin.x) + x, 0f, Mathf.Round(origin.z) + z);
                        if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) == ring && IsFree(tiles.CurrentMap, at))
                            Placed = Lay(tiles, at);
                    }
                }
            }

            if (Placed == null)
                throw new InvalidOperationException("place_pipe: no free floor tile within 4 of the host's body");

            TestSignal.Emit(Placed, "PipePlaced", Placed.transform.position.ToString());
            yield return null;
        }

        /// <summary>Server: once a remote client is there, fills the pipe to twice what it holds.</summary>
        private static IEnumerator Overfill(float timeoutSeconds)
        {
            if (Placed == null)
                throw new InvalidOperationException("overfill_pipe: run place_pipe first");

            yield return Wait(() => InstanceFinder.ServerManager.Clients.Values.Any(connection => !connection.IsLocalClient), timeoutSeconds,
                "overfill_pipe: a remote client");
            if (SubSystems.Get<AtmosSubSystem>().PipeFaultSync.DebugFill(
                    new TileCoord(Placed.MapId, Placed.WorldOrigin), AtmosConstants.Nitrogen, FillKpa) == 0)
            {
                throw new InvalidOperationException("overfill_pipe: the pipe has no line");
            }

            TestSignal.Emit(Placed, "PipeOverfilled", $"{FillKpa:0} kPa");
        }

        /// <summary>Client: some pipe shows <c>straining</c>, or <c>ruptured</c>: torn ends drawn and no floor tile over it.</summary>
        private static IEnumerator AssertPipe(string state)
        {
            Func<RupturablePipe, bool> shown = state switch
            {
                "straining" => pipe => pipe.Stage == PipeFaultStage.Straining && pipe.IsLoopRunning,
                "ruptured" => pipe => pipe.IsRuptured && pipe.GetComponent<MeshFilter>().sharedMesh.name.Contains("Broken") && !HasFloor(pipe),
                _ => throw new InvalidOperationException($"assert_pipe takes straining or ruptured, not {state}"),
            };

            RupturablePipe seen = null;
            yield return Wait(() => (seen = Pipes().FirstOrDefault(shown)) != null, StageSeconds, $"assert_pipe {state}; {Describe()}");
            TestSignal.Emit(seen, "PipeSeen", $"{state} at {seen.transform.position}");
        }

        private static string Describe() =>
            $"{SubSystems.Get<AtmosSubSystem>().SyncedPipeFaults.Count} synced faults, "
            + string.Join("; ", Pipes().Where(pipe => pipe.Stage != PipeFaultStage.None).Select(pipe => $"{pipe.Stage} floor {HasFloor(pipe)}"));

        private static IEnumerable<RupturablePipe> Pipes() =>
            InstanceFinder.ClientManager.Objects.Spawned.Values
                .Select(spawned => spawned != null ? spawned.GetComponent<RupturablePipe>() : null)
                .Where(pipe => pipe != null);

        private static bool HasFloor(Component pipe) =>
            TryGetPlaced(SubSystems.Get<TileSubSystem>().CurrentMap, TileLayer.Turf, pipe.transform.position, out _);

        private static bool IsFree(TileMap map, Vector3 at) =>
            TryGetPlaced(map, TileLayer.Turf, at, out PlacedTileObject turf)
            && turf.GenericType == TileObjectGenericType.Floor
            && !TryGetPlaced(map, PipeLayer, at, out _);

        private static bool TryGetPlaced(TileMap map, TileLayer layer, Vector3 at, out PlacedTileObject placed)
        {
            placed = null;
            return map.TryGetTileLocation(layer, at, out ITileLocation location) && location.TryGetPlacedObject(out placed) && placed != null;
        }

        private static PlacedTileObject Lay(TileSubSystem tiles, Vector3 at)
        {
            PlaceResult result = tiles.Construction.TryPlaceTile(
                (TileObjectSo)tiles.GetAsset(PipeAsset), at, Direction.North, replaceExisting: false, skipBuildCheck: true);
            return result.Success && result.Instance != null ? result.Instance.GetComponent<PlacedTileObject>() : null;
        }

        private static IEnumerator Wait(Func<bool> condition, float timeoutSeconds, string label)
        {
            float start = Time.time;
            while (!condition())
            {
                if (Time.time - start > timeoutSeconds)
                    throw new TimeoutException($"Timed out after {timeoutSeconds}s waiting for {label}");
                yield return null;
            }
        }
    }
}
