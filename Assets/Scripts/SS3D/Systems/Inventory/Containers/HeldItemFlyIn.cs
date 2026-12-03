using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// An item picked up off something flies the last bit into the hand (the owner, 2026-11-30: the body need not reach all
    /// the way): the grip pivot starts where the item lay and eases quickly onto the grip, following the hand as it
    /// moves. The pivot belongs to <see cref="ContainerItemDisplay"/>, which puts it back on the grip before letting
    /// the item go. Presentation only; a server without a client adds none. Runs after the hand has been posed.
    /// </summary>
    [DefaultExecutionOrder(40)]
    public sealed class HeldItemFlyIn : MonoBehaviour
    {
        public const float Seconds = 0.14f;
        /// <summary>Further than this was no pickup (a spawn, a teleport): no flight.</summary>
        private const float Farthest = 2.2f;
        private const float Nearest = 0.05f;

        private Vector3 _fromPosition;
        private Quaternion _fromRotation;
        private Vector3 _gripPosition;
        private Quaternion _gripRotation;
        private float _start;

        /// <summary>
        /// The item on <paramref name="pivot"/> was just put on the grip; it lay at <paramref name="position"/> turned
        /// <paramref name="rotation"/>, and flies from there.
        /// </summary>
        public static void From(Transform pivot, Transform item, Vector3 position, Quaternion rotation)
        {
            float distance = Vector3.Distance(position, item.position);
            if (distance < Nearest || distance > Farthest)
            {
                return;
            }

            HeldItemFlyIn fly = pivot.TryGetComponent(out HeldItemFlyIn found) ? found : pivot.gameObject.AddComponent<HeldItemFlyIn>();
            pivot.GetLocalPositionAndRotation(out fly._gripPosition, out fly._gripRotation);
            // Where the pivot must be for the item to be where it lay.
            Quaternion itemOnPivot = Quaternion.Inverse(pivot.rotation) * item.rotation;
            fly._fromRotation = rotation * Quaternion.Inverse(itemOnPivot);
            Vector3 offset = Quaternion.Inverse(pivot.rotation) * (item.position - pivot.position);
            fly._fromPosition = position - (fly._fromRotation * offset);
            fly._start = Time.time;
            fly.enabled = true;
            pivot.SetPositionAndRotation(fly._fromPosition, fly._fromRotation);
        }

        /// <summary>Onto the grip at once, and stops.</summary>
        public static void Restore(Transform pivot)
        {
            if (pivot.TryGetComponent(out HeldItemFlyIn fly) && fly.enabled)
            {
                fly.Finish();
            }
        }

        private void LateUpdate()
        {
            using Unity.Profiling.ProfilerMarker.AutoScope profiled = ProceduralProfiling.Overlays.Auto();
            float t = (Time.time - _start) / Seconds;
            if (t >= 1f)
            {
                Finish();
                return;
            }

            float left = 1f - t;
            float eased = 1f - (left * left * left);
            Transform parent = transform.parent;
            Vector3 grip = parent != null ? parent.TransformPoint(_gripPosition) : _gripPosition;
            Quaternion turned = parent != null ? parent.rotation * _gripRotation : _gripRotation;
            transform.SetPositionAndRotation(Vector3.Lerp(_fromPosition, grip, eased),
                Quaternion.Slerp(_fromRotation, turned, eased));
        }

        private void Finish()
        {
            transform.SetLocalPositionAndRotation(_gripPosition, _gripRotation);
            enabled = false;
        }
    }
}
