using FishNet;
using FishNet.Object;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Assembly;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Construction.Posters
{
    /// <summary>
    /// A poster on a wall (/tg/ <c>/obj/structure/sign/poster</c>): wirecutters take it down whole and hand it back rolled
    /// up, and a bare hand rips it down for good (construction.md §9c). Both only from the floor in front of it. Plain
    /// MonoBehaviour, so adding it leaves the prefab's NetworkObject as it was; <c>PosterPrefabRecipe</c> puts it on every
    /// wall poster.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlacedTileObject))]
    public sealed class WallPoster : MonoBehaviour, IInteractionTarget, IGameObjectProvider, IExamineDescriptionProvider
    {
        /// <summary>Examine table key of the line that says how a poster comes down.</summary>
        public const string HintKey = "structures.wall_mounts.posters.hint";

        public const string HintEnglish = "Wirecutters take it down; a bare hand rips it.";

        private PlacedTileObject _placed;

        public GameObject GameObject => gameObject;

        private PlacedTileObject Placed => _placed != null ? _placed : _placed = GetComponent<PlacedTileObject>();

        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => new IInteraction[]
        {
            new TakeDownInteraction(this),
            new RipInteraction(this),
        };

        public string Describe(string staticDescription)
        {
            string hint = ExamineText.Get(HintKey, HintEnglish);
            return string.IsNullOrEmpty(staticDescription) ? hint : staticDescription + "\n" + hint;
        }

        /// <summary>Whether the player behind <paramref name="interactionEvent"/> stands on the cell in front of the poster.</summary>
        private bool InFront(InteractionEvent interactionEvent, out NetworkObject actor)
        {
            actor = ActorOf(interactionEvent);
            return actor != null && Placed != null
                && TileRelocation.CellAt(actor.transform.position) == PosterHangRules.FrontCell(Placed.WorldOrigin, Placed.Direction);
        }

        /// <summary>Server: takes the poster off the wall; false when it was already gone.</summary>
        private bool ServerClear() =>
            Placed != null && SubSystems.TryGet(out TileSubSystem tiles)
            && tiles.Construction.TryClearTile(ConstructionApply.GridWorld(Placed), Placed.Layer, Placed.Direction).Success;

        private static NetworkObject ActorOf(InteractionEvent interactionEvent)
        {
            if (interactionEvent?.Source is not IGameObjectProvider provider || provider.GameObject == null)
            {
                return null;
            }

            HumanoidBodyStateMachine body = provider.GameObject.GetComponentInParent<HumanoidBodyStateMachine>();
            return body != null ? body.NetworkObject : null;
        }

        private static Hand HandOf(InteractionEvent interactionEvent) => interactionEvent?.Source?.GetRootSource() as Hand;

        /// <summary>Wirecutters take the poster down whole, rolled up into a free hand (/tg/ <c>wirecutter_act</c>, instant).</summary>
        private sealed class TakeDownInteraction : IToolInteraction
        {
            private readonly WallPoster _poster;

            public TakeDownInteraction(WallPoster poster) => _poster = poster;

            public int Priority => 40;

            public string GetName(InteractionEvent interactionEvent) => "Take down poster";

            public string GetGenericName() => "PosterTakeDown";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

            public bool CanInteract(InteractionEvent interactionEvent)
            {
                Hand hand = HandOf(interactionEvent);
                return _poster != null && hand != null && interactionEvent.Source is Item held && held == hand.ItemInHand
                    && AssemblyToolCheck.MatchesTool(held, AssemblyToolKind.Wirecutters)
                    && _poster.InFront(interactionEvent, out _) && InteractionExtensions.RangeCheck(interactionEvent);
            }

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (!InstanceFinder.IsServerStarted || !CanInteract(interactionEvent) || !_poster.InFront(interactionEvent, out NetworkObject actor))
                {
                    return false;
                }

                string kind = _poster.Placed.NameString;
                Vector3 wall = _poster.transform.position;
                if (!_poster.ServerClear())
                {
                    return false;
                }

                AssemblyToolAudio.ServerPlayWirecutters(wall);
                Vector3 feet = actor.transform.position;
                Item rolled = AssemblyItemSpawner.SpawnDropped(PosterHangRules.ItemName, 1, feet);
                if (rolled == null)
                {
                    return false;
                }

                if (rolled.TryGetComponent(out RolledPoster poster))
                {
                    poster.ServerSetKind(kind);
                }

                AssemblyItemSpawner.GiveOrDrop(rolled, HandOf(interactionEvent), feet);
                return false;
            }
        }

        /// <summary>
        /// An empty hand rips the poster down in one go, and it's gone (/tg/ <c>attack_hand</c>, <c>tear_poster</c>). /tg/
        /// leaves a ripped poster on the wall; SS3D has no art for one yet.
        /// </summary>
        private sealed class RipInteraction : IInteraction
        {
            private readonly WallPoster _poster;

            public RipInteraction(WallPoster poster) => _poster = poster;

            public int Priority => 40;

            public string GetName(InteractionEvent interactionEvent) => "Rip down poster";

            public string GetGenericName() => "PosterRip";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Discard;

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _poster != null && interactionEvent.Source is Hand hand && hand.IsEmpty()
                && _poster.InFront(interactionEvent, out _) && InteractionExtensions.RangeCheck(interactionEvent);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (!InstanceFinder.IsServerStarted || !CanInteract(interactionEvent) || !_poster.InFront(interactionEvent, out NetworkObject actor))
                {
                    return false;
                }

                Vector3 wall = _poster.transform.position;
                if (SubSystems.TryGet(out ActionMessageSubSystem messages))
                {
                    messages.Narrate(ActionMessageKeys.PosterRip, actor, null, null, ActionVisibility.Public);
                }

                if (_poster.ServerClear())
                {
                    PosterAudio.ServerPlayRip(wall);
                }

                return false;
            }
        }
    }
}
