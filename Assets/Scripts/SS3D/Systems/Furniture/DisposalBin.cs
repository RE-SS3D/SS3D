using FishNet.Component.Animating;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Selection;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// The fixture side of a disposal unit: what it offers, the size it accepts, its lock and its lids. What it holds and
    /// when it flushes is <see cref="DisposalUnit"/> (design disposal.md §2).
    /// </summary>
    [RequireComponent(typeof(Selectable))]
    public class DisposalBin : MonoBehaviour, IDisposalElement, IInteractionTarget
    {
        private static readonly int FlushStateHash = Animator.StringToHash("DisposalBinFlush");
        private static readonly int LidsStateHash = Animator.StringToHash("DisposalBinLids");

        [SerializeField]
        [Tooltip("Optional. If present, dropping an item in requires matching access, same pattern as AirLockAccessGate.")]
        private AirLockAccessGate _accessGate;

        [SerializeField]
        [Tooltip("Largest item SizeClass this chute accepts. Mirrors AttachedContainer MaxSizeClass (inventory-storage.md §4).")]
        private SizeClass _maxSizeClass = SizeClass.Huge;

        [SerializeField]
        private NetworkAnimator _networkAnimator;

        public GameObject GameObject => this != null ? gameObject : null;

        public AirLockAccessGate AccessGate => _accessGate;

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
                new DisposalTaggerInteraction(),
                new DisposalStuffInteraction(unit, dragged: true),
                new DisposalStuffInteraction(unit, dragged: false),
            };
        }

        /// <summary>The lids close over the load and pull it down: a flush, and nothing else.</summary>
        public void PlayFlushAnimation() => Play(FlushStateHash);

        /// <summary>The lids open and close: something goes in or comes out.</summary>
        public void PlayLidsAnimation() => Play(LidsStateHash);

        private void Play(int state)
        {
            if (_networkAnimator == null)
            {
                _networkAnimator = GetComponent<NetworkAnimator>();
            }

            if (_networkAnimator != null)
            {
                _networkAnimator.Play(state, 0, 0f);
                return;
            }

            if (TryGetComponent(out Animator animator))
            {
                animator.Play(state, 0, 0f);
            }
        }
    }
}
