using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Dragging
{
    /// <summary>
    /// What a drag is placed through (<see cref="DragPlaceInteraction"/>): the dragged body (<c>BodyDraggable</c>), furniture
    /// (<c>Draggable</c>), or, for a loose item, the component that pulls it along while it is dragged (<c>ItemDragPull</c>), so
    /// <c>Item</c> doesn't grow. The interaction looks for it on the drag target's object.
    /// </summary>
    public interface IDragPlaceable
    {
        /// <summary>
        /// Server, while dragged: slides it along <paramref name="route"/> (<see cref="DragPlaceRules.TryRoute"/>: corners round
        /// the dragger, then a tile's middle; it keeps its own height), stopped by walls as the drag's own moves are, and
        /// lengthens the rope so it stays there (<see cref="DragPlaceRules.RopeAfter"/>). Copies the route.
        /// </summary>
        void ServerPlace(IReadOnlyList<Vector3> route);
    }
}
