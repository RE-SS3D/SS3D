using SS3D.Rendering.URP;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Paper
{
    /// <summary>
    /// One place a sheet of paper can be stuck flat to a surface: a door's face, a crate's side. This transform sits
    /// on the surface, +Z pointing out of it and +Y up; the sheet hangs centred on it. The sheet is held by a one-slot
    /// <see cref="AttachedContainer"/> on this object that shows its item at a display point (so it networks, freezes
    /// and parents like anything stored), and the display is turned so the sheet's front faces out, top edge up.
    /// <see cref="PaperMounts"/> on the root offers sticking and taking off.
    /// </summary>
    [RequireComponent(typeof(AttachedContainer))]
    public sealed class PaperMount : MonoBehaviour
    {
        [Tooltip("Where the sheet's grip sits; placed by Awake from the sheet's grip pose.")]
        [SerializeField]
        private Transform _display;

        [Tooltip("A parcel's place for its note: usable only while it is a parcel, and the sheet comes off with the paper (PaperMounts).")]
        [SerializeField]
        private bool _onParcel;

        private AttachedContainer _container;

        public bool OnParcel => _onParcel;

        public AttachedContainer Container => _container != null ? _container : _container = GetComponent<AttachedContainer>();

        /// <summary>The stuck-on sheet, if any.</summary>
        public Item Held
        {
            get
            {
                foreach (Item item in Container.Items)
                {
                    return item;
                }

                return null;
            }
        }

        public bool IsEmpty => Held == null;

        /// <summary>The way out of the surface, in the world.</summary>
        public Vector3 Outward => transform.forward;

#if UNITY_EDITOR
        /// <summary>Editor recipes.</summary>
        public void EditorSet(Transform display, bool onParcel = false)
        {
            _display = display;
            _onParcel = onParcel;
        }
#endif

        private void Awake() => PlaceDisplay();

        private void OnEnable()
        {
            if (_onParcel)
            {
                Container.OnItemAttached += HandleAttached;
                Container.OnItemDetached += HandleDetached;
            }
        }

        private void OnDisable()
        {
            if (_onParcel)
            {
                Container.OnItemAttached -= HandleAttached;
                Container.OnItemDetached -= HandleDetached;
            }
        }

        private static void HandleAttached(object sender, Item sheet) => SetPickable(sheet, false);

        private static void HandleDetached(object sender, Item sheet) => SetPickable(sheet, true);

        /// <summary>
        /// A parcel's note lies on top of it, so to the cursor it is part of the parcel: the click that picks the parcel up,
        /// and examining it, go through the sheet.
        /// </summary>
        private static void SetPickable(Item sheet, bool pickable)
        {
            foreach (Renderer renderer in sheet.GetComponentsInChildren<Renderer>(true))
            {
                if (InteractionOutlineView.IsOutlineRenderer(renderer))
                {
                    continue;
                }

                renderer.renderingLayerMask = pickable
                    ? renderer.renderingLayerMask & ~SelectionRenderingLayers.ExcludeFromSelectionPick
                    : renderer.renderingLayerMask | SelectionRenderingLayers.ExcludeFromSelectionPick;
            }
        }

        /// <summary>
        /// Turns the display so a flat sheet held at its grip lies on the surface: front (+Y) out along +Z, top edge
        /// (+Z) up along +Y, centred on this transform. <see cref="ContainerItemDisplay.PlaceAtDisplay"/> puts the
        /// sheet's grip exactly on the display.
        /// </summary>
        public void PlaceDisplay()
        {
            if (_display == null)
            {
                return;
            }

            Quaternion sheet = Quaternion.LookRotation(Vector3.up, Vector3.forward);
            _display.localRotation = sheet * PaperForm.FlatGripRotation;
            _display.localPosition = (sheet * PaperForm.FlatGripPosition) + (Vector3.forward * 0.003f);
        }

        /// <summary>
        /// Whether <paramref name="sheet"/> hangs on a mount. A stuck-on sheet can only be read or taken off: no
        /// writing, stamping, crumpling, folding or bundling until it's back in a hand.
        /// </summary>
        public static bool IsStuckOn(Component sheet)
        {
            AttachedContainer container = sheet != null && sheet.TryGetComponent(out Item item) ? item.Container : null;
            return container != null && container.TryGetComponent(out PaperMount _);
        }

        /// <summary>Whether <paramref name="item"/> is a flat sheet that can be stuck here now.</summary>
        public bool CanStick(Item item) => IsEmpty && IsSheet(item);

        /// <summary>Whether <paramref name="item"/> is one flat sheet, the only thing a mount takes.</summary>
        public static bool IsSheet(Item item) =>
            item != null && item.TryGetComponent(out Paper paper) && paper.IsFlat && !item.TryGetComponent(out PaperStack _);

        /// <summary>Server: sticks the sheet in <paramref name="hand"/> here.</summary>
        public bool ServerStick(Hand hand, Item sheet)
        {
            if (hand == null || !CanStick(sheet) || sheet.Container != hand.Container)
            {
                return false;
            }

            sheet.GiveOwnership(null);
            hand.Container.RemoveItem(sheet);
            return Container.AddItem(sheet);
        }

        /// <summary>Server: takes the sheet off into <paramref name="hand"/>.</summary>
        public bool ServerTakeOff(Hand hand)
        {
            Item held = Held;
            if (hand == null || held == null || !hand.IsEmpty())
            {
                return false;
            }

            hand.Pickup(held);
            return held.Container == hand.Container;
        }
    }
}
