using System;
using System.Collections;
using System.Linq;
using FishNet;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Entities;
using SS3D.Systems.Health;
using SS3D.Systems.Supermatter;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Steps for mppm:supermatter (supermatter-engine.plan.md, todo <c>scenarios</c>): a remote client sees the crystal
    /// glow and arc, sees the delamination countdown, and its own body takes the burn of an emitter beam.
    /// </summary>
    public sealed class SupermatterAutomation : IRemoteProofSteps
    {
        private const string CrystalAsset = "SupermatterCrystal";
        private const string CoilAsset = "TeslaCoil";
        private const string EmitterAsset = "Emitter";

        /// <summary>Internal energy that keeps the crystal arcing for the scenario (MeV; a working engine runs ~1–3k).</summary>
        private const float ScenarioPower = 2000f;

        /// <summary>CO₂ poured on the crystal's tile: its heat power generation is 1, and it doesn't burn.</summary>
        private const float GlowMoles = 4000f;

        /// <summary>How long a client gives synced state or RPCs to arrive (seconds).</summary>
        private const float SettleSeconds = 10f;

        /// <summary>Server: the crystal <c>place_supermatter</c> put down.</summary>
        private static SupermatterCrystal Placed;

        public bool Handles(string opcode) => opcode is "place_supermatter" or "power_supermatter" or "damage_supermatter"
            or "heal_supermatter" or "fire_emitter_at_client" or "assert_supermatter" or "assert_beam_burn";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "place_supermatter" => Place(timeoutSeconds),
            "power_supermatter" => Power(timeoutSeconds),
            "damage_supermatter" => Damage(SupermatterConstants.ExplosionPoint + 1f),
            "heal_supermatter" => Damage(0f),
            "fire_emitter_at_client" => FireAtClient(),
            "assert_supermatter" => AssertCrystal(args.Length == 1 ? args[0] : string.Empty),
            "assert_beam_burn" => AssertBeamBurn(),
            _ => throw new InvalidOperationException($"SupermatterAutomation has no step {opcode}"),
        };

        /// <summary>Server: a crystal three tiles from the host's body with a tesla coil beside it, once a remote client is in.</summary>
        private static IEnumerator Place(float timeoutSeconds)
        {
            yield return Wait(() => RemoteBody() != null, timeoutSeconds, "place_supermatter: a remote body");
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            Vector3 origin = Snap(HostBody().transform.position);
            Placed = null;
            foreach (Vector3 step in new[] { Vector3.forward, Vector3.right, Vector3.back, Vector3.left })
            {
                if (TryPlace(tiles, CrystalAsset, origin + (step * 3f), Direction.North, out GameObject crystal))
                {
                    Placed = crystal.GetComponent<SupermatterCrystal>();
                    if (!TryPlace(tiles, CoilAsset, origin + (step * 5f), Direction.North, out _)
                        && !TryPlace(tiles, CoilAsset, origin + (step * 3f) + Vector3.Cross(step, Vector3.up) * 2f, Direction.North, out _))
                        throw new InvalidOperationException("place_supermatter: no tile for the tesla coil near the crystal");
                    break;
                }
            }

            if (Placed == null)
                throw new InvalidOperationException("place_supermatter: no free tile three from the host's body");

            TestSignal.Emit(Placed, "SupermatterPlaced", Placed.transform.position.ToString());
        }

        /// <summary>
        /// Server: holds the crystal at a working engine's power and keeps CO₂ on its tile, so it glows and arcs to the
        /// coil for the rest of the scenario; returns once the server sees both.
        /// </summary>
        private static IEnumerator Power(float timeoutSeconds)
        {
            SupermatterCrystal crystal = RequirePlaced("power_supermatter");
            int arcs = 0;
            crystal.ArcsDrawn += () => arcs++;
            crystal.StartCoroutine(Hold(crystal));
            float start = Time.time;
            while (!crystal.IsGlowing || arcs == 0)
            {
                if (Time.time - start > timeoutSeconds)
                {
                    SupermatterModel model = crystal.Model;
                    throw new TimeoutException($"power_supermatter: after {timeoutSeconds}s the server's crystal shows glow {crystal.IsGlowing}, "
                        + $"{arcs} arc draws, status {model.Status}, power {model.InternalEnergy:F0} MeV, heat power {model.Gas.HeatPowerGeneration:F2}, "
                        + $"gas {model.Gas.TotalMoles:F1} mol at {crystal.Coord.Grid}");
                }

                yield return null;
            }

            TestSignal.Emit(crystal, "SupermatterPowered", crystal.Model.InternalEnergy.ToString("F0"));
        }

        private static IEnumerator Hold(SupermatterCrystal crystal)
        {
            AtmosSubSystem atmos = SubSystems.Get<AtmosSubSystem>();
            float nextGas = 0f;
            while (crystal != null)
            {
                SupermatterModel model = crystal.Model;
                if (model.InternalEnergy < ScenarioPower)
                    model.AddExternalPower(ScenarioPower - model.InternalEnergy);
                if (Time.time >= nextGas && model.Gas.HeatPowerGeneration <= SupermatterVisuals.GlowHeatPower + 0.1f)
                {
                    atmos.DebugAddGas(crystal.Coord, AtmosConstants.CarbonDioxide, GlowMoles);
                    nextGas = Time.time + 1f;
                }

                yield return null;
            }
        }

        /// <summary>Server: sets the crystal's damage, past the explosion point to start the countdown or 0 to abort it.</summary>
        private static IEnumerator Damage(float damage)
        {
            SupermatterCrystal crystal = RequirePlaced(damage > 0f ? "damage_supermatter" : "heal_supermatter");
            crystal.Model.Damage = damage;
            yield return null;
        }

        /// <summary>
        /// Server: puts an emitter within three tiles of the remote body, turned onto it, and fires one beam; the beam
        /// must end in that body and burn it.
        /// </summary>
        private static IEnumerator FireAtClient()
        {
            Entity body = RemoteBody();
            if (body == null)
                throw new InvalidOperationException("fire_emitter_at_client: no remote body");

            HumanHealthController health = body.GetComponent<HumanHealthController>();
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            Vector3 target = Snap(body.transform.position);
            EmitterController emitter = null;
            foreach (int distance in new[] { 2, 3, 1 })
            {
                for (int dx = -distance; dx <= distance && emitter == null; dx++)
                {
                    for (int dz = -distance; dz <= distance && emitter == null; dz++)
                    {
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != distance)
                            continue;

                        // Skip a tile where something else (the host's own body, a wall) stands between the muzzle and the client.
                        Vector3 tile = target + new Vector3(dx, 0f, dz);
                        if (ClearShot(tile, body, health) && TryPlace(tiles, EmitterAsset, tile, Direction.North, out GameObject placed))
                            emitter = placed.GetComponent<EmitterController>();
                    }
                }

                if (emitter != null)
                    break;
            }

            if (emitter == null)
                throw new InvalidOperationException("fire_emitter_at_client: no free tile within three of the remote body with a clear shot at it");

            // The body rarely stands on its tile's centre line: turn the emitter onto it, as a free-rotated machine can be.
            Vector3 toBody = body.transform.position - emitter.transform.position;
            toBody.y = 0f;
            emitter.transform.rotation = Quaternion.LookRotation(toBody.normalized, Vector3.up);
            yield return null;
            Physics.SyncTransforms();
            float burnBefore = health.Snapshot.WorstZoneBurn;
            EmitterBeamHit hit = emitter.ServerFire();
            if (hit.Kind != EmitterBeamHitKind.Living || hit.Health != health)
            {
                string along = string.Join(", ", Physics.RaycastAll(emitter.transform.TransformPoint(EmitterController.MuzzleOffset),
                        emitter.transform.forward, 4f)
                    .OrderBy(h => h.distance)
                    .Select(h => $"{h.collider.name}@{h.distance:F2}"));
                throw new InvalidOperationException($"fire_emitter_at_client: the beam ended in {hit.Kind} at {hit.Point}, not the remote body "
                    + $"at {body.transform.position}; along it: {along}");
            }

            yield return null;
            Debug.Log($"[SupermatterAutomation] beam hit the remote body's {hit.Zone}: worst burn {burnBefore:F1} -> {health.Snapshot.WorstZoneBurn:F1}");
            TestSignal.Emit(emitter, "EmitterFired", hit.Zone.ToString());
        }

        /// <summary>
        /// Client: the crystal shows <paramref name="state"/> within <see cref="SettleSeconds"/>. <c>glowing</c>: the synced
        /// glow. <c>arcing</c>: an arc RPC draws. <c>countdown</c>: a deadline is set. <c>calm</c>: no deadline.
        /// </summary>
        private static IEnumerator AssertCrystal(string state)
        {
            SupermatterCrystal crystal = null;
            yield return Wait(() => (crystal = ClientCrystal()) != null, SettleSeconds, $"assert_supermatter {state}: the crystal");

            int arcs = 0;
            void Count() => arcs++;
            crystal.ArcsDrawn += Count;
            try
            {
                Func<bool> shown = state switch
                {
                    "glowing" => () => crystal.IsGlowing,
                    "arcing" => () => arcs > 0,
                    "countdown" => () => crystal.CountdownDeadline > 0d,
                    "calm" => () => crystal.CountdownDeadline == 0d,
                    _ => throw new InvalidOperationException($"assert_supermatter takes glowing, arcing, countdown or calm, not {state}"),
                };

                yield return Wait(shown, SettleSeconds,
                    $"assert_supermatter {state} (glow {crystal.IsGlowing}, arcs {arcs}, deadline {crystal.CountdownDeadline:F1}, status {crystal.Status})");
            }
            finally
            {
                crystal.ArcsDrawn -= Count;
            }

            TestSignal.Emit(crystal, "SupermatterSeen", state);
        }

        /// <summary>Client: its own body's synced snapshot shows burn damage.</summary>
        private static IEnumerator AssertBeamBurn()
        {
            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity body))
                throw new InvalidOperationException("assert_beam_burn: no owned body");

            HumanHealthController health = body.GetComponent<HumanHealthController>();
            yield return Wait(() => health.Snapshot.WorstZoneBurn > 0f, SettleSeconds, "assert_beam_burn: burn on the client's own body");
            TestSignal.Emit(body, "BeamBurnSeen", health.Snapshot.WorstZoneBurn.ToString("F1"));
        }

        /// <summary>Whether a beam from an emitter on <paramref name="tile"/>, turned onto the body, would reach it first.</summary>
        private static bool ClearShot(Vector3 tile, Entity body, HumanHealthController health)
        {
            Vector3 muzzle = tile + (Vector3.up * EmitterController.MuzzleOffset.y);
            Vector3 aim = body.transform.position + (Vector3.up * EmitterController.MuzzleOffset.y) - muzzle;
            aim.y = 0f;
            return Physics.Raycast(muzzle, aim.normalized, out RaycastHit hit, aim.magnitude + 1f, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore)
                && hit.collider.GetComponentInParent<HumanHealthController>() == health;
        }

        private static bool TryPlace(TileSubSystem tiles, string asset, Vector3 position, Direction facing, out GameObject placed)
        {
            if (tiles.GetAsset(asset) is not TileObjectSo so)
                throw new InvalidOperationException($"no tile object {asset}");

            PlaceResult result = tiles.Construction.TryPlaceTile(so, position, facing, replaceExisting: false, skipBuildCheck: false);
            placed = result.Success && result.Instance != null ? result.Instance : null;
            return placed != null;
        }

        private static Vector3 Snap(Vector3 position) => new(Mathf.Round(position.x), 0f, Mathf.Round(position.z));

        private static SupermatterCrystal ClientCrystal() =>
            InstanceFinder.ClientManager.Objects.Spawned.Values
                .Select(spawned => spawned != null ? spawned.GetComponent<SupermatterCrystal>() : null)
                .FirstOrDefault(crystal => crystal != null);

        private static SupermatterCrystal RequirePlaced(string opcode) =>
            Placed != null ? Placed : throw new InvalidOperationException($"{opcode}: run place_supermatter first");

        private static Entity HostBody()
        {
            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity entity))
                throw new InvalidOperationException("place_supermatter: the host has no body");
            return entity;
        }

        private static Entity RemoteBody() =>
            SubSystems.Get<EntitySubSystem>().SpawnedPlayers.FirstOrDefault(body => body != null && !body.IsOwner);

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
