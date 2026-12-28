using SS3D.Systems.Inputs;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.StoragePanel
{
    /// <summary>
    /// Where the tether of a panel with no slot points: the top of its container in the world (a locker, a crate, a toolbox on
    /// the floor), wherever the camera and the container go (owner, 2026-12-25). The spot is found once, on the container's
    /// biggest part, and moves with it: a swinging locker door or the items inside would shift the middle of the whole.
    /// </summary>
    internal sealed class StoragePanelWorldTip
    {
        private readonly Transform _target;
        private readonly Item _item;
        private readonly Vector3 _offset;

        public StoragePanelWorldTip(AttachedContainer container)
        {
            _target = StoragePanelLayout.WorldTarget(container);
            _item = container.GetComponentInParent<Item>();
            _offset = _target.InverseTransformPoint(TopOf(_target));
        }

        /// <summary>
        /// The spot in <paramref name="root"/>'s space, or null when there is nothing to point at: the container is gone, behind
        /// the camera, or an item someone carries or has put away.
        /// </summary>
        public Vector2? Find(ScreenProjector screen, VisualElement root)
        {
            Camera camera = StoragePanelLayout.ResolveGameplayCamera();
            if (_target == null || camera == null || root.panel == null || (_item != null && _item.Container != null))
            {
                return null;
            }

            return screen.TryProject(camera, _target.TransformPoint(_offset), out Vector2 pixels)
                ? root.WorldToLocal(InputInterface.ScreenToPanel(root.panel, pixels))
                : null;
        }

        private static Vector3 TopOf(Transform target)
        {
            Bounds biggest = new(target.position, Vector3.zero);
            foreach (Renderer part in target.GetComponentsInChildren<Renderer>())
            {
                if (part.enabled && part is (MeshRenderer or SkinnedMeshRenderer) && part.bounds.size.sqrMagnitude > biggest.size.sqrMagnitude)
                {
                    biggest = part.bounds;
                }
            }

            return new Vector3(biggest.center.x, biggest.max.y, biggest.center.z);
        }
    }
}
