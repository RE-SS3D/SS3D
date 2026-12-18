using System;
using System.Collections;
using System.Linq;
using FishNet;
using FishNet.Object;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:carry-machine (Documents/architecture/systems/dragging.md): a server-side dummy lifts a tabletop
    /// machine (<see cref="CarriedMachine"/>) and walks with it, and puts it down once the client has left and rejoined. The client
    /// checks its own copy both times it sees it carried, and where it is put down. The server's positions go through
    /// <see cref="FurnitureDragAutomation"/>'s marks.
    /// </summary>
    public sealed class CarryMachineAutomation : IRemoteProofSteps
    {
        private const string Asset = "PowerCellCharger";
        private const float WalkSpeed = 1.2f;
        private const float WalkSeconds = 2f;
        private const float RestTolerance = 0.05f;

        /// <summary>The machine's base is held this close to the carrier's feet, up and forward (metres).</summary>
        private const float HeldWithin = 1.5f;

        public bool Handles(string opcode) => opcode is "carry_machine" or "assert_machine_carried" or "assert_machine_put_down";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "carry_machine" => Carry(timeoutSeconds),
            "assert_machine_carried" => AssertCarried(timeoutSeconds),
            "assert_machine_put_down" => AssertPutDown(timeoutSeconds),
            _ => throw new InvalidOperationException($"CarryMachineAutomation has no step {opcode}"),
        };

        private static IEnumerator Carry(float timeoutSeconds)
        {
            TileMap map = SubSystems.Get<TileSubSystem>().CurrentMap;
            yield return FurnitureDragAutomation.Place(Asset);
            PlacedTileObject placed = FurnitureDragAutomation.Dragged;
            CarriedMachine machine = placed.GetComponent<CarriedMachine>();
            Vector3 along = FurnitureDragAutomation.PullDirection;
            yield return Wait(() => placed.NetworkObject.Observers.Any(c => !c.IsLocalClient), timeoutSeconds, "a remote client to observe the machine");
            FurnitureDragAutomation.Mark(Asset, "placed", placed);
            yield return new WaitForSeconds(3f);

            Vector3 from = placed.transform.position + along;
            from.y = FurnitureDragAutomation.HostBody().transform.position.y;
            Entity dummy = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(from, Quaternion.LookRotation(along));
            try
            {
                yield return new WaitForSeconds(1f);
                Hands hands = dummy.GetComponent<Hands>();
                foreach (Hand hand in hands.PlayerHands.Where(hand => !hand.IsEmpty()))
                    hand.Container.Dump();

                Require(placed.GetComponent<FloorBolts>().ServerSetBolted(map, false), "the machine doesn't unbolt");
                Require(machine.ServerLift(hands.PlayerHands[0]), "the dummy can't lift the machine");
                from = dummy.transform.position;
                for (float walked = 0f; walked < WalkSeconds; walked += Time.deltaTime)
                {
                    dummy.transform.position = from + (along * (walked * WalkSpeed));
                    yield return null;
                }

                yield return new WaitForSeconds(1f);
                Require(machine.IsCarried, "the dummy let go of it on the way");
                FurnitureDragAutomation.Mark(Asset, "carried", placed);
                yield return Wait(() => RemoteClients() == 0, timeoutSeconds, "the client to leave");
                yield return Wait(() => RemoteClients() > 0, timeoutSeconds, "the client to rejoin");
                yield return Wait(() => placed.NetworkObject.Observers.Any(c => !c.IsLocalClient), timeoutSeconds, "the client to see it again");

                // Time for the client to check it in the dummy's hands a second time.
                yield return new WaitForSeconds(12f);
                Require(machine.IsCarried, "the dummy let go of it before it was told to");
                machine.ServerLetGo();
                Require(!machine.IsCarried && !placed.IsLifted, "it isn't put down on a tile");
                FurnitureDragAutomation.Mark(Asset, "put-down", placed);
                TestSignal.Emit(placed, "MachinePutDown", $"{placed.WorldOrigin}");
                yield return new WaitForSeconds(5f);
            }
            finally
            {
                if (dummy != null && dummy.IsSpawned)
                    InstanceFinder.ServerManager.Despawn(dummy.gameObject);
            }
        }

        private static IEnumerator AssertCarried(float timeoutSeconds)
        {
            FurnitureDragAutomation.PlacedRecord start = default;
            FurnitureDragAutomation.PlacedRecord held = default;
            NetworkObject copy = null;
            yield return Wait(() => FurnitureDragAutomation.TryReadMark(Asset, "placed", out start)
                && FurnitureDragAutomation.TryReadMark(Asset, "carried", out held)
                && InstanceFinder.ClientManager.Objects.Spawned.TryGetValue(held.ObjectId, out copy) && copy != null, timeoutSeconds, "the machine to be carried");
            yield return new WaitForSeconds(1f);

            CarriedMachine machine = copy.GetComponent<CarriedMachine>();
            yield return Wait(() => machine.Carrier != null, timeoutSeconds, "this client to see who carries it");
            PlacedTileObject placed = copy.GetComponent<PlacedTileObject>();
            Vector2Int from = TileRelocation.CellAt(start.Position);
            float gap = Vector3.Distance(copy.transform.position, held.Position);
            string seen = $"{gap:F3} m off the server's, lifted {placed.IsLifted}, first placed on {from}";
            Require(CarryHands.IsCarrying(machine.Carrier), $"its carrier isn't known to carry it; {seen}");
            Require(Vector3.Distance(copy.transform.position, machine.Carrier.transform.position) <= HeldWithin, $"it isn't in the carrier's hands; {seen}");
            Require(gap <= 0.3f, $"it isn't where the server's copy is; {seen}");
            Require(placed.IsLifted && On(from) != placed, $"it is still on its tile; {seen}");
            Debug.Log($"[CarryMachineAutomation] carried: {seen}");
            TestSignal.Emit(copy, "MachineCarriedSeen", seen);
        }

        private static IEnumerator AssertPutDown(float timeoutSeconds)
        {
            FurnitureDragAutomation.PlacedRecord end = default;
            yield return Wait(() => FurnitureDragAutomation.TryReadMark(Asset, "put-down", out end), timeoutSeconds, "the machine to be put down");
            yield return new WaitForSeconds(1f);
            Require(InstanceFinder.ClientManager.Objects.Spawned.TryGetValue(end.ObjectId, out NetworkObject copy) && copy != null, "this client has no copy of it");
            PlacedTileObject placed = copy.GetComponent<PlacedTileObject>();
            Vector2Int cell = TileRelocation.CellAt(end.Position);
            float gap = Vector3.Distance(copy.transform.position, end.Position);
            string seen = $"{gap:F3} m off the server's, on {cell}, here registered on {placed.WorldOrigin}";
            Require(!copy.GetComponent<CarriedMachine>().IsCarried && !placed.IsLifted && gap <= RestTolerance, $"it isn't where it was put down; {seen}");
            Require(On(cell) == placed, $"it isn't on its tile; {seen}");
            Debug.Log($"[CarryMachineAutomation] put down: {seen}");
            TestSignal.Emit(copy, "MachinePutDownSeen", seen);
        }

        private static PlacedTileObject On(Vector2Int cell) =>
            SubSystems.Get<TileSubSystem>().CurrentMap.TryGetTileLocation(TileLayer.FurnitureTop, new Vector3(cell.x, 0f, cell.y), out ITileLocation location)
            && location.TryGetPlacedObject(out PlacedTileObject there)
                ? there
                : null;

        private static int RemoteClients() => InstanceFinder.ServerManager.Clients.Values.Count(connection => !connection.IsLocalClient);

        private static void Require(bool condition, string otherwise)
        {
            if (!condition)
                throw new InvalidOperationException($"carry-machine: {otherwise}");
        }

        private static IEnumerator Wait(Func<bool> condition, float timeoutSeconds, string label)
        {
            float start = Time.time;
            while (!condition())
            {
                if (Time.time - start > timeoutSeconds)
                    throw new TimeoutException($"carry-machine: timed out after {timeoutSeconds}s waiting for {label}");
                yield return null;
            }
        }
    }
}
