using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FishNet;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Furniture;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:locker (Documents/design/inventory-storage.md, the open locker): a remote client takes
    /// items where its own heap shows them, then sees a push shut the door and a drag spill the items. The two heaps may lie
    /// differently; both are logged, not compared, since they may also lie alike. The host runs the steps in the test room,
    /// whose middle room has the space.
    /// </summary>
    public sealed class LockerAutomation : IRemoteProofSteps
    {
        private const string LockerAsset = "Locker";

        /// <summary>How long a client gives what the server did to arrive and come to rest, seconds.</summary>
        private const float SettleSeconds = 8f;

        /// <summary>How long the host leaves each state standing for the client to read, seconds.</summary>
        private const float ShowSeconds = 4f;

        /// <summary>How long a click is tried again while the hand is still busy with the last one, seconds.</summary>
        private const float ClickSeconds = 3f;

        private const float WalkSpeed = 1.2f;

        private static readonly Vector3 LockerCell = new(1f, 0f, -2f);
        private static readonly Vector3 ClientAside = new(-1.5f, 0f, -0.5f);
        private static readonly Vector3 HostAside = new(-1.5f, 0f, 0.8f);

        private static readonly string[] Contents =
            { Items.Medkit, Items.BikeHorn, Items.Crowbar, Items.Medkit, Items.BikeHorn, Items.Crowbar };

        /// <summary>The locker this process looks at: placed by the host, found beside its body by the client.</summary>
        private static Locker Subject;

        private static AttachedContainer Storage => Heap.GetComponent<AttachedContainer>();

        private static LockerContents Heap => Subject.GetComponentInChildren<LockerContents>();

        private static LockerDoor Door => Subject.GetComponent<LockerDoor>();

        public bool Handles(string opcode) => opcode is "place_locker" or "push_locker_shut" or "spill_locker"
            or "take_from_locker" or "assert_locker_pushed_shut" or "assert_locker_spilled";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "place_locker" => Place(),
            "push_locker_shut" => PushShut(timeoutSeconds),
            "spill_locker" => Spill(timeoutSeconds),
            "take_from_locker" => TakeEverything(timeoutSeconds),
            "assert_locker_pushed_shut" => AssertPushedShut(timeoutSeconds),
            "assert_locker_spilled" => AssertSpilled(timeoutSeconds),
            _ => throw new InvalidOperationException($"LockerAutomation has no step {opcode}"),
        };

        /// <summary>Server: places a filled locker and stands the remote body in front of it, with empty hands.</summary>
        private static IEnumerator Place()
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            Entity client = RemoteBody("place_locker");
            StandAt(HostBody(), HostAside, Vector3.right);
            StandAt(client, ClientAside, Vector3.right);

            PlaceResult placed = tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset(LockerAsset), LockerCell, Direction.North,
                replaceExisting: false, skipBuildCheck: true);
            if (!placed.Success || placed.Instance == null || !placed.Instance.TryGetComponent(out Subject))
                throw new InvalidOperationException($"place_locker: no locker placed at {LockerCell}");

            foreach (string item in Contents)
            {
                if (SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(item, Storage) == null)
                    throw new InvalidOperationException($"place_locker: {item} didn't go in");
            }

            foreach (Hand hand in client.GetComponent<Hands>().PlayerHands)
                hand.ItemInHand?.Delete();

            yield return new WaitForSeconds(1f);
            Vector3 front = Subject.transform.forward;
            StandAt(client, Subject.transform.position + (front * 1.1f) - (Subject.transform.right * 0.2f), -front);
            TestSignal.Emit(Subject, "LockerPlaced", Contents.Length.ToString());
        }

        /// <summary>
        /// Server: once the client has opened the locker, taken from it and shut it, opens it again and walks a dummy into
        /// the door, which must shut it.
        /// </summary>
        private static IEnumerator PushShut(float timeoutSeconds)
        {
            yield return Wait(() => Subject.IsOpen.Value && !Heap.IsMoving, timeoutSeconds, "push_locker_shut: the client to open the locker");
            LogHeap("server");
            yield return Wait(() => !Subject.IsOpen.Value, timeoutSeconds, "push_locker_shut: the client to shut the locker");
            StandAt(RemoteBody("push_locker_shut"), ClientAside, Vector3.right);
            yield return new WaitForSeconds(ShowSeconds);

            // From beyond the door's outside, around its edge and across the front.
            Vector3 hinge = Subject.transform.TransformPoint(new Vector3(0.256f, 0f, 0.251f));
            Vector3 right = Subject.transform.right;
            Vector3 front = Subject.transform.forward;
            Entity dummy = SpawnDummy(hinge + (right * 0.75f) + (front * 0.2f), -right);
            try
            {
                Subject.ServerSetOpen(true);
                yield return new WaitForSeconds(ShowSeconds);
                if (!Subject.IsOpen.Value)
                    throw new InvalidOperationException("push_locker_shut: a body standing beside the door shut it");

                yield return Walk(dummy, hinge + (right * 0.45f) + (front * 0.55f));
                yield return Walk(dummy, hinge - (right * 0.4f) + (front * 0.6f));
                yield return Wait(() => !Subject.IsOpen.Value, SettleSeconds, "push_locker_shut: the push to shut the door");
                TestSignal.Emit(Subject, "LockerPushedShut");
                yield return new WaitForSeconds(ShowSeconds);
            }
            finally
            {
                Despawn(dummy);
            }
        }

        /// <summary>
        /// Server: opens the locker and has a dummy drag it. Everything must fall out, and the map must know each item where it
        /// lies, so a save keeps it.
        /// </summary>
        private static IEnumerator Spill(float timeoutSeconds)
        {
            List<Item> items = Storage.Items.ToList();
            Vector3 front = Subject.transform.forward;
            Entity dummy = SpawnDummy(Subject.transform.position + (front * 1.1f) - (Subject.transform.right * 0.3f), -front);
            Draggable drag = Subject.GetComponent<Draggable>();
            try
            {
                Subject.ServerSetOpen(true);
                yield return new WaitForSeconds(ShowSeconds);
                if (Storage.ItemCount != Contents.Length)
                    throw new InvalidOperationException($"spill_locker: {Storage.ItemCount} items before the drag, not {Contents.Length}");

                drag.ServerSetDrag(true, dummy.transform);
                yield return Walk(dummy, dummy.transform.position + (front * 1.9f));
                yield return Wait(() => Storage.ItemCount == 0, timeoutSeconds, "spill_locker: everything to fall out");
                yield return new WaitForSeconds(ShowSeconds);
            }
            finally
            {
                if (drag.Dragged)
                    drag.ServerSetDrag(false, dummy.transform);

                Despawn(dummy);
            }

            Bounds solid = Subject.GetComponent<Collider>().bounds;
            foreach (Item item in items)
            {
                PlacedItemObject placed = SubSystems.Get<TileSubSystem>().CurrentMap.PlacedItems
                    .FirstOrDefault(known => known != null && known.gameObject == item.gameObject);
                if (placed == null)
                    throw new InvalidOperationException($"spill_locker: the map doesn't know {item.name}, so a save loses it");

                CheckLoose("spill_locker", item, solid);
                Vector3 saved = placed.Save().worldPosition;
                if (Vector3.Distance(saved, item.transform.position) > 0.1f)
                    throw new InvalidOperationException($"spill_locker: the map has {item.name} at {saved}, but it lies at {item.transform.position}");
            }

            TestSignal.Emit(Subject, "LockerSpilled", items.Count.ToString());
        }

        /// <summary>
        /// Client: nothing shows or can be taken behind the shut door. Open, it takes each item by clicking it where this
        /// client sees it, puts it back, and shuts the door by hand.
        /// </summary>
        private static IEnumerator TakeEverything(float timeoutSeconds)
        {
            Entity own = OwnBody();
            yield return Wait(() => TryFindLocker(own), timeoutSeconds, "take_from_locker: a filled locker in front of this body");
            yield return new WaitForSeconds(1f);
            List<Item> items = Storage.Items.ToList();
            if (items.Any(Shows) || Run(own, items[0].gameObject, items[0].transform.position, "Pickup") == null)
                throw new InvalidOperationException("take_from_locker: an item shows or can be taken behind the shut door");

            yield return Click(own, Subject.gameObject, Subject.transform.position, "OpenLocker");
            yield return Wait(() => Heap.ShownCount == items.Count && !Heap.IsMoving, SettleSeconds, "take_from_locker: the whole heap to show");
            LogHeap("client");

            Hand hand = own.GetComponent<Hands>().SelectedHand;
            foreach (Item item in items)
            {
                yield return Click(own, item.gameObject, Middle(item), "Pickup");
                yield return Wait(() => hand.ItemInHand == item, SettleSeconds, $"take_from_locker: {item.name}, clicked where this client sees it, to reach the hand");
                yield return Click(own, Subject.gameObject, Subject.transform.position, "Store:Storage");
                yield return Wait(() => Heap.ShownCount == items.Count && !Heap.IsMoving, SettleSeconds, $"take_from_locker: {item.name} to lie in the heap again");
            }

            yield return Click(own, Subject.gameObject, Subject.transform.position, "OpenLocker");
            yield return AssertShutAway("take_from_locker", timeoutSeconds);
            TestSignal.Emit(Subject, "LockerTaken", items.Count.ToString());
        }

        /// <summary>Client: sees the locker open, then a push shut it: the door falls shut here too and the heap goes out of sight.</summary>
        private static IEnumerator AssertPushedShut(float timeoutSeconds)
        {
            yield return Wait(() => Subject.IsOpen.Value && Heap.ShownCount == Contents.Length, timeoutSeconds, "assert_locker_pushed_shut: the open locker's heap");
            yield return AssertShutAway("assert_locker_pushed_shut", timeoutSeconds);
            TestSignal.Emit(Subject, "LockerSeenPushedShut");
        }

        /// <summary>Client: every item of the dragged locker ends up loose on the floor outside it, in sight and at its own size.</summary>
        private static IEnumerator AssertSpilled(float timeoutSeconds)
        {
            List<Item> items = Storage.Items.ToList();
            yield return Wait(() => Storage.ItemCount == 0, timeoutSeconds, "assert_locker_spilled: the locker to lose its items");
            yield return new WaitForSeconds(ShowSeconds * 0.5f);
            Bounds solid = Subject.GetComponent<Collider>().bounds;
            foreach (Item item in items)
                CheckLoose("assert_locker_spilled", item, solid);

            TestSignal.Emit(Subject, "LockerSeenSpilled", items.Count.ToString());
        }

        private static IEnumerator AssertShutAway(string step, float timeoutSeconds)
        {
            yield return Wait(() => !Subject.IsOpen.Value, timeoutSeconds, $"{step}: the locker to shut");
            yield return Wait(() => Door.IsShut, SettleSeconds, $"{step}: the door to fall on its frame");
            if (Heap.ShownCount != 0 || Storage.Items.Any(Shows))
                throw new InvalidOperationException($"{step}: {Heap.ShownCount} items still show behind the shut door");

            if (Storage.ItemCount != Contents.Length)
                throw new InvalidOperationException($"{step}: {Storage.ItemCount} items are stored, not {Contents.Length}");
        }

        private static void CheckLoose(string step, Item item, Bounds locker)
        {
            if (item.AppliedHolder != null || !Shows(item))
                throw new InvalidOperationException($"{step}: {item.name} isn't lying loose in sight");

            if (locker.Contains(item.transform.position) || item.transform.position.y > 0.6f)
                throw new InvalidOperationException($"{step}: {item.name} isn't on the floor outside the locker, but at {item.transform.position}");

            float size = item.transform.lossyScale.x;
            if (Mathf.Abs(size - 1f) > 0.02f)
                throw new InvalidOperationException($"{step}: {item.name} lies there at {size:F2} of its size");
        }

        private static bool TryFindLocker(Entity own)
        {
            Subject = InstanceFinder.ClientManager.Objects.Spawned.Values
                .Select(spawned => spawned != null ? spawned.GetComponent<Locker>() : null)
                .FirstOrDefault(locker => locker != null && Vector3.Distance(locker.transform.position, own.transform.position) < 1.5f);
            return Subject != null && Storage.ItemCount == Contents.Length;
        }

        /// <summary>Where this peer's heap has each item, to compare the two peers' logs.</summary>
        private static void LogHeap(string peer)
        {
            string places = string.Join(" ", Storage.Items.Select(item =>
                $"{item.ObjectId}:{Subject.transform.InverseTransformPoint(Middle(item)):F2}x{item.transform.lossyScale.x:F2}"));
            Debug.Log($"[locker] {peer} heap {places}");
        }

        private static IEnumerator Click(Entity own, GameObject target, Vector3 point, string interaction)
        {
            float start = Time.time;
            string refusal;
            while ((refusal = Run(own, target, point, interaction)) != null)
            {
                if (Time.time - start > ClickSeconds)
                    throw new InvalidOperationException($"{interaction} on {target.name}: {refusal}");

                yield return null;
            }
        }

        private static string Run(Entity own, GameObject target, Vector3 point, string interaction)
        {
#if UNITY_EDITOR
            return own.GetComponent<InteractionController>().RunInteractionForTesting(target, point, interaction, IntentType.Help);
#else
            return "RunInteractionForTesting is editor-only";
#endif
        }

        private static Vector3 Middle(Item item)
        {
            List<Renderer> looks = Looks(item).ToList();
            if (looks.Count == 0)
                return item.transform.position;

            Bounds bounds = looks[0].bounds;
            looks.ForEach(look => bounds.Encapsulate(look.bounds));
            return bounds.center;
        }

        private static bool Shows(Item item) => Looks(item).Any(look => look.enabled && !look.forceRenderingOff);

        private static IEnumerable<Renderer> Looks(Item item) => item.GetComponentsInChildren<MeshRenderer>()
            .Where(look => !InteractionOutlineView.IsOutlineRenderer(look) && look.GetComponentInParent<Item>() == item);

        private static Entity SpawnDummy(Vector3 at, Vector3 facing)
        {
            at.y = HostBody().transform.position.y;
            return SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(at, Quaternion.LookRotation(facing));
        }

        /// <summary>Server: moves the unowned dummy there at walking pace.</summary>
        private static IEnumerator Walk(Entity dummy, Vector3 to)
        {
            Vector3 from = dummy.transform.position;
            to.y = from.y;
            float length = Vector3.Distance(from, to);
            for (float walked = 0f; walked < length; walked += WalkSpeed * Time.deltaTime)
            {
                dummy.transform.position = Vector3.Lerp(from, to, walked / length);
                yield return null;
            }

            dummy.transform.position = to;
        }

        private static void Despawn(Entity dummy)
        {
            if (dummy != null && dummy.IsSpawned)
                InstanceFinder.ServerManager.Despawn(dummy.gameObject);
        }

        private static void StandAt(Entity body, Vector3 at, Vector3 facing)
        {
            at.y = body.transform.position.y;
            BodyMover.ServerTeleport(body.gameObject, at, Quaternion.LookRotation(facing));
        }

        private static Entity HostBody() => OwnBody();

        private static Entity OwnBody()
        {
            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity entity))
                throw new InvalidOperationException("LockerAutomation: this process has no body");

            return entity;
        }

        private static Entity RemoteBody(string step)
        {
            foreach (Entity body in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
            {
                if (body != null && !body.IsOwner && body.Owner.IsValid)
                    return body;
            }

            throw new InvalidOperationException($"{step}: no remote body");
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
