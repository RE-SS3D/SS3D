using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FishNet;
using FishNet.Connection;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.Engineering;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:vending (Documents/design/id-access.md §6, vending machines): a remote client reads its ID
    /// and buys at the Security vendor while the host, a second viewer, stays locked; then the host buys and the client
    /// stays locked. The panel lives in <c>SS3D.UI.MachineInterface</c>, which this assembly can't reference, so it is
    /// reached by name.
    /// </summary>
    public sealed class VendingAutomation : IRemoteProofSteps
    {
        private const string Vendor = "VendorSecTech";
        private const string Ui = "SS3D.UI.MachineInterface";

        /// <summary>How long the host leaves its purchase in the tray for the client to try for, seconds.</summary>
        private const float ShowSeconds = 6f;

        private static readonly Vector3 VendorCell = new(1f, 0f, -2f);

        /// <summary>The vendor in this process: placed by the host, found beside its body by each.</summary>
        private static Component Subject;

        public bool Handles(string opcode) => opcode is "vending_place" or "vending_open" or "vending_client_buys"
            or "vending_client_reopens" or "vending_client_stays_locked" or "vending_host_stays_locked" or "vending_host_buys";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "vending_place" => Place(timeoutSeconds),
            "vending_open" => Open(timeoutSeconds),
            "vending_client_buys" => ClientBuys(timeoutSeconds),
            "vending_client_reopens" => ClientReopens(timeoutSeconds),
            "vending_client_stays_locked" => ClientStaysLocked(timeoutSeconds),
            "vending_host_stays_locked" => HostStaysLocked(timeoutSeconds),
            "vending_host_buys" => HostBuys(timeoutSeconds),
            _ => throw new InvalidOperationException($"VendingAutomation has no step {opcode}"),
        };

        /// <summary>Server: places the SecTech, stands both bodies at it, and gives Security to the host only.</summary>
        private static IEnumerator Place(float timeoutSeconds)
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            PlaceResult placed = tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset(Vendor), VendorCell, Direction.South,
                replaceExisting: false, skipBuildCheck: true);
            Subject = placed.Success && placed.Instance != null ? placed.Instance.GetComponent(UiType("VendingMachineController")) : null;
            if (Subject == null)
                throw new InvalidOperationException($"vending_place: no vendor placed at {VendorCell}");

            yield return Wait(() => ((IWiredMachine)Subject).WiringPowered, timeoutSeconds, "vending_place: the vendor to have power");

            Entity host = OwnBody();
            Entity client = RemoteBody();
            StandAt(host, VendorCell + new Vector3(-0.5f, 0f, -1f));
            StandAt(client, VendorCell + new Vector3(0.5f, 0f, -1f));
            foreach (Hand hand in client.GetComponent<Hands>().PlayerHands)
                hand.ItemInHand?.Delete();

            SetSecurity(host, true);
            SetSecurity(client, false);
            yield return new WaitForSeconds(1f);
        }

        /// <summary>Opens the vendor's screen from this process's own body, as a player does, and waits for it.</summary>
        private static IEnumerator Open(float timeoutSeconds)
        {
            yield return Wait(FindVendor, timeoutSeconds, "vending_open: the vendor beside this body");
            string refusal = null;
            yield return Wait(() => (refusal = Interact()) == null, timeoutSeconds, "vending_open: the open interaction");
            yield return Wait(() => Model() != null, timeoutSeconds, $"vending_open: the panel ({refusal})");
        }

        /// <summary>Client: refused without Security, then served once the host grants it.</summary>
        private static IEnumerator ClientBuys(float timeoutSeconds)
        {
            Require(IdState() == "Locked", "a panel just opened to be locked");
            Require(Get<string>(Model(), "AccessNeeded").Contains("Security"), "the SecTech to ask for Security");
            Require(Rows("Products").Cast<object>().All(row => Get<string>(row, "ItemId").Length > 0), "every product to name its item");

            // The host hands out Security only once a read has been denied.
            yield return Read(timeoutSeconds);
            Require(IdState() == "Denied", "an ID without Security to be denied");
            float start = Time.time;
            while (IdState() != "Granted")
            {
                Require(Time.time - start < timeoutSeconds, "an ID with Security to be accepted");
                yield return new WaitForSeconds(1f);
                yield return Read(timeoutSeconds);
            }

            int stock = Stock();
            Press("SelectProduct");
            yield return Wait(() => InTray() == 1 && Stock() == stock - 1, timeoutSeconds, "vending_client_buys: the sale in the tray");
            Press("TakeTrayItem");
            Hands hands = OwnBody().GetComponent<Hands>();
            yield return Wait(() => InTray() == 0 && hands.PlayerHands.Any(hand => hand.ItemInHand != null), timeoutSeconds,
                "vending_client_buys: the goods in a hand");
            TestSignal.Emit(nameof(VendingAutomation), "VendingClientBought");
        }

        /// <summary>Client: closes the granted screen and opens it again, which must find it locked.</summary>
        private static IEnumerator ClientReopens(float timeoutSeconds)
        {
            // The host is still checking its own screen after the sale.
            yield return new WaitForSeconds(3f);
            object panel = Panel();
            panel.GetType().GetMethod("RequestCloseFromUi").Invoke(panel, new[] { Field(panel, "_openInterfaceId") });
            yield return Wait(() => Model() == null, timeoutSeconds, "vending_client_reopens: the screen to close");
            yield return new WaitForSeconds(2f);
            yield return Open(timeoutSeconds);
            Require(IdState() == "Locked", "a reopened panel to be locked");
        }

        /// <summary>Client: the host's sale reaches this screen, which stays locked and can neither take nor buy.</summary>
        private static IEnumerator ClientStaysLocked(float timeoutSeconds)
        {
            yield return Wait(() => InTray() == 1, timeoutSeconds, "vending_client_stays_locked: the host's sale to show here");
            Require(IdState() == "Locked", "another viewer's read to leave this screen locked");
            Require(Get<bool>(Rows("TrayItems")[0], "Locked"), "Take to be locked");
            int stock = Stock();
            Press("TakeTrayItem");
            Press("SelectProduct");
            yield return new WaitForSeconds(1.5f);
            Require(InTray() == 1 && Stock() == stock && IdState() == "Locked", "a locked viewer to take and buy nothing");
            TestSignal.Emit(nameof(VendingAutomation), "VendingClientStayedLocked");
        }

        /// <summary>
        /// Server and host viewer: while the remote client is refused and then served, the host's own screen stays locked and
        /// buys nothing.
        /// </summary>
        private static IEnumerator HostStaysLocked(float timeoutSeconds)
        {
            NetworkConnection client = RemoteClient();
            yield return Wait(() => ServerState(client) == "Denied", timeoutSeconds, "vending_host_stays_locked: the client's denial");
            int stock = Stock();
            Press("SelectProduct");
            yield return new WaitForSeconds(1f);
            Require(IdState() == "Locked" && Stock() == stock && InTray() == 0, "a locked viewer to buy nothing");

            SetSecurity(RemoteBody(), true);
            yield return Wait(() => Stock() == stock - 1 && InTray() == 0, timeoutSeconds, "vending_host_stays_locked: the client's sale");
            Require(IdState() == "Locked", "the second viewer to stay locked through the client's sale");
            TestSignal.Emit(nameof(VendingAutomation), "VendingHostStayedLocked");
        }

        /// <summary>
        /// Server and host viewer: once the client has closed (which must forget its read) and reopened, the host reads and
        /// buys, and the goods wait in the tray while the client, still locked, tries for them.
        /// </summary>
        private static IEnumerator HostBuys(float timeoutSeconds)
        {
            NetworkConnection client = RemoteClient();
            yield return Wait(() => ServerState(client) == "Locked", timeoutSeconds, "vending_host_buys: closing to forget the read");
            yield return Wait(() => Viewers().Contains(client), timeoutSeconds, "vending_host_buys: the client to reopen");
            yield return new WaitForSeconds(1f);

            yield return Read(timeoutSeconds);
            Require(IdState() == "Granted", "the host's ID to be accepted");
            int stock = Stock();
            Press("SelectProduct");
            yield return Wait(() => InTray() == 1, timeoutSeconds, "vending_host_buys: the sale in the tray");
            yield return new WaitForSeconds(ShowSeconds);
            Require(InTray() == 1 && Stock() == stock - 1 && ServerState(client) == "Locked",
                "the locked client to have taken and bought nothing");
            TestSignal.Emit(nameof(VendingAutomation), "VendingHostBought");
        }

        /// <summary>Presses the ID reader and waits out the scan.</summary>
        private static IEnumerator Read(float timeoutSeconds)
        {
            Press("ReadId");
            yield return Wait(() => IdState() == "Scanning", timeoutSeconds, "the reader to start");
            yield return Wait(() => IdState() != "Scanning", timeoutSeconds, "the reader to answer");
        }

        private static bool FindVendor()
        {
            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity own))
                return false;

            Type type = UiType("VendingMachineController");
            Subject = InstanceFinder.ClientManager.Objects.Spawned.Values
                .Select(spawned => spawned != null ? spawned.GetComponent(type) : null)
                .FirstOrDefault(vendor => vendor != null && Vector3.Distance(vendor.transform.position, own.transform.position) < 2f);
            return Subject != null;
        }

        private static string Interact()
        {
#if UNITY_EDITOR
            return OwnBody().GetComponent<InteractionController>().RunInteractionForTesting(Subject.gameObject,
                Subject.transform.position + Vector3.up, "OpenMachineInterface", IntentType.Help);
#else
            return "RunInteractionForTesting is editor-only";
#endif
        }

        private static void Press(string control)
        {
            byte id = (byte)UiType("MachineInterfaceControlIds+Vending").GetField(control).GetRawConstantValue();
            Subject.GetType().GetMethod("SetActionControl").Invoke(Subject, new object[] { id, 0 });
        }

        private static object Panel() => typeof(SubSystems).GetMethod(nameof(SubSystems.GetOrNull))
            .MakeGenericMethod(UiType("MachineInterfaceSubSystem")).Invoke(null, null);

        /// <summary>This process's open vending panel as it was last sent, or null.</summary>
        private static object Model()
        {
            object panel = Panel();
            object model = panel != null && Get<bool>(panel, "IsOpen") ? Field(panel, "_openModel") : null;
            return model?.GetType().Name == "VendingInterfaceViewModel" ? model : null;
        }

        private static string IdState() => Model() is { } model ? Get<object>(model, "IdState").ToString() : "closed";

        private static IList Rows(string list) => Get<IList>(Model(), list);

        private static int Stock() => Get<int>(Rows("Products")[0], "Stock");

        private static int InTray() => Rows("TrayItems").Count;

        private static string ServerState(NetworkConnection conn) =>
            Subject.GetType().GetMethod("ServerIdStateFor").Invoke(Subject, new object[] { conn }).ToString();

        private static IEnumerable<NetworkConnection> Viewers() => (IEnumerable<NetworkConnection>)Subject.GetType()
            .GetProperty("Viewers", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(Subject);

        private static T Get<T>(object source, string property) => (T)source.GetType().GetProperty(property).GetValue(source);

        private static object Field(object source, string name) =>
            source.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(source);

        private static Type UiType(string name) => Type.GetType($"{Ui}.{name}, {Ui}", true);

        private static void SetSecurity(Entity body, bool has)
        {
            IdAccessSubSystem idAccess = SubSystems.Get<IdAccessSubSystem>();
            if (!AccessCredentialResolver.TryResolveBoundRecord(body.GetComponent<HumanInventory>(), out CrewRecordId id, out _)
                || !idAccess.TryGetRecordView(id, out CrewRecord record))
            {
                throw new InvalidOperationException($"mppm:vending: {body.name} carries no ID bound to a crew record");
            }

            idAccess.TrySetAccess(id, has ? record.Access.With(AccessLevel.Security) : record.Access.Without(AccessLevel.Security));
        }

        private static void StandAt(Entity body, Vector3 at)
        {
            at.y = body.transform.position.y;
            BodyMover.ServerTeleport(body.gameObject, at, Quaternion.LookRotation(Vector3.forward));
        }

        private static Entity OwnBody()
        {
            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity entity))
                throw new InvalidOperationException("mppm:vending: this process has no body");

            return entity;
        }

        private static Entity RemoteBody()
        {
            foreach (Entity body in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
            {
                if (body != null && !body.IsOwner && body.Owner.IsValid)
                    return body;
            }

            throw new InvalidOperationException("mppm:vending: no remote body");
        }

        private static NetworkConnection RemoteClient() =>
            InstanceFinder.ServerManager.Clients.Values.First(connection => !connection.IsLocalClient);

        private static void Require(bool holds, string expected)
        {
            if (!holds)
                throw new InvalidOperationException($"mppm:vending: expected {expected}; the screen is {IdState()}");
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
