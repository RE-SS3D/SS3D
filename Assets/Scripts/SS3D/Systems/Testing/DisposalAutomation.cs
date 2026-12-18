using System;
using System.Collections;
using System.Linq;
using FishNet;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:disposal-unit (Documents/design/disposal.md §2, §8): a remote client puts an item into a
    /// unit, sees it say so, ejects it through the window, then climbs in and rides the pipe while the host pulls the handle.
    /// The window lives in <c>SS3D.UI.MachineInterface</c>, which this assembly can't reference, so it is reached by name.
    /// </summary>
    public sealed class DisposalAutomation : IRemoteProofSteps
    {
        private const string Ui = "SS3D.UI.MachineInterface";
        private const int PipeLength = 4;

        private static readonly Vector3 UnitCell = new(-2f, 0f, -1f);

        public bool Handles(string opcode) => opcode is "disposal_place" or "disposal_client_inserts" or "disposal_client_ejects"
            or "disposal_client_rides" or "disposal_host_sees_insert" or "disposal_host_flushes_rider";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "disposal_place" => Place(timeoutSeconds),
            "disposal_client_inserts" => ClientInserts(timeoutSeconds),
            "disposal_client_ejects" => ClientEjects(timeoutSeconds),
            "disposal_client_rides" => ClientRides(timeoutSeconds),
            "disposal_host_sees_insert" => HostSeesInsert(timeoutSeconds),
            "disposal_host_flushes_rider" => HostFlushesRider(timeoutSeconds),
            _ => throw new InvalidOperationException($"DisposalAutomation has no step {opcode}"),
        };

        /// <summary>Server: pipes and the unit, both bodies beside it, a mop in the client's hand.</summary>
        private static IEnumerator Place(float timeoutSeconds)
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            TileObjectSo pipe = (TileObjectSo)tiles.GetAsset("DisposalPipes");
            for (int i = 0; i < PipeLength; i++)
            {
                Require(tiles.Construction.TryPlaceTile(pipe, UnitCell + (Vector3.right * i), Direction.East,
                    replaceExisting: false, skipBuildCheck: true).Success, "a pipe to go down");
            }

            Require(tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset("DisposalBin"), UnitCell, Direction.South,
                replaceExisting: false, skipBuildCheck: true).Success, "the unit to go down");
            yield return Wait(() => Unit() != null && Unit().Full, timeoutSeconds, "the unit to start ready");

            Entity client = RemoteBody();
            StandAt(OwnBody(), UnitCell + new Vector3(1f, 0f, -1f));
            StandAt(client, UnitCell + new Vector3(0f, 0f, -1f));
            Hands hands = client.GetComponent<Hands>();
            foreach (Hand hand in hands.PlayerHands)
                hand.ItemInHand?.Delete();

            yield return null;
            Require(SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(Items.Mop, hands.SelectedHand.Container) != null,
                "a mop for the client");
        }

        private static IEnumerator ClientInserts(float timeoutSeconds)
        {
            Hands hands = null;
            yield return Wait(() => Unit() != null && (hands = OwnBody().GetComponent<Hands>()).SelectedHand.ItemInHand != null,
                timeoutSeconds, "disposal_client_inserts: the unit and the mop");

            // The server's teleport reaches its owner with a later reconcile, after the mop can have arrived.
            yield return Wait(() => FromUnit(OwnBody()) < 1.3f, timeoutSeconds, "disposal_client_inserts: to be put beside the unit");
            Require(Unit().Full && !Unit().Loaded, "a ready, empty unit");
            Use("Dispose");
            yield return Wait(() => Unit().Loaded && hands.SelectedHand.ItemInHand == null, timeoutSeconds,
                "disposal_client_inserts: the unit to say it is loaded");
        }

        private static IEnumerator ClientEjects(float timeoutSeconds)
        {
            Use("OpenMachineInterface");
            yield return Wait(() => Model() != null, timeoutSeconds, "disposal_client_ejects: the window");
            Require(Get<bool>(Model(), "Loaded") && Get<int>(Model(), "PressurePercent") == 100, "the window to show it loaded and ready");
            Press("Eject");
            yield return Wait(() => !Unit().Loaded && Model() != null && !Get<bool>(Model(), "Loaded"), timeoutSeconds,
                "disposal_client_ejects: the unit and window to say it is empty");
            TestSignal.Emit(nameof(DisposalAutomation), "DisposalClientEjected");
        }

        /// <summary>Client: climbs in, sees itself put away, carried along the pipe and let out at its end.</summary>
        private static IEnumerator ClientRides(float timeoutSeconds)
        {
            Entity body = OwnBody();
            object panel = Panel();
            panel?.GetType().GetMethod("Close", Type.EmptyTypes)?.Invoke(panel, null);
            yield return new WaitForSeconds(1f);
            Use("ClimbIntoDisposal");
            yield return Wait(() => StowRegistry.IsStowed(body.gameObject), timeoutSeconds, "disposal_client_rides: to be inside");
            // The pipe is crossed in a fraction of a second, which a slow frame can miss: out of the unit counts.
            yield return Wait(() => StowRegistry.IsInPipe(body.gameObject) || !StowRegistry.IsStowed(body.gameObject),
                timeoutSeconds, "disposal_client_rides: to leave the unit");
            yield return Wait(() => !StowRegistry.IsStowed(body.gameObject), timeoutSeconds, "disposal_client_rides: to come out");
            yield return Wait(() => body.transform.position.x > UnitCell.x + PipeLength - 1.5f, timeoutSeconds,
                "disposal_client_rides: to come out at the far end");
            TestSignal.Emit(nameof(DisposalAutomation), "DisposalClientRode");
        }

        private static IEnumerator HostSeesInsert(float timeoutSeconds)
        {
            yield return Wait(() => Unit().Loaded, timeoutSeconds, "disposal_host_sees_insert: the client's mop to go in");
            yield return Wait(() => !Unit().Loaded, timeoutSeconds, "disposal_host_sees_insert: the client to eject it");
        }

        private static IEnumerator HostFlushesRider(float timeoutSeconds)
        {
            Entity client = RemoteBody();
            yield return Wait(() => Unit().Holds(client.gameObject), timeoutSeconds, "disposal_host_flushes_rider: the client inside");
            yield return new WaitForSeconds(1f);
            Unit().ServerSetHandle(true, OwnBody().NetworkObject);
            yield return Wait(() => !StowRegistry.IsStowed(client.gameObject), timeoutSeconds,
                "disposal_host_flushes_rider: the client to come out");
            Require(client.transform.position.x > UnitCell.x + PipeLength - 1.5f, "the client at the far end");
            TestSignal.Emit(nameof(DisposalAutomation), "DisposalHostFlushed");
        }

        /// <summary>The unit in this process.</summary>
        private static DisposalUnit Unit() => InstanceFinder.ClientManager.Objects.Spawned.Values
            .Select(spawned => spawned != null ? spawned.GetComponent<DisposalUnit>() : null)
            .FirstOrDefault(unit => unit != null && Vector3.Distance(unit.transform.position, UnitCell) < 1f);

        private static void Use(string verb)
        {
#if UNITY_EDITOR
            DisposalUnit unit = Unit();
            string refusal = OwnBody().GetComponent<InteractionController>().RunInteractionForTesting(unit.gameObject,
                unit.transform.position + (Vector3.up * 0.8f), verb, IntentType.Help);
            Require(refusal == null, $"{refusal} (body {FromUnit(OwnBody()):0.00} m from the unit)");
#else
            throw new InvalidOperationException("RunInteractionForTesting is editor-only");
#endif
        }

        /// <summary>How far <paramref name="body"/> stands from the unit, along the floor.</summary>
        private static float FromUnit(Entity body) =>
            Vector3.ProjectOnPlane(body.transform.position - UnitCell, Vector3.up).magnitude;

        private static void Press(string control)
        {
            Component window = Unit().GetComponent(UiType("DisposalUnitInterfaceController"));
            byte id = (byte)UiType("MachineInterfaceControlIds+Disposal").GetField(control).GetRawConstantValue();
            window.GetType().GetMethod("SetActionControl").Invoke(window, new object[] { id, 0 });
        }

        private static object Panel() => typeof(SubSystems).GetMethod(nameof(SubSystems.GetOrNull))
            .MakeGenericMethod(UiType("MachineInterfaceSubSystem")).Invoke(null, null);

        /// <summary>This process's open unit window as it was last sent, or null.</summary>
        private static object Model()
        {
            object panel = Panel();
            if (panel == null || !Get<bool>(panel, "IsOpen"))
                return null;

            object model = panel.GetType().GetField("_openModel",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(panel);
            return model?.GetType().Name == "DisposalUnitInterfaceViewModel" ? model : null;
        }

        private static T Get<T>(object source, string property) => (T)source.GetType().GetProperty(property).GetValue(source);

        private static Type UiType(string name) => Type.GetType($"{Ui}.{name}, {Ui}", true);

        private static void StandAt(Entity body, Vector3 at)
        {
            at.y = body.transform.position.y;
            BodyMover.ServerTeleport(body.gameObject, at, Quaternion.LookRotation(Vector3.forward));
        }

        private static Entity OwnBody()
        {
            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity entity))
                throw new InvalidOperationException("mppm:disposal-unit: this process has no body");

            return entity;
        }

        private static Entity RemoteBody()
        {
            foreach (Entity body in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
            {
                if (body != null && !body.IsOwner && body.Owner.IsValid)
                    return body;
            }

            throw new InvalidOperationException("mppm:disposal-unit: no remote body");
        }

        private static void Require(bool holds, string expected)
        {
            if (!holds)
                throw new InvalidOperationException($"mppm:disposal-unit: expected {expected}");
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
