using System;
using System.Collections;
using System.Linq;
using FishNet;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Systems.Combat;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for <c>mppm:tanks</c>: verifies that a remote client observes handheld gas tank leakage and
    /// burst, punctured water tank leakage and floor puddles, leaked welding fuel fire, and late-join rupture sync.
    /// </summary>
    public sealed class DamageableTankAutomation : IRemoteProofSteps
    {
        private const float SettleSeconds = 14f;
        private const float ObserveSeconds = 2f;

        private static GasTankItemExtension PlacedGasTank;
        private static LeakableLiquidContainer PlacedWaterTank;
        private static LeakableLiquidContainer PlacedFuelTank;

        public bool Handles(string opcode) => opcode is "tanks_setup" or "tanks_leak"
            or "tanks_rupture_for_late_join" or "assert_tanks";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds)
        {
            return opcode switch
            {
                "tanks_setup" => Setup(),
                "tanks_leak" => Leak(timeoutSeconds),
                "tanks_rupture_for_late_join" => RuptureForLateJoin(timeoutSeconds),
                "assert_tanks" => AssertTanks(args.Length >= 1 ? args[0] : string.Empty),
                _ => throw new InvalidOperationException($"DamageableTankAutomation has no step {opcode}"),
            };
        }

        private static IEnumerator Setup()
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            Vector3 origin = HostBody().transform.position;

            PlacedGasTank = null;
            PlacedWaterTank = null;
            PlacedFuelTank = null;

            PlacedWaterTank = PlaceFurniture<LeakableLiquidContainer>(tiles, origin, "WaterTank");
            PlacedFuelTank = PlaceFurniture<LeakableLiquidContainer>(tiles, origin, "FuelTank");
            Item o2 = items.SpawnItem(Items.OxygenTank, origin + Vector3.up * 0.25f, Quaternion.identity);
            PlacedGasTank = o2 != null ? o2.GetComponent<GasTankItemExtension>() : null;

            if (PlacedGasTank == null || PlacedWaterTank == null || PlacedFuelTank == null)
                throw new InvalidOperationException("tanks_setup: failed to place oxygen, water, and fuel tanks");

            TestSignal.Emit(PlacedWaterTank, "TanksPlaced",
                $"{PlacedGasTank.transform.position} / {PlacedWaterTank.transform.position} / {PlacedFuelTank.transform.position}");
            yield return null;
        }

        private static T PlaceFurniture<T>(TileSubSystem tiles, Vector3 origin, string assetName) where T : Component
        {
            if (tiles.GetAsset(assetName) is not TileObjectSo so)
                throw new InvalidOperationException($"tanks_setup: no tile object {assetName}");

            for (int ring = 1; ring <= 4; ring++)
            {
                for (int x = -ring; x <= ring; x++)
                {
                    for (int z = -ring; z <= ring; z++)
                    {
                        if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) != ring)
                            continue;

                        PlaceResult result = tiles.Construction.TryPlaceTile(so, origin + new Vector3(x, 0f, z), Direction.North,
                            replaceExisting: false, skipBuildCheck: false);
                        if (result.Success && result.Instance != null)
                        {
                            T component = result.Instance.GetComponentInChildren<T>(true);
                            if (component != null)
                                return component;
                        }
                    }
                }
            }

            throw new InvalidOperationException($"tanks_setup: no free tile within 4 of host for {assetName}");
        }

        private static IEnumerator Leak(float timeoutSeconds)
        {
            RequirePlaced("tanks_leak");
            yield return Wait(
                () => PlacedGasTank.NetworkObject.Observers.Any(c => !c.IsLocalClient)
                    && PlacedWaterTank.NetworkObject.Observers.Any(c => !c.IsLocalClient),
                timeoutSeconds, "tanks_leak: remote client to observe tanks");
            yield return new WaitForSeconds(ObserveSeconds);

            // Puncture handheld oxygen tank.
            PlacedGasTank.GetComponent<BreakableDevice>().ServerApplyDamage(
                RangedWeaponProfile.BulletRifleForce, StructuralDamageSource.Ranged,
                PlacedGasTank.transform.position + Vector3.right * 0.12f, Vector3.right, StructuralDamageKind.Piercing);

            // Puncture water tank so it leaks real spreading floor puddles.
            PlacedWaterTank.GetComponentInParent<BreakableDevice>().ServerApplyDamage(
                RangedWeaponProfile.BulletRifleForce, StructuralDamageSource.Ranged,
                PlacedWaterTank.transform.position + new Vector3(0.3f, 0.35f, 0f), Vector3.right, StructuralDamageKind.Piercing);

            // Cold slash hit on fuel tank leaks flammable fuel onto the floor; spark lights it.
            BreakableDevice fuelDevice = PlacedFuelTank.GetComponentInParent<BreakableDevice>();
            Vector3 fuelOrigin = PlacedFuelTank.transform.position;
            fuelDevice.ServerApplyDamage(4f, StructuralDamageSource.Melee,
                fuelOrigin + new Vector3(0.3f, 0.3f, 0f), Vector3.right, StructuralDamageKind.Slash);

            yield return new WaitForSeconds(1.2f);
            Sparks.ServerEmit(fuelOrigin + Vector3.right + Vector3.up * 0.2f, null);
            Sparks.ServerEmit(fuelOrigin + Vector3.up * 0.2f, null);

            TestSignal.Emit(PlacedWaterTank, "TanksLeaking");
        }

        private static IEnumerator RuptureForLateJoin(float timeoutSeconds)
        {
            RequirePlaced("tanks_rupture_for_late_join");
            yield return Wait(() => RemoteClients() == 0, timeoutSeconds, "tanks_rupture_for_late_join: client to disconnect");

            PlacedGasTank.GetComponent<BreakableDevice>().ServerApplyDamage(100f, StructuralDamageSource.Blast);
            PlacedWaterTank.GetComponentInParent<BreakableDevice>().ServerApplyDamage(200f, StructuralDamageSource.Blast);
            TestSignal.Emit(PlacedWaterTank, "TanksRuptured");

            yield return Wait(() => RemoteClients() > 0, timeoutSeconds, "tanks_rupture_for_late_join: client to reconnect");
        }

        private static IEnumerator AssertTanks(string phase)
        {
            float start = Time.time;
            while (true)
            {
                GasTankItemExtension gas = FindClientGasTank();
                LeakableLiquidContainer water = FindClientWaterTank();
                bool ok = phase switch
                {
                    "leaking" => gas != null && gas.Holes.Count >= 1 && gas.LeakFlow > 0f && gas.IsLoopRunning
                        && water != null && water.Holes.Count >= 1 && water.LeakLevel > 0f
                        && FloorLiquidView.WetTiles > 0,
                    "ruptured" => gas != null && gas.IsBurst && gas.IsEmpty
                        && water != null && water.IsRuptured
                        && FloorLiquidView.WetTiles > 0,
                    _ => throw new InvalidOperationException($"assert_tanks takes leaking or ruptured, not '{phase}'"),
                };

                if (ok)
                {
                    TestSignal.Emit(water, "TanksSeen", $"{phase}: wet={FloorLiquidView.WetTiles}, gasHoles={gas.Holes.Count}, waterHoles={water.Holes.Count}");
                    yield break;
                }

                if (Time.time - start > SettleSeconds)
                {
                    throw new TimeoutException(
                        $"assert_tanks {phase}: timed out after {SettleSeconds}s "
                        + $"(gas={(gas != null ? $"holes={gas.Holes.Count},leak={gas.LeakFlow:0.00},burst={gas.IsBurst}" : "null")}, "
                        + $"water={(water != null ? $"holes={water.Holes.Count},leak={water.LeakLevel:0.00},rupt={water.IsRuptured}" : "null")}, "
                        + $"wetTiles={FloorLiquidView.WetTiles})");
                }

                yield return null;
            }
        }

        private static GasTankItemExtension FindClientGasTank() =>
            InstanceFinder.ClientManager.Objects.Spawned.Values
                .Select(no => no != null ? no.GetComponent<GasTankItemExtension>() : null)
                .FirstOrDefault(t => t != null && t.Holes != null && (t.Holes.Count > 0 || t.IsBurst));

        private static LeakableLiquidContainer FindClientWaterTank() =>
            InstanceFinder.ClientManager.Objects.Spawned.Values
                .Select(no => no != null ? no.GetComponentInChildren<LeakableLiquidContainer>(true) : null)
                .FirstOrDefault(t => t != null && t.transform.root.name.Contains("WaterTank"));

        private static void RequirePlaced(string opcode)
        {
            if (PlacedGasTank == null || PlacedWaterTank == null || PlacedFuelTank == null)
                throw new InvalidOperationException($"{opcode}: run tanks_setup first");
        }

        private static Entity HostBody()
        {
            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity entity))
                throw new InvalidOperationException("tanks_setup: the host has no body");
            return entity;
        }

        private static int RemoteClients() =>
            InstanceFinder.ServerManager.Clients.Values.Count(c => !c.IsLocalClient);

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
