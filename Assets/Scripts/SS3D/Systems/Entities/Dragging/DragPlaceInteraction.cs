#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Rendering.URP;
using SS3D.Systems.Entities.Grabbing;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Tile;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SS3D.Systems.Entities.Dragging
{
    /// <summary>
    /// Place, after /tg/'s <c>Move_Pulled</c> (a click on a turf with an empty hand while pulling): while the body drags
    /// something, a plain click with an empty hand on a floor tile next to the body slides what it drags onto that tile's
    /// middle, round the body when it is on the other side (<see cref="DragPlaceRules"/>), and the drag goes on. The hand pushes
    /// it there with the shove's reach (<c>InteractionAnimation.ChooseClip</c>, <c>InteractionFacing.TargetPoint</c>), and it
    /// moves when the hand gets there. An empty <see cref="Hand"/> offers it as a source-only entry on whatever is clicked, as
    /// an item offers Drop, below every other verb: a click on an item still picks it up, on a door still opens it, on your own
    /// drag still lets go. Help only, like every plain click; in harm a click swings.
    /// </summary>
    public sealed class DragPlaceInteraction : IInteraction, IPlaceInteraction
    {
        /// <summary>A tile is taken when a wall, a door leaf or furniture stands in its middle between these heights above the floor, m ...</summary>
        private const float TakenFrom = DragRules.StepOverHeight;

        private const float TakenTo = 1.2f;

        /// <summary>... within this of the middle, m, so a doorway whose door is open is free.</summary>
        private const float TakenRadius = 0.2f;

        private static readonly List<Renderer> Renderers = new();
        private static readonly List<Vector3> Route = new();

        [RoundScoped]
        private static readonly Collider[] Overlaps = new Collider[16];

        private static readonly Func<Vector2Int, bool> IsOpenTile = IsOpen;
        private static int TakenMask = -1;
        /// <summary>What <see cref="IsOpen"/> looks past, the floor's height and whose tiles they are, while a route is sought.</summary>
        private static (Transform Target, float Floor, MapFrame Frame) Seeking;

        public int Priority => -10;

        public InteractionClip Clip => InteractionClip.PickUp;

        public string GetName(InteractionEvent interactionEvent) => "Place";

        public Sprite GetIcon(InteractionEvent interactionEvent) =>
            Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Drop);

        /// <summary>Whether <paramref name="hand"/>'s body drags something: an empty hand offers Place only then.</summary>
        public static bool IsOfferedBy(Hand hand) => TryGetDrag(hand, out _, out _);

        /// <summary>
        /// The empty hand that clicked, able to act, on a body that drags something placeable; the click on the floor the
        /// body stands on, in its own tile or one of the eight around it; somewhere for the dragged thing to go
        /// (<see cref="DragPlaceRules.MayPlace"/>), free, with a free way there (<see cref="DragPlaceRules.TryRoute"/>). The server
        /// asks again when the request arrives and when the hand gets there.
        /// </summary>
        public bool CanInteract(InteractionEvent interactionEvent) => TryResolve(interactionEvent, out _);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (TryResolve(interactionEvent, out IDragPlaceable placeable))
            {
                placeable.ServerPlace(Route);
            }

            return false;
        }

        /// <summary>
        /// Where the hand pushes: the near side of what is dragged, half way up it (its meshes' bounds), so a locker is pushed
        /// at chest height and a body on the floor low down. The clicked point when nothing is dragged.
        /// </summary>
        public static Vector3 ReachPoint(InteractionEvent interactionEvent)
        {
            if (interactionEvent == null)
            {
                return Vector3.zero;
            }

            if (!TryGetDrag(interactionEvent.Source as Hand, out Entity body, out IDragTarget target)
                || !TryGetMeshBounds(target.GetGameObject(), out Bounds bounds))
            {
                return interactionEvent.Point;
            }

            Vector3 from = body.transform.position;
            from.y = bounds.center.y;
            return bounds.ClosestPoint(from);
        }

        /// <summary>Resolves the click, leaving the way there in <see cref="Route"/>.</summary>
        private static bool TryResolve(InteractionEvent interactionEvent, out IDragPlaceable placeable)
        {
            placeable = null;
            if (interactionEvent == null || !interactionEvent.HasPoint || interactionEvent.Source is not Hand hand
                || !hand.CanActNow() || !TryGetDrag(hand, out Entity body, out IDragTarget target))
            {
                return false;
            }

            MapFrame frame = TileMaps.FrameOf(TileMaps.TileUnder(body.transform.position).MapId);
            Vector3 feet = frame.ToMap(body.transform.position);
            Vector3 point = frame.ToMap(interactionEvent.Point);
            Vector2Int draggerTile = DragPlaceRules.TileOf(feet);
            Vector2Int clickedTile = DragPlaceRules.TileOf(point);
            if (!DragPlaceRules.IsOnFloor(point.y, feet.y) || !DragPlaceRules.IsWithinReach(draggerTile, clickedTile))
            {
                return false;
            }

            Vector3 at = frame.ToMap(target.FootprintPosition);
            Vector3 destination = DragPlaceRules.TileMiddle(clickedTile, at.y);
            // An item is small enough to lie at the dragger's feet; a body or furniture is not (/tg/: it is dense).
            if (!DragPlaceRules.MayPlace(clickedTile, draggerTile, !target.ReachedByHand, at, destination))
            {
                return false;
            }

            GameObject targetObject = target.GetGameObject();
            placeable = target as IDragPlaceable;
            if (placeable == null)
            {
                placeable = targetObject.GetComponent<IDragPlaceable>();
            }

            if (placeable == null)
            {
                return false;
            }

            Seeking = (targetObject.transform, feet.y, frame);
            bool routed = DragPlaceRules.TryRoute(at, feet, destination, IsOpenTile, Route);
            frame.ToWorld(Route);
            Seeking = default;
            return routed;
        }

        /// <summary>
        /// Whether <paramref name="tile"/> is free for what is placed: nothing solid but the dragged thing itself in its middle,
        /// on the layers a dragged piece of furniture is swept against (<see cref="DeckSweep"/>; bodies and items are not).
        /// </summary>
        private static bool IsOpen(Vector2Int tile)
        {
            if (TakenMask == -1)
            {
                TakenMask = LayerMask.GetMask("Default", "Walls");
            }

            Vector3 low = Seeking.Frame.ToWorld(new Vector3(tile.x, Seeking.Floor + TakenFrom, tile.y));
            Vector3 high = Seeking.Frame.ToWorld(new Vector3(tile.x, Seeking.Floor + TakenTo, tile.y));
            int count = Physics.OverlapCapsuleNonAlloc(low, high, TakenRadius, Overlaps, TakenMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (Seeking.Target == null || !Overlaps[i].transform.IsChildOf(Seeking.Target))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>What the body <paramref name="hand"/> belongs to drags, on this peer (<see cref="DragRegistry"/>).</summary>
        private static bool TryGetDrag(Hand hand, out Entity body, out IDragTarget target)
        {
            target = null;
            body = hand != null ? hand.GetComponentInParent<Entity>() : null;
            if (body == null || !DragRegistry.TryGetTarget(body.NetworkObject, out object held) || held is not IDragTarget dragged
                || (dragged is Object alive && alive == null) || BodyGrab.StageHeldBy(body.NetworkObject) != GrabStage.Drag)
            {
                return false;
            }

            target = dragged;
            return true;
        }

        private static bool TryGetMeshBounds(GameObject target, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            target.GetComponentsInChildren(false, Renderers);
            foreach (Renderer renderer in Renderers)
            {
                if (!renderer.enabled || RendererHiding.IsHidden(renderer, RendererHiding.Gone)
                    || renderer is not (MeshRenderer or SkinnedMeshRenderer))
                {
                    continue;
                }

                if (any)
                {
                    bounds.Encapsulate(renderer.bounds);
                }
                else
                {
                    bounds = renderer.bounds;
                    any = true;
                }
            }

            Renderers.Clear();
            return any;
        }

        /// <summary>Scratch of the last query, so what it holds is no leak: dropped here, or it keeps a round's objects alive.</summary>
        [SessionReset(StateScope.Round)]
        private static int ForgetRound()
        {
            Array.Clear(Overlaps, 0, Overlaps.Length);
            return 0;
        }
    }
}
