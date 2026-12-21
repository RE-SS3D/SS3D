#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FishNet;
using FishNet.Object;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities;
using SS3D.Systems.Furniture;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:stored-out-of-range (contributor-scale debt Phase D, step 1): stored items reach a client
    /// whose observer range doesn't take in their container (tile objects carry a GridCondition, items carry none). Such an
    /// item names a container this client hasn't spawned; it must stay hidden until the container arrives, then sit in it,
    /// and go back to hidden when the container leaves again. The host places a filled locker, an SMES (five megacells) and
    /// an APC (one cell) far out in space and moves the client's body to them and away; the client checks what it sees.
    /// </summary>
    public sealed class StoredOutOfRangeAutomation : IRemoteProofSteps
    {
        /// <summary>Where the storage goes: far past the HashGrid's reach (accuracy 32, so about 48 m) from the test room.</summary>
        private static readonly Vector3 StorageSpot = new(150f, 0f, 0f);

        private static readonly Vector3 SmesOffset = new(2f, 0f, 0f);
        private static readonly Vector3 ApcOffset = new(-2f, 0f, 0f);
        private static readonly Vector3 ClientOffset = new(0f, 0f, -2f);

        /// <summary>Within this of the client's body, a container counts as the storage it was moved to, metres.</summary>
        private const float NearMetres = 20f;

        /// <summary>How far from the storage the body counts as home, metres; the HashGrid reaches about 48.</summary>
        private const float FarMetres = 100f;

        /// <summary>How long a near or far view has to hold before it counts, seconds.</summary>
        private const float SteadySeconds = 2f;

        private static readonly string[] Contents =
            { Items.Medkit, Items.BikeHorn, Items.Crowbar, Items.BikeHorn, Items.Crowbar, Items.Crowbar };

        /// <summary>
        /// The locker's contents, the SMES's five megacells and the APC's cell: what the storage itself holds. What the medkit
        /// holds is not counted, since the medkit reaches every client and so its contents never wait.
        /// </summary>
        private const int MinStored = 6 + SmesBattery.CellCount + 1;

        private const int MinContainers = 3;

        /// <summary>Host: where the client's body stood before it was first moved, so "away" has somewhere to go.</summary>
        private static Vector3 Home;

        /// <summary>Host: the connections made invincible for the time in space, cleared again by the last step.</summary>
        private static readonly HashSet<int> Shielded = new();

        /// <summary>Client: the object ids of what the storage held when last in range, so a later check can tell none went missing.</summary>
        private static readonly HashSet<int> Stored = new();

        public bool Handles(string opcode) => opcode is "place_far_storage" or "move_client_to_storage" or "move_client_home"
            or "clear_far_storage" or "wait_client_settled" or "assert_stored_far" or "assert_stored_near";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "place_far_storage" => Place(),
            "move_client_to_storage" => Move(StorageSpot + ClientOffset, "move_client_to_storage", timeoutSeconds),
            "move_client_home" => Move(Home, "move_client_home", timeoutSeconds),
            "clear_far_storage" => Clear(),
            "wait_client_settled" => Wait(ClientSettled, timeoutSeconds, () => "wait_client_settled: the rejoined client observing its body"),
            "assert_stored_far" => AssertFar(timeoutSeconds),
            "assert_stored_near" => AssertNear(timeoutSeconds),
            _ => throw new InvalidOperationException($"StoredOutOfRangeAutomation has no step {opcode}"),
        };

        /// <summary>Server: places the locker, SMES and APC at <see cref="StorageSpot"/> and fills the locker.</summary>
        private static IEnumerator Place()
        {
            Entity client = RemoteBody("place_far_storage");
            Home = client.transform.position;
            Shield(client);

            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            AttachedContainer locker = PlaceTile(tiles, "Locker", StorageSpot).GetComponentInChildren<LockerContents>()
                .GetComponent<AttachedContainer>();
            PlaceTile(tiles, "SMES", StorageSpot + SmesOffset);
            PlaceTile(tiles, "APC", StorageSpot + ApcOffset);

            foreach (string item in Contents)
            {
                if (SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(item, locker) == null)
                    throw new InvalidOperationException($"place_far_storage: {item} didn't go in the locker");
            }

            yield return new WaitForSeconds(1f);
            TestSignal.Emit(locker, "FarStoragePlaced", StorageSpot.ToString());
        }

        private static GameObject PlaceTile(TileSubSystem tiles, string asset, Vector3 at)
        {
            PlaceResult placed = tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset(asset), at, Direction.North,
                replaceExisting: false, skipBuildCheck: true);
            if (!placed.Success || placed.Instance == null)
                throw new InvalidOperationException($"place_far_storage: no {asset} placed at {at}");

            return placed.Instance;
        }

        /// <summary>
        /// Server: puts the client's body at <paramref name="at"/>, invincible so open space doesn't harm it. After a rejoin
        /// it waits for the login to hand the body back first.
        /// </summary>
        private static IEnumerator Move(Vector3 at, string step, float timeoutSeconds)
        {
            yield return Wait(() => TryGetRemoteBody(out _), timeoutSeconds, () => $"{step}: the client's body");
            Entity client = RemoteBody(step);
            Shield(client);
            BodyMover.ServerTeleport(client.gameObject, at, Quaternion.identity);
            yield return new WaitForSeconds(1f);
            TestSignal.Emit(client, "ClientMoved", at.ToString());
        }

        /// <summary>Server: brings the client home and drops the invincibility this run gave it.</summary>
        private static IEnumerator Clear()
        {
            // The client may have finished and left already; its body stays where it is then.
            if (TryGetRemoteBody(out Entity client))
                BodyMover.ServerTeleport(client.gameObject, Home, Quaternion.identity);

            foreach (int clientId in Shielded)
                EntityInvincibility.SetServer(clientId, false);

            Shielded.Clear();
            yield return null;
        }

        /// <summary>
        /// Server: the client is back in the game: it has loaded the scenes and observes its own body again, so its next
        /// check sees the world the host moves it through. A rejoin under load takes longer than any fixed wait.
        /// </summary>
        private static bool ClientSettled() => TryGetRemoteBody(out Entity body) && body.Owner.IsActive
            && body.Owner.LoadedStartScenes() && body.NetworkObject.Observers.Contains(body.Owner);

        /// <summary>A reconnect is a new connection, so each move shields whoever owns the body now.</summary>
        private static void Shield(Entity client)
        {
            EntityInvincibility.SetServer(client.Owner.ClientId, true);
            Shielded.Add(client.Owner.ClientId);
        }

        /// <summary>
        /// Client: the storage is out of range, so its items name containers this client hasn't spawned. Every one of them is
        /// here and hidden.
        /// </summary>
        private static IEnumerator AssertFar(float timeoutSeconds)
        {
            Item[] pending = Array.Empty<Item>();
            string missing = null;
            yield return Wait(() => Away(out pending, out missing), timeoutSeconds,
                () => $"assert_stored_far: the storage's items waiting for their containers ({pending.Length} waiting{missing})", SteadySeconds);

            Item shown = pending.FirstOrDefault(item => !IsHidden(item));
            if (shown != null)
                throw new InvalidOperationException($"assert_stored_far: {shown.Describe()} names an unspawned container but renders at {shown.transform.position}");

            TestSignal.Emit(pending[0], "StoredSeenFar", pending.Length.ToString());
        }

        /// <summary>
        /// Client: the storage is in range. Each container near this body has spawned, holds its items parented under it, and
        /// hides them where it hides what it holds; nothing near names a container that isn't here.
        /// </summary>
        private static IEnumerator AssertNear(float timeoutSeconds)
        {
            string seen = "nothing yet";
            AttachedContainer[] near = Array.Empty<AttachedContainer>();
            yield return Wait(() => Settled(out near, out seen), timeoutSeconds, () => $"assert_stored_near: the storage in place ({seen})", SteadySeconds);

            Stored.Clear();
            foreach (Item item in near.Where(IsStorage).SelectMany(container => container.Items).Where(item => item != null))
                Stored.Add(item.ObjectId);

            TestSignal.Emit(near[0], "StoredSeenNear", seen);
        }

        /// <summary>
        /// Out of range: before the storage was first seen, at least <see cref="MinStored"/> items wait for a container;
        /// after, every item it held is still here and waits.
        /// </summary>
        private static bool Away(out Item[] pending, out string missing)
        {
            pending = SpawnedItems().Where(IsPending).ToArray();
            missing = "";

            // The body has to have arrived home here first: on the way out, the hide can reach this client before the move
            // does, and a check that passed then would run ahead of the host.
            if (!TryGetOwnBody(out Entity own) || Vector3.Distance(own.transform.position, StorageSpot) < FarMetres)
            {
                missing = ", the body not home yet";
                return false;
            }

            if (Stored.Count == 0)
                return pending.Length >= MinStored;

            HashSet<int> waiting = pending.Select(item => item.ObjectId).ToHashSet();
            int[] absent = Stored.Where(id => !waiting.Contains(id)).ToArray();
            missing = absent.Length == 0 ? "" : $", {absent.Length} of the storage's {Stored.Count} not waiting here";
            return absent.Length == 0;
        }

        private static bool Settled(out AttachedContainer[] near, out string seen)
        {
            near = Array.Empty<AttachedContainer>();
            if (!TryGetOwnBody(out Entity own))
            {
                seen = "no body of its own";
                return false;
            }

            Vector3 body = own.transform.position;
            near = InstanceFinder.ClientManager.Objects.Spawned.Values
                .Where(spawned => spawned != null && spawned.GetComponentInParent<Entity>() == null
                    && Vector3.Distance(spawned.transform.position, body) < NearMetres)
                .SelectMany(spawned => spawned.GetComponentsInChildren<AttachedContainer>(true))
                .Where(container => container.NetworkObject != null && container.NetworkObject.IsSpawned)
                .Where(container => !container.Empty)
                .Distinct()
                .ToArray();
            AttachedContainer[] storage = near.Where(IsStorage).ToArray();
            int stored = storage.Sum(container => container.ItemCount);
            seen = $"{storage.Length} filled storage containers, {stored} items, body at {body}, {SpawnedItems().Count(IsPending)} items waiting";
            if (storage.Length < MinContainers || stored < MinStored)
                return false;

            foreach (AttachedContainer container in near)
            {
                foreach (Item item in container.Items)
                {
                    if (item == null)
                        continue;

                    if (item.AppliedHolder != container || !item.transform.IsChildOf(container.transform))
                    {
                        seen = $"{item.Describe()} isn't in {container.name} here (applied {(item.AppliedHolder ? item.AppliedHolder.name : "none")}, parent {item.transform.parent?.name})";
                        return false;
                    }

                    if (container.HideItems && !container.GetComponent<LockerContents>() && !IsHidden(item))
                    {
                        seen = $"{item.Describe()} renders in {container.name}, which hides what it holds";
                        return false;
                    }
                }
            }

            Item stray = SpawnedItems().Where(IsPending).FirstOrDefault(item => Vector3.Distance(item.transform.position, body) < NearMetres);
            if (stray != null)
            {
                seen = $"{stray.Describe()} still names a container that isn't here";
                return false;
            }

            // A shut locker shows none of its heap.
            LockerContents heap = near.Select(container => container.GetComponent<LockerContents>()).FirstOrDefault(found => found != null);
            if (heap != null && !heap.GetComponentInParent<Locker>().IsOpen.Value)
            {
                Item visible = heap.GetComponent<AttachedContainer>().Items.FirstOrDefault(item => item != null && !IsHidden(item));
                if (visible != null)
                {
                    seen = $"{visible.Describe()} renders in a shut locker";
                    return false;
                }
            }

            return true;
        }

        /// <summary>A container of the placed storage itself, not one inside an item it holds.</summary>
        private static bool IsStorage(AttachedContainer container) => container.GetComponentInParent<Item>(true) == null;

        private static IEnumerable<Item> SpawnedItems() => InstanceFinder.ClientManager.Objects.Spawned.Values
            .Where(spawned => spawned != null)
            .Select(spawned => spawned.GetComponent<Item>())
            .Where(item => item != null);

        /// <summary>Names a container that this client hasn't spawned.</summary>
        private static bool IsPending(Item item) => item.Holder.Kind == HolderKind.Container && item.Container == null;

        /// <summary>Hidden: none of the item's own renderers draws. Renderers of an object it holds answer for themselves.</summary>
        private static bool IsHidden(Item item)
        {
            if (item.IsShown)
                return false;

            NetworkObject self = item.NetworkObject;
            return item.GetComponentsInChildren<Renderer>(true)
                .Where(renderer => renderer.GetComponentInParent<NetworkObject>(true) == self)
                .All(renderer => renderer.forceRenderingOff || !renderer.enabled || !renderer.gameObject.activeInHierarchy);
        }

        private static bool TryGetOwnBody(out Entity body) =>
            SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out body);

        private static Entity RemoteBody(string step) =>
            TryGetRemoteBody(out Entity body) ? body : throw new InvalidOperationException($"{step}: no remote body");

        private static bool TryGetRemoteBody(out Entity remote)
        {
            foreach (Entity body in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
            {
                if (body != null && !body.IsOwner && body.Owner.IsValid)
                {
                    remote = body;
                    return true;
                }
            }

            remote = null;
            return false;
        }

        /// <summary>
        /// Waits for <paramref name="condition"/> to hold for <paramref name="steadySeconds"/> in a row. A server teleport can
        /// be undone on the owning client for a moment, and a check that passed then would run ahead of the host.
        /// </summary>
        private static IEnumerator Wait(Func<bool> condition, float timeoutSeconds, Func<string> label, float steadySeconds = 0f)
        {
            float start = Time.time;
            float heldSince = -1f;
            while (true)
            {
                if (!condition())
                    heldSince = -1f;
                else if (heldSince < 0f)
                    heldSince = Time.time;

                if (heldSince >= 0f && Time.time - heldSince >= steadySeconds)
                    yield break;

                if (Time.time - start > timeoutSeconds)
                    throw new TimeoutException($"Timed out after {timeoutSeconds}s waiting for {label()}");

                yield return null;
            }
        }
    }
}
