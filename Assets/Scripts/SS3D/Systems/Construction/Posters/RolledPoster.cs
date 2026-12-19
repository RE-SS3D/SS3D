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
using SS3D.Localization;
using SS3D.Logging;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Construction.Posters
{
    /// <summary>
    /// A rolled-up poster (/tg/ <c>/obj/item/poster</c>): it holds one poster kind, the wall poster's tile asset name, and
    /// hangs it on the face of a finished wall in front of the player (construction.md §9c). Every kind looks the same
    /// rolled up; the name says which it is. Added to the <c>Poster</c> item by <c>PosterPrefabRecipe</c>.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Item))]
    public sealed class RolledPoster : NetworkActor, IInteractionSourceExtension, IExamineNameProvider, IPersistentSetup
    {
        private static readonly Dictionary<string, string> KindTitles = new();

        private readonly SyncVar<string> _kind = new();

        /// <summary>The wall poster this unrolls into: its tile asset name, <see cref="PosterHangRules.DefaultKind"/> when unset.</summary>
        public string Kind => string.IsNullOrEmpty(_kind.Value) ? PosterHangRules.DefaultKind : _kind.Value;

        /// <summary>Server: what this poster holds. The default kind is stored as unset, so a save stays sparse.</summary>
        [Server]
        public void ServerSetKind(string kind) =>
            _kind.Value = string.IsNullOrEmpty(kind) || kind == PosterHangRules.DefaultKind ? string.Empty : kind;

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

        string IExamineNameProvider.ExamineName(string name) => PosterHangRules.ItemTitle(name, TitleOf(Kind));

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

        /// <summary>The poster kind's own examine name ("Lusty Xenomorph"), cached per kind.</summary>
        private static string TitleOf(string kind)
        {
            if (KindTitles.TryGetValue(kind, out string title))
            {
                return title;
            }

            GameObject prefab = PrefabOf(ResolveKind(kind));
            IExaminable examinable = prefab != null ? prefab.GetComponent<IExaminable>() : null;
            ExamineData data = examinable?.GetData();
            title = data != null ? LocalizedTextService.GetString(data.Name) : string.Empty;
            if (!string.IsNullOrEmpty(title))
            {
                KindTitles[kind] = title;
            }

            return title;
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

        private static NetworkObject ActorOf(InteractionEvent interactionEvent)
        {
            if (interactionEvent?.Source is not IGameObjectProvider provider || provider.GameObject == null)
            {
                return null;
            }

            HumanoidBodyStateMachine body = provider.GameObject.GetComponentInParent<HumanoidBodyStateMachine>();
            return body != null ? body.NetworkObject : null;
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

            public override string GetName(InteractionEvent interactionEvent) => "Hang poster";

            public override string GetGenericName() => "PosterHang";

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

                PosterRefusal refusal = Evaluate(interactionEvent, out PlacedTileObject wall, out _, out _);
                if (refusal != PosterRefusal.None)
                {
                    Warn(interactionEvent, refusal);
                    return false;
                }

                bool started = base.Start(interactionEvent, reference);
                if (started && _poster.IsServerInitialized)
                {
                    PosterAudio.ServerPlayHang(ConstructionApply.GridWorld(wall) + (Vector3.up * 1.2f));
                }

                return started;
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
                    || !tiles.Construction.TryPlaceTile(kind, ConstructionApply.GridWorld(wall), face, replaceExisting: false).Success)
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
                NetworkObject actor = ActorOf(interactionEvent);
                if (wall == null || actor == null)
                {
                    return PosterRefusal.NotInLine;
                }

                if (!PosterHangRules.IsFinishedWall(wall.GenericType, wall.NameString))
                {
                    return PosterRefusal.NotAFinishedWall;
                }

                if (!PosterHangRules.TryFaceFor(wall.WorldOrigin, TileRelocation.CellAt(actor.transform.position), out face))
                {
                    return PosterRefusal.NotInLine;
                }

                kind = ResolveKind(_poster.Kind);
                TileMap map = SubSystems.TryGet(out TileSubSystem tiles) ? tiles.CurrentMap : null;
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
                NetworkObject actor = ActorOf(interactionEvent);
                if (actor != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
                {
                    messages.Warn(PosterHangRules.MessageKey(refusal), actor);
                }
            }
        }
    }
}
