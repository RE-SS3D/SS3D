using FishNet.Object.Synchronizing;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// /tg/ <c>storage/bag/trash</c> (cleaning.md §5): it gathers anything small. Its shape follows how much it holds. Used on a
    /// disposal unit it empties into it and stays in the hand.
    /// </summary>
    public sealed class TrashBag : GatherBag
    {
        [SerializeField]
        [Tooltip("The bag's shape: empty, holding some, more than ten things, twenty or more.")]
        private Mesh[] _fillMeshes;

        private readonly SyncVar<byte> _fill = new();
        private Mesh[] _shownAs;

        /// <summary>/tg/ <c>update_icon_state</c>: which shape a bag holding <paramref name="count"/> things has.</summary>
        public static int FillOf(int count) => count >= 20 ? 3 : count > 10 ? 2 : count > 0 ? 1 : 0;

        protected override void OnAwake()
        {
            base.OnAwake();
            _fill.OnChange += HandleFillChanged;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            Contents.OnContentsChanged += HandleContentsChanged;
            _fill.Value = (byte)FillOf(Contents.ItemCount);
            Show(_fill.Value);
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            if (Contents != null)
            {
                Contents.OnContentsChanged -= HandleContentsChanged;
            }
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            Show(_fill.Value);
        }

        /// <summary>
        /// This peer only: the shapes it has as it fills, where it has to fit in something, the last one from there on; null for
        /// its own.
        /// </summary>
        public void ShowAs(Mesh[] shapes)
        {
            _shownAs = shapes;
            Show(_fill.Value);
        }

        private void HandleContentsChanged(AttachedContainer container, Item oldItem, Item newItem, ContainerChangeType change) =>
            _fill.Value = (byte)FillOf(container.ItemCount);

        private void HandleFillChanged(byte previous, byte next, bool asServer) => Show(next);

        /// <summary>The mesh and the box around it follow the fill; the knot, and so the grip, stays where it was.</summary>
        private void Show(byte fill)
        {
            if (_fillMeshes == null || fill >= _fillMeshes.Length || !TryGetComponent(out MeshFilter filter))
            {
                return;
            }

            Mesh mesh = _shownAs is { Length: > 0 } ? _shownAs[Mathf.Min(fill, _shownAs.Length - 1)] : _fillMeshes[fill];
            filter.sharedMesh = mesh;
            if (TryGetComponent(out BoxCollider box))
            {
                box.center = mesh.bounds.center;
                box.size = mesh.bounds.size;
            }
        }
    }
}
