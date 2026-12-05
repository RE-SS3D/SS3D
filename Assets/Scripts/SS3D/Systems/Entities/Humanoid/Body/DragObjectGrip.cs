using System.Collections.Generic;
using SS3D.Systems.Interactions;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Where the dragging hand meets an item it drags (<see cref="HumanoidDragHold"/>): the box round the item's meshes.
    /// Renderer bounds, not collider bounds: the item is moved by the network every frame, and with auto sync transforms
    /// off a collider's bounds only catch up at the next physics step, which would leave the hand a step behind it.
    /// </summary>
    internal sealed class DragObjectGrip
    {
        private readonly List<Renderer> _renderers = new();

        /// <summary>Takes up <paramref name="target"/>'s meshes (not the hover outline's copies of them).</summary>
        public void Reset(GameObject target)
        {
            _renderers.Clear();
            foreach (Renderer renderer in target.GetComponentsInChildren<Renderer>(true))
            {
                if ((renderer is MeshRenderer || renderer is SkinnedMeshRenderer) && !InteractionOutlineView.IsOutlineRenderer(renderer))
                {
                    _renderers.Add(renderer);
                }
            }
        }

        public void Clear() => _renderers.Clear();

        /// <summary>The world box round the meshes now; false with none left.</summary>
        public bool TryGetBounds(out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            foreach (Renderer renderer in _renderers)
            {
                if (renderer == null)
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

            return any;
        }
    }
}
