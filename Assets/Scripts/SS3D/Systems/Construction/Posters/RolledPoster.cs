using System;
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Logging;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Construction.Posters
{
    /// <summary>
    /// A rolled-up poster (/tg/ <c>/obj/item/poster</c>): it holds one poster kind, the wall poster's tile asset name, and
    /// hangs it on the face of a finished wall in front of the player (construction.md §9c). The roll and its inventory icon
    /// show that poster's print, and the name says which it is. Added to the <c>Poster</c> item by <c>PosterPrefabRecipe</c>.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Item))]
    public sealed class RolledPoster : NetworkActor, IInteractionSourceExtension, IPersistentSetup
    {
        private readonly SyncVar<string> _kind = new();

        private Material _ownMaterial;

        /// <summary>The wall poster this unrolls into: its tile asset name, <see cref="PosterHangRules.DefaultKind"/> when unset.</summary>
        public string Kind => string.IsNullOrEmpty(_kind.Value) ? PosterHangRules.DefaultKind : _kind.Value;

        /// <summary>Server: what this poster holds. The default kind is stored as unset, so a save stays sparse.</summary>
        public void ServerSetKind(string kind)
        {
            // FishNet's [Server] does nothing in builds; a save restores this before the object spawns, when FishNet hasn't
            // initialized it and NetworkObject is still null, so only a client-only copy is refused.
            if (NetworkObject != null && NetworkObject.IsClientOnlyInitialized)
            {
                return;
            }

            _kind.Value = string.IsNullOrEmpty(kind) || kind == PosterHangRules.DefaultKind ? string.Empty : kind;
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _kind.OnChange += HandleKindChanged;
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            ShowPrint();
        }

        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            if (targets == null)
            {
                return;
            }

            foreach (IInteractionTarget target in targets)
            {
                if (WallOf(target) == null)
                {
                    continue;
                }

                HangInteraction hang = new(this);
                if (hang.CanInteract(context.WithTarget(target)))
                {
                    interactions.Add(new InteractionEntry(target, hang));
                }

                return;
            }
        }

        string IPersistentSetup.SetupKey => "poster.kind";

        string IPersistentSetup.CaptureSetup() =>
            string.IsNullOrEmpty(_kind.Value) ? null : JsonUtility.ToJson(new KindSetup { kind = _kind.Value });

        void IPersistentSetup.RestoreSetup(string json) =>
            ServerSetKind(string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<KindSetup>(json).kind);

        /// <summary>
        /// The tile asset for <paramref name="kind"/>, falling back to the default kind (with a warning) when a save names one
        /// that no longer exists. Null only when the tile system isn't up.
        /// </summary>
        public static TileObjectSo ResolveKind(string kind)
        {
            if (!SubSystems.TryGet(out TileSubSystem tiles))
            {
                return null;
            }

            if (tiles.GetAsset(kind) is TileObjectSo found && IsPosterKind(found))
            {
                return found;
            }

            Log.Warning(typeof(RolledPoster), $"Unknown poster kind {kind}; using {PosterHangRules.DefaultKind}");
            return tiles.GetAsset(PosterHangRules.DefaultKind) as TileObjectSo;
        }

        /// <summary>Whether <paramref name="tile"/> is a wall poster: a wall mount whose prefab carries <see cref="WallPoster"/>.</summary>
        public static bool IsPosterKind(TileObjectSo tile)
        {
            GameObject prefab = PrefabOf(tile);
            return prefab != null && prefab.GetComponent<WallPoster>() != null;
        }

        /// <summary>The wall poster prefab for <paramref name="kind"/> (resolved as <see cref="ResolveKind"/> does).</summary>
        public static GameObject PrefabOfKind(string kind) => PrefabOf(ResolveKind(kind));

        /// <summary>
        /// Draws <paramref name="kind"/>'s print on <paramref name="paper"/>, or <paramref name="fallback"/> when it has none;
        /// true when that changed what it shows. Every poster mesh, the roll and the torn strips included, lays the print out on
        /// the same 0–1 UVs.
        /// </summary>
        internal static bool DrawPrint(MeshRenderer paper, string kind, Material fallback)
        {
            GameObject poster = PrefabOfKind(kind);
            MeshRenderer hung = poster != null ? poster.GetComponentInChildren<MeshRenderer>() : null;
            Material print = hung != null && hung.sharedMaterial != null ? hung.sharedMaterial : fallback;
            if (paper.sharedMaterial == print)
            {
                return false;
            }

            paper.sharedMaterial = print;
            return true;
        }

        private static GameObject PrefabOf(TileObjectSo tile) =>
            tile != null && tile.PrefabAsset != null ? Assets.Get<GameObject>(tile.PrefabAsset) : null;

        /// <summary>The wall turf behind <paramref name="target"/>, or null when it isn't a wall.</summary>
        private static PlacedTileObject WallOf(IInteractionTarget target)
        {
            GameObject gameObject = target?.GetGameObject();
            PlacedTileObject placed = gameObject != null ? gameObject.GetComponentInParent<PlacedTileObject>() : null;
            return placed != null && placed.Layer == TileLayer.Turf && placed.GenericType == TileObjectGenericType.Wall
                ? placed
                : null;
        }

        private void HandleKindChanged(string previous, string next, bool asServer)
        {
            if (!asServer)
            {
                ShowPrint();
            }
        }

        /// <summary>Every client: the roll shows the print of the poster it holds, in the hand and in the slot that shows it.</summary>
        private void ShowPrint()
        {
            if (!TryGetComponent(out MeshRenderer roll))
            {
                return;
            }

            if (_ownMaterial == null)
            {
                _ownMaterial = roll.sharedMaterial;
            }

            if (!DrawPrint(roll, Kind, _ownMaterial) || !TryGetComponent(out Item item))
            {
                return;
            }

            // The icon is a picture of the roll, drawn once: drop it, and a content change makes the slot showing it ask again.
            item.ItemSprite = null;
            AttachedContainer holder = item.Container;
            if (holder != null)
            {
                holder.InvokeOnContentChanged(item, item, ContainerChangeType.None);
            }
        }

        [Serializable]
        private struct KindSetup
        {
            public string kind;
        }

        /// <summary>
        /// Unroll the held poster on the wall face in front of the player (/tg/ <c>interact_with_atom</c>). It is offered on
        /// any wall in reach, so a refusal can say why (/tg/'s balloon alerts); the poster stays in the hand until it is up.
        /// </summary>
        private sealed class HangInteraction : DelayedInteraction, IHeldItemInteraction, IPlaceInteraction
        {
            private readonly RolledPoster _poster;

            public HangInteraction(RolledPoster poster)
            {
                _poster = poster;
                Delay = PosterHangRules.HangSeconds;
                CheckInterval = 0.2f;
            }

            /// <summary>Above the construction steps (35): a poster used on a wall means hanging it.</summary>
            public int Priority => 36;

            public override InteractionClip Clip => InteractionClip.WallWork;

            public override string GetName(InteractionEvent interactionEvent) => "Hang poster";

            public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Construct;

            public override bool CanInteract(InteractionEvent interactionEvent) =>
                Held(interactionEvent, out _) && WallOf(interactionEvent.Target) != null
                && InteractionExtensions.RangeCheck(interactionEvent);

            public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (!CanInteract(interactionEvent))
                {
                    return false;
                }

                PosterRefusal refusal = Evaluate(interactionEvent, out _, out _, out _);
                if (refusal != PosterRefusal.None)
                {
                    Warn(interactionEvent, refusal);
                    return false;
                }

                // Silent: /tg/'s poster_being_created.ogg is a mechanical whir that doesn't fit paper (owner, 2026-12-19).
                return base.Start(interactionEvent, reference);
            }

            protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (!_poster.IsServerInitialized || !Held(interactionEvent, out Item item))
                {
                    return;
                }

                PosterRefusal refusal = Evaluate(interactionEvent, out PlacedTileObject wall, out Direction face, out TileObjectSo kind);
                if (refusal != PosterRefusal.None)
                {
                    Warn(interactionEvent, refusal);
                    return;
                }

                if (!SubSystems.TryGet(out TileSubSystem tiles)
                    || !tiles.Construction.On(wall.MapId).TryPlaceTile(kind, ConstructionApply.GridWorld(wall), face, replaceExisting: false).Success)
                {
                    Warn(interactionEvent, PosterRefusal.NoRoom);
                    return;
                }

                item.Delete();
            }

            public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
            {
            }

            /// <summary>
            /// The server's checks, at the start and again when the poster goes up: the player stands in line with a face of a
            /// finished wall, and the map would take this poster there.
            /// </summary>
            private PosterRefusal Evaluate(InteractionEvent interactionEvent, out PlacedTileObject wall, out Direction face,
                out TileObjectSo kind)
            {
                wall = WallOf(interactionEvent.Target);
                face = Direction.North;
                kind = null;
                NetworkObject actor = InteractionActor.Of(interactionEvent);
                if (wall == null || actor == null)
                {
                    return PosterRefusal.NotInLine;
                }

                if (!PosterHangRules.IsFinishedWall(wall.GenericType, wall.NameString))
                {
                    return PosterRefusal.NotAFinishedWall;
                }

                if (!PosterHangRules.TryFaceFor(wall.WorldOrigin, TileRelocation.CellAt(TileMaps.MapOf(wall), actor.transform.position), out face))
                {
                    return PosterRefusal.NotInLine;
                }

                kind = ResolveKind(_poster.Kind);
                TileMap map = TileMaps.MapOf(wall);
                if (kind == null || map == null
                    || map.EvaluateBuild(kind, ConstructionApply.GridWorld(wall), face, replaceExisting: false).Length > 0)
                {
                    return PosterRefusal.NoRoom;
                }

                return PosterRefusal.None;
            }

            private bool Held(InteractionEvent interactionEvent, out Item item)
            {
                item = null;
                Hand hand = interactionEvent?.Source?.GetRootSource() as Hand;
                if (_poster == null || hand == null || interactionEvent.Source is not Item held || held != hand.ItemInHand
                    || held.gameObject != _poster.gameObject)
                {
                    return false;
                }

                item = held;
                return true;
            }

            private static void Warn(InteractionEvent interactionEvent, PosterRefusal refusal)
            {
                NetworkObject actor = InteractionActor.Of(interactionEvent);
                if (actor != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
                {
                    messages.Warn(PosterHangRules.MessageKey(refusal), actor);
                }
            }
        }
    }
}
