#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using System.Diagnostics;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Logging;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// Development builds only: checks, a few items a frame, that each item sits where its own replicated holder says.
    /// That means the applied holder matches the holder, a stored item hangs under its container's object, and the shown
    /// state is the one <see cref="ItemPlacementApplier"/> derives. An item still on its way (a locker's heap settling) is
    /// skipped. On the server a held item is kinematic and its replicated anchor matches its holds (<see cref="ItemHolds"/>),
    /// and a loose item is on the map, so a save keeps it and a reset takes it away: a release that skipped
    /// <see cref="ItemLifecycle"/> shows here (Roslyn catches the explicit ones, SS3D0009).
    /// <para>
    /// It only logs, once per item and kind of mismatch, as <c>[ItemPlacement] diverged</c>. A line in
    /// known_unity_bad.patterns follows once it has run quiet (contributor-scale debt D-23).
    /// </para>
    /// </summary>
    public sealed class ItemPlacementCheck : MonoBehaviour
    {
        /// <summary>Items checked per frame, round-robin.</summary>
        private const int PerFrame = 32;

        private static readonly List<Item> Items = new();
        private static readonly HashSet<Item> Tracked = new();
        private static readonly Dictionary<Item, string> Reported = new();
        private static int Next;

        [Conditional("DEVELOPMENT_BUILD"), Conditional("UNITY_EDITOR")]
        internal static void Track(Item item)
        {
            if (Tracked.Add(item))
            {
                Items.Add(item);
            }
        }

        [Conditional("DEVELOPMENT_BUILD"), Conditional("UNITY_EDITOR")]
        internal static void Untrack(Item item)
        {
            if (Tracked.Remove(item))
            {
                Items.Remove(item);
                Reported.Remove(item);
            }
        }

        private void Update()
        {
            for (int checkedItems = 0; checkedItems < PerFrame && Items.Count > 0; checkedItems++)
            {
                Next %= Items.Count;
                Item item = Items[Next];
                if (item == null)
                {
                    Tracked.Remove(item);
                    Reported.Remove(item);
                    Items.RemoveAt(Next);
                    continue;
                }

                Next++;
                Check(item);
            }
        }

        private static void Check(Item item)
        {
            string mismatch = Mismatch(item);
            if (mismatch == null)
            {
                Reported.Remove(item);
                return;
            }

            if (Reported.TryGetValue(item, out string last) && last == mismatch)
            {
                return;
            }

            Reported[item] = mismatch;
            Log.Warning(item, "[ItemPlacement] diverged: {Item} {Mismatch}", Logs.Generic, item.Describe(), mismatch);
        }

        /// <summary>What differs between the item's holder and where it is on this peer; null when nothing does.</summary>
        private static string Mismatch(Item item)
        {
            // An item on its way off the network (a body's contents at its despawn) is where it was left.
            if (!item.IsSpawned || item.Deleting)
            {
                return null;
            }

            AppliedPlacement state = item.Placement;
            ItemHolder holder = item.Holder;
            AttachedContainer target = ItemPlacementApplier.ContainerOf(holder, state);
            bool pending = holder.Kind == HolderKind.Container && target == null;
            if (state.Kind != holder.Kind || !ReferenceEquals(state.Applied, target) || state.Pending != pending)
            {
                return $"is applied as {state.Kind} {(state.Applied ? state.Applied.name : "-")}{(state.Pending ? " (pending)" : "")} but its holder is {holder}";
            }

            if (target != null && target.Presenter != null && target.Presenter.IsMoving(item))
            {
                return null;
            }

            if (target != null && target.AttachItems && target.NetworkObject != null
                && !item.transform.IsChildOf(target.NetworkObject.transform))
            {
                return $"is in {target.name} but hangs under {(item.transform.parent ? item.transform.parent.name : "the scene root")}";
            }

            bool shown = ItemPlacementApplier.ComputeShown(item);
            if (state.Shown != shown)
            {
                return $"is {(state.Shown ? "shown" : "hidden")} but its holder says {(shown ? "shown" : "hidden")}";
            }

            return item.IsServerInitialized ? HoldMismatch(item) ?? MapMismatch(item) : null;
        }

        /// <summary>Server: a held item is kinematic, and the replicated anchor matches its holds.</summary>
        private static string HoldMismatch(Item item)
        {
            ItemHolds holds = item.Holds;
            if (item.Anchored != (holds != ItemHolds.None))
            {
                return $"reads as {(item.Anchored ? "anchored" : "loose")} but its holds are {holds}";
            }

            return holds != ItemHolds.None && item.TryGetComponent(out Rigidbody body) && !body.isKinematic
                ? $"is held ({holds}) but physical"
                : null;
        }

        /// <summary>Server: a loose item belongs to the loaded map, if it has a map asset (a severed limb has none).</summary>
        private static string MapMismatch(Item item)
        {
            if (item.Holder.Kind != HolderKind.None || !item.IsSceneInstance
                || !SubSystems.TryGet(out TileSubSystem tiles) || tiles.CurrentMap == null
                || (item.TryGetComponent(out PlacedItemObject placed) && placed.Owner == tiles.CurrentMap))
            {
                return null;
            }

            // By id, which logs nothing: a burst body's parts have no map asset, and each is asked about every few frames.
            return item.Asset != null && tiles.GetAssetById(item.Asset.Id) is ItemObjectSo
                ? "is loose but not on the map (released without ItemLifecycle)"
                : null;
        }

        [SessionReset(StateScope.Round)]
        private static int ResetStatics()
        {
            int found = Items.Count + Tracked.Count + Reported.Count;
            Items.Clear();
            Tracked.Clear();
            Reported.Clear();
            Next = 0;
            return found;
        }

#if DEVELOPMENT_BUILD || UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Begin()
        {
            if (StandaloneSceneMarker.IsLoaded)
            {
                return;
            }

            var host = new GameObject(nameof(ItemPlacementCheck)) { hideFlags = HideFlags.HideInHierarchy };
            SessionScope.KeepAcrossScenes(host, typeof(ItemPlacementCheck));
            host.AddComponent<ItemPlacementCheck>();
        }
#endif
    }
}
