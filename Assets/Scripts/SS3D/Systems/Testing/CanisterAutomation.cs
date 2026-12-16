using System;
using System.Collections;
using System.Linq;
using FishNet;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:canister (gas-canisters.plan.md): a remote client sees a shot canister's holes, leak,
    /// hiss and jets as they happen, and a client that joins after the burst sees it burst from the spawn copy alone.
    /// </summary>
    public sealed class CanisterAutomation : IRemoteProofSteps
    {
        private const string CanisterAsset = "CanisterPlasma";

        /// <summary>How long a client gives the canister's synced state to arrive (seconds).</summary>
        private const float SettleSeconds = 6f;

        /// <summary>How long the host waits after a client first observes the canister, so it reads it intact first.</summary>
        private const float ObserveSeconds = 3f;

        /// <summary>A full canister this hot is just over its limit: seconds to see it strain before it bursts.</summary>
        private const float OverheatedKelvin = 700f;

        /// <summary>Server: the canister <c>place_canister</c> put down.</summary>
        private static GasCanister Placed;

        public bool Handles(string opcode) => opcode is "place_canister" or "shoot_canister" or "overheat_canister"
            or "burst_canister_for_late_join" or "assert_canister";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds)
        {
            return opcode switch
            {
                "place_canister" => Place(),
                "shoot_canister" => Shoot(args.Length == 1 ? int.Parse(args[0]) : 1, timeoutSeconds),
                "overheat_canister" => Overheat(),
                "burst_canister_for_late_join" => BurstForLateJoin(timeoutSeconds),
                "assert_canister" => AssertCanister(args.Length >= 1 ? args[0] : string.Empty, args.Length == 2 ? int.Parse(args[1]) : 0),
                _ => throw new InvalidOperationException($"CanisterAutomation has no step {opcode}"),
            };
        }

        /// <summary>Server: places a plasma canister on the nearest free tile beside the host's body.</summary>
        private static IEnumerator Place()
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            if (tiles.GetAsset(CanisterAsset) is not TileObjectSo so)
                throw new InvalidOperationException($"place_canister: no tile object {CanisterAsset}");

            Placed = null;
            Vector3 origin = HostBody().transform.position;
            for (int ring = 1; ring <= 4 && Placed == null; ring++)
            {
                for (int x = -ring; x <= ring && Placed == null; x++)
                {
                    for (int z = -ring; z <= ring && Placed == null; z++)
                    {
                        if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) != ring)
                            continue;

                        PlaceResult result = tiles.Construction.TryPlaceTile(so, origin + new Vector3(x, 0f, z), Direction.North,
                            replaceExisting: false, skipBuildCheck: false);
                        if (result.Success && result.Instance != null)
                            Placed = result.Instance.GetComponent<GasCanister>();
                    }
                }
            }

            if (Placed == null)
                throw new InvalidOperationException("place_canister: no free tile within 4 of the host's body");

            TestSignal.Emit(Placed, "CanisterPlaced", Placed.transform.position.ToString());
            yield return null;
        }

        /// <summary>
        /// Server: once a remote client observes the canister (and has had time to read it intact), lands
        /// <paramref name="rounds"/> rifle rounds on its casing, each on a different side.
        /// </summary>
        private static IEnumerator Shoot(int rounds, float timeoutSeconds)
        {
            GasCanister canister = RequirePlaced("shoot_canister");
            yield return Wait(() => canister.NetworkObject.Observers.Any(c => !c.IsLocalClient), timeoutSeconds,
                "shoot_canister: a remote client to observe the canister");
            yield return new WaitForSeconds(ObserveSeconds);

            BreakableDevice device = canister.GetComponent<BreakableDevice>();
            for (int round = 0; round < rounds; round++)
            {
                Vector3 normal = Quaternion.Euler(0f, 90f * round, 0f) * Vector3.forward;
                Vector3 point = canister.transform.position + (Vector3.up * 0.6f) + (normal * 0.3f);
                device.ServerApplyDamage(RangedWeaponProfile.BulletRifleForce, StructuralDamageSource.Ranged, point, normal,
                    StructuralDamageKind.Piercing);
            }

            if (canister.Holes.Count != rounds)
                throw new InvalidOperationException($"shoot_canister: {rounds} rounds left {canister.Holes.Count} holes on the server");

            TestSignal.Emit(canister, "CanisterShot", rounds.ToString());
        }

        /// <summary>Server: heats the canister's gas past what its casing holds; left alone it bursts some seconds later.</summary>
        private static IEnumerator Overheat()
        {
            GasCanister canister = RequirePlaced("overheat_canister");
            AtmosLedgerSite cells = SubSystems.Get<AtmosSubSystem>().LedgerSite;
            if (!canister.Contents.TryJoin(cells, out MatterSite site) || !cells.Ledger.TryGetHeat(site, out float kelvin, out float capacity))
                throw new InvalidOperationException("overheat_canister: the canister holds no gas");

            cells.Ledger.HeatNow(MatterSite.External(MatterAccount.Admin), site, (OverheatedKelvin - kelvin) * capacity);
            TestSignal.Emit(canister, "CanisterOverheated", $"{canister.Contents.PressureKpa:0} of {canister.ServerLimitKpa:0} kPa");
            yield return null;
        }

        /// <summary>Server: waits for the client to leave, bursts the canister, then waits for it to come back.</summary>
        private static IEnumerator BurstForLateJoin(float timeoutSeconds)
        {
            GasCanister canister = RequirePlaced("burst_canister_for_late_join");
            yield return Wait(() => RemoteClients() == 0, timeoutSeconds, "burst_canister_for_late_join: the client to leave");

            canister.ServerBurst();
            if (RemoteClients() != 0)
                throw new InvalidOperationException("burst_canister_for_late_join: the client came back before the burst");

            TestSignal.Emit(canister, "CanisterBurst");
            yield return Wait(() => RemoteClients() > 0, timeoutSeconds, "burst_canister_for_late_join: the client to come back");
        }

        /// <summary>
        /// Client: the canister shows <paramref name="state"/> within <see cref="SettleSeconds"/>. <c>intact</c>: no holes
        /// and no leak. <c>leaking N</c>: N holes, a plasma leak, the hiss running and a jet emitting at each hole.
        /// <c>straining</c>: over its pressure limit. <c>burst</c>: burst, empty, silent and with no jet.
        /// </summary>
        private static IEnumerator AssertCanister(string state, int holes)
        {
            GasCanister canister = null;
            yield return Wait(() => (canister = ClientCanister()) != null, SettleSeconds, $"assert_canister {state}: the canister");

            bool headless = SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;
            Func<bool> shown = state switch
            {
                "intact" => () => canister.Holes.Count == 0 && canister.LeakFlow == 0f && !canister.IsBurst
                    && canister.Gas == AtmosConstants.Plasma.Value && canister.PressureKpa > 0f,
                "leaking" => () => canister.Holes.Count == holes && canister.LeakFlow > 0f && canister.IsLoopRunning
                    && (headless || EmittingJets(canister) >= holes),
                "straining" => () => canister.IsStraining && !canister.IsBurst,
                "burst" => () => canister.IsBurst && canister.PressureKpa == 0f && !canister.IsLoopRunning
                    && (headless || EmittingJets(canister) == 0),
                _ => throw new InvalidOperationException($"assert_canister takes intact, leaking N, straining or burst, not {state}"),
            };

            if (state == "intact" && !shown())
                throw new InvalidOperationException($"assert_canister intact: already {Describe(canister)} on arrival; the host shot too soon");

            float start = Time.time;
            while (!shown())
            {
                if (Time.time - start > SettleSeconds)
                    throw new TimeoutException($"assert_canister {state} {holes}: after {SettleSeconds}s it shows {Describe(canister)}");
                yield return null;
            }

            TestSignal.Emit(canister, "CanisterSeen", $"{state} {Describe(canister)}");
        }

        /// <summary>Client: the first canister spawned on this client.</summary>
        private static GasCanister ClientCanister() =>
            InstanceFinder.ClientManager.Objects.Spawned.Values
                .Select(spawned => spawned != null ? spawned.GetComponent<GasCanister>() : null)
                .FirstOrDefault(canister => canister != null);

        private static int EmittingJets(GasCanister canister) =>
            canister.GetComponentsInChildren<ParticleSystem>().Count(jet => jet.name == "GasJet" && jet.isEmitting);

        private static string Describe(GasCanister canister) =>
            $"holes {canister.Holes.Count}, leak {canister.LeakFlow:0.00}, straining {canister.IsStraining}, burst {canister.IsBurst}, gas {canister.Gas}, "
            + $"pressure {canister.PressureKpa:0}, hiss {canister.IsLoopRunning}, jets {EmittingJets(canister)}";

        private static GasCanister RequirePlaced(string opcode) =>
            Placed != null ? Placed : throw new InvalidOperationException($"{opcode}: run place_canister first");

        private static Entity HostBody()
        {
            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity entity))
                throw new InvalidOperationException("place_canister: the host has no body");
            return entity;
        }

        private static int RemoteClients() =>
            InstanceFinder.ServerManager.Clients.Values.Count(connection => !connection.IsLocalClient);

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
