using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// Scales a held item's grip pivot while it comes out of storage or goes into it (<see cref="ItemTransferCurve"/>). The
    /// pivot belongs to <see cref="ContainerItemDisplay"/>, which sets it back to full size before letting the item go, so the
    /// item's own scale never changes. Presentation only; a server without a client adds none.
    /// </summary>
    public sealed class HeldItemScaleTween : MonoBehaviour
    {
        /// <summary>How long a shrunk item waits past contact for the server to move it before growing back, seconds.</summary>
        private const float GiveUpSeconds = 1f;

        private float _start;
        private float _contact;
        private bool _shrinking;

        /// <summary>The item arrived out of storage: it grows into the hand.</summary>
        public static void Grow(Transform pivot)
        {
            HeldItemScaleTween tween = On(pivot);
            tween._shrinking = false;
            tween._start = Time.time;
            tween.Apply();
        }

        /// <summary>
        /// The item is going into storage, the hand getting there in <paramref name="contactSeconds"/>: it shrinks over the
        /// last stretch. If it is still in the hand well after (refused or cancelled), it grows back.
        /// </summary>
        public static void ShrinkBy(Transform pivot, float contactSeconds)
        {
            HeldItemScaleTween tween = On(pivot);
            tween._shrinking = true;
            tween._start = Time.time;
            tween._contact = contactSeconds;
            tween.Apply();
        }

        /// <summary>Back to full size at once, and stops.</summary>
        public static void Restore(Transform pivot)
        {
            if (pivot.TryGetComponent(out HeldItemScaleTween tween))
            {
                tween.Finish();
            }
        }

        private static HeldItemScaleTween On(Transform pivot)
        {
            HeldItemScaleTween tween = pivot.TryGetComponent(out HeldItemScaleTween found) ? found : pivot.gameObject.AddComponent<HeldItemScaleTween>();
            tween.enabled = true;
            return tween;
        }

        private void LateUpdate() => Apply();

        private void Apply()
        {
            float elapsed = Time.time - _start;
            if (_shrinking)
            {
                if (elapsed > _contact + GiveUpSeconds)
                {
                    Grow(transform);
                    return;
                }

                transform.localScale = Vector3.one * ItemTransferCurve.Shrink(_contact - elapsed);
                return;
            }

            if (elapsed >= ItemTransferCurve.GrowSeconds)
            {
                Finish();
                return;
            }

            transform.localScale = Vector3.one * ItemTransferCurve.Grow(elapsed);
        }

        /// <summary>Full size and idle; the component goes with its pivot.</summary>
        private void Finish()
        {
            transform.localScale = Vector3.one;
            enabled = false;
        }
    }
}
