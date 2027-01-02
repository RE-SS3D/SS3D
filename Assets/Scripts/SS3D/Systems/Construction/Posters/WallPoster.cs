using FishNet;
using FishNet.Object;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Assembly;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Construction.Posters
{
    /// <summary>
    /// A poster on a wall (/tg/ <c>/obj/structure/sign/poster</c>): wirecutters take it down whole and hand it back rolled
    /// up, and a bare hand rips it down for good, leaving a <see cref="RippedPoster"/> (construction.md §9c). Both take a few seconds, only from the
    /// floor in front of it. Plain MonoBehaviour, so adding it leaves the prefab's NetworkObject as it was;
    /// <c>PosterPrefabRecipe</c> puts it on every wall poster.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlacedTileObject))]
    public sealed class WallPoster : MonoBehaviour, IInteractionTarget, IGameObjectProvider
    {
        [SerializeField]
        [Tooltip("The ripped poster a bare hand leaves; empty is the portrait one. PosterPrefabRecipe sets it on landscape posters.")]
        private string _rippedTile;

        private PlacedTileObject _placed;

        public GameObject GameObject => gameObject;

        /// <summary>The tile a rip leaves here: the remnant shaped like this poster.</summary>
        public string RippedTile => string.IsNullOrEmpty(_rippedTile) ? RippedPoster.VerticalTileName : _rippedTile;

        private PlacedTileObject Placed => _placed != null ? _placed : _placed = GetComponent<PlacedTileObject>();

        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => new IInteraction[]
        {
            new TakeDownInteraction(this),
            new RipInteraction(this),
        };

        private bool InFront(InteractionEvent interactionEvent, out NetworkObject actor) =>
            PosterMount.InFront(Placed, interactionEvent, out actor);

        /// <summary>Wirecutters take the poster down whole, rolled up into a free hand, after a few seconds' work.</summary>
        /// <remarks>Redeclares <see cref="IInteraction"/> so <see cref="Priority"/> reaches interface dispatch.</remarks>
        private sealed class TakeDownInteraction : DelayedInteraction, IInteraction, IToolInteraction
        {
            private readonly WallPoster _poster;

            public TakeDownInteraction(WallPoster poster)
            {
                _poster = poster;
                Delay = PosterHangRules.TakeDownSeconds;
                CheckInterval = 0.2f;
            }

            public int Priority => 40;

            public override InteractionClip Clip => InteractionClip.WallWork;

            public override string GetName(InteractionEvent interactionEvent) => "Take down poster";

            public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

            public override bool CanInteract(InteractionEvent interactionEvent)
            {
                Hand hand = PosterMount.HandOf(interactionEvent);
                return _poster != null && hand != null && interactionEvent.Source is Item held && held == hand.ItemInHand
                    && AssemblyToolCheck.MatchesTool(held, AssemblyToolKind.Wirecutters)
                    && _poster.InFront(interactionEvent, out _) && InteractionExtensions.RangeCheck(interactionEvent);
            }

            public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (!CanInteract(interactionEvent))
                {
                    return false;
                }

                AssemblyToolAudio.ServerPlayWirecutters(_poster.transform.position);
                return base.Start(interactionEvent, reference);
            }

            public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
            {
            }

            protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (!InstanceFinder.IsServerStarted || !_poster.InFront(interactionEvent, out NetworkObject actor))
                {
                    return;
                }

                string kind = _poster.Placed.NameString;
                Vector3 wall = _poster.transform.position;
                if (!PosterMount.ServerClear(_poster.Placed))
                {
                    return;
                }

                AssemblyToolAudio.ServerPlayWirecutters(wall);
                Vector3 feet = actor.transform.position;
                Item rolled = AssemblyItemSpawner.SpawnDropped(PosterHangRules.ItemName, 1, feet);
                if (rolled == null)
                {
                    return;
                }

                if (rolled.TryGetComponent(out RolledPoster poster))
                {
                    poster.ServerSetKind(kind);
                }

                AssemblyItemSpawner.GiveOrDrop(rolled, PosterMount.HandOf(interactionEvent), feet);
            }
        }

        /// <summary>
        /// An empty hand rips the poster down after a few seconds' work, leaving its torn edges on the wall as a
        /// <see cref="RippedPoster"/> and its scraps at the player's feet (/tg/ <c>attack_hand</c>, <c>tear_poster</c>).
        /// </summary>
        /// <remarks>Redeclares <see cref="IInteraction"/> so <see cref="Priority"/> reaches interface dispatch.</remarks>
        private sealed class RipInteraction : DelayedInteraction, IInteraction
        {
            private readonly WallPoster _poster;

            public RipInteraction(WallPoster poster)
            {
                _poster = poster;
                Delay = PosterHangRules.RipSeconds;
                CheckInterval = 0.2f;
            }

            public int Priority => 40;

            public override InteractionClip Clip => InteractionClip.WallWork;

            public override string GetName(InteractionEvent interactionEvent) => "Rip down poster";

            public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Discard;

            public override bool CanInteract(InteractionEvent interactionEvent) =>
                _poster != null && interactionEvent.Source is Hand hand && hand.IsEmpty()
                && _poster.InFront(interactionEvent, out _) && InteractionExtensions.RangeCheck(interactionEvent);

            public override bool Start(InteractionEvent interactionEvent, InteractionReference reference) =>
                CanInteract(interactionEvent) && base.Start(interactionEvent, reference);

            public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
            {
            }

            protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (!InstanceFinder.IsServerStarted || !_poster.InFront(interactionEvent, out NetworkObject actor))
                {
                    return;
                }

                PlacedTileObject placed = _poster.Placed;
                string kind = placed.NameString;
                var wall = new TileCoord(placed.MapId, placed.WorldOrigin);
                Direction face = placed.Direction;
                string remnant = _poster.RippedTile;
                Vector3 sound = _poster.transform.position;
                if (!PosterMount.ServerClear(placed))
                {
                    return;
                }

                if (SubSystems.TryGet(out ActionMessageSubSystem messages))
                {
                    messages.Narrate(ActionMessageKeys.PosterRip, actor, null, null, ActionVisibility.Public);
                }

                PosterAudio.ServerPlayRip(sound);
                RippedPoster.ServerPlace(wall, face, kind, remnant, actor.transform.position);
            }
        }
    }
}
