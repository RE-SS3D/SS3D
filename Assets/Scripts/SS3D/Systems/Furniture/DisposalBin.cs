using FishNet.Component.Animating;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Selection;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// The fixture side of a disposal unit: what it offers, the size it accepts and its lids. What it holds and
    /// when it flushes is <see cref="DisposalUnit"/> (design disposal.md §2).
    /// </summary>
    [RequireComponent(typeof(Selectable))]
    public class DisposalBin : MonoBehaviour, IDisposalElement, IInteractionTarget
    {
        private static readonly int FlushStateHash = Animator.StringToHash("DisposalBinFlush");

        /// <summary>A delivery chute wears the outlet's doors, and its animator.</summary>
        private static readonly int ChuteStateHash = Animator.StringToHash("DisposalOutletOpen");

        [SerializeField]
        [Tooltip("Largest item SizeClass this chute accepts. Mirrors AttachedContainer MaxSizeClass (inventory-storage.md §4).")]
        private SizeClass _maxSizeClass = SizeClass.Huge;

        [SerializeField]
        private NetworkAnimator _networkAnimator;

        private readonly DisposalDoors _doors = new();

        public GameObject GameObject => this != null ? gameObject : null;

        public SizeClass MaxSizeClass => _maxSizeClass;

        /// <summary>
        /// Size-class chute accept check (design disposal.md §2 / inventory-storage.md §4).
        /// </summary>
        public bool AcceptsSize(SizeClass size) => size <= _maxSizeClass;

        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            if (!TryGetComponent(out DisposalUnit unit))
            {
                return System.Array.Empty<IInteraction>();
            }

            return new IInteraction[]
            {
                new DisposalDropInInteraction(unit),
                new DisposalStuffInteraction(unit, dragged: true),
                new DisposalStuffInteraction(unit, dragged: false),
                new DisposalPanelInteraction(unit),
                // Offered to any welder: with the panel shut it says so, where "Dispose" would swallow the welder.
                new DisposalSliceInteraction(unit, DisposalUnit.SliceSeconds, _ => true,
                    e => unit.ServerSlice(DisposalActor.Of(e)), e => unit.ServerAllowsSlice(DisposalActor.Of(e))),
            };
        }

        /// <summary>
        /// A flush: a unit's lids close over the load and pull it down, a chute's doors slide open for it. Nothing else
        /// moves them.
        /// </summary>
        public void PlayFlushAnimation()
        {
            int state = FlushStateHash;
            float from = 0f;
            if (TryGetComponent(out DisposalUnit unit) && unit.IsChute)
            {
                if (!_doors.TryOpen(out from))
                {
                    return;
                }

                state = ChuteStateHash;
            }

            if (_networkAnimator == null)
            {
                _networkAnimator = GetComponent<NetworkAnimator>();
            }

            if (_networkAnimator != null)
            {
                _networkAnimator.Play(state, 0, from);
                return;
            }

            if (TryGetComponent(out Animator animator))
            {
                animator.Play(state, 0, from);
            }
        }
    }
}
