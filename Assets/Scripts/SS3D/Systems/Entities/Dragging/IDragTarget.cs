using FishNet.Object;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Entities.Dragging
{
    /// <summary>
    /// Something a body can drag on a rope: furniture (<see cref="Draggable"/>) or any body
    /// (<c>BodyDraggable</c>). The dragger is replicated, so every peer knows who drags what (<see cref="DragRegistry"/>).
    /// </summary>
    public interface IDragTarget
    {
        /// <summary>Replicated: someone drags this.</summary>
        bool Dragged { get; }

        /// <summary>Replicated: the dragging body's <see cref="NetworkObject"/>, or null.</summary>
        NetworkObject DraggerObject { get; }

        /// <summary>Replicated: the dragger's hand that holds the rope.</summary>
        HandSide DraggerHand { get; }

        GameObject GetGameObject();

        /// <summary>Where it rests on the deck: the hips of a ragdoll at its root's height, else the root.</summary>
        Vector3 FootprintPosition { get; }

        /// <summary>Whether <paramref name="dragger"/> may start dragging this now. Shared by the menu and the server.</summary>
        bool CanBeDraggedBy(Transform dragger);

        /// <summary>Whether this lies in the start cone in front of <paramref name="dragger"/> (Decision 26).</summary>
        bool IsInStartCone(Transform dragger);

        /// <summary>
        /// True for something small enough to pull along by hand (an item): the rope reels it in to a hand's length
        /// (<see cref="DragRules.ItemHoldDistance"/>) and the arm reaches toward it (<c>HumanoidDragHold</c>). False for
        /// furniture, which trails on the full rope, and for bodies, which have a grip of their own.
        /// </summary>
        bool ReachedByHand => false;

        /// <summary>Server: start dragging with <paramref name="dragger"/>, or let go with false.</summary>
        void ServerSetDrag(bool drag, Transform dragger, HandSide hand = HandSide.Right);
    }
}
