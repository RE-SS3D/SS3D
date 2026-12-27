using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Smoking
{
    /// <summary>
    /// Shows a smoke in the mask slot between the lips, the item itself, so it burns down, glows and smokes there as it does in a
    /// hand. A mask stays with <c>ClothesDisplayer</c>, which draws it on the face. Sits beside the slot's
    /// <see cref="AttachedContainer"/> on the head.
    /// </summary>
    [RequireComponent(typeof(AttachedContainer))]
    public sealed class MouthPresenter : MonoBehaviour, IItemPresenter
    {
        [SerializeField, Tooltip("The lips, from the head bone: a smoke's mouth socket goes here.")]
        private Vector3 _lips = new(0f, 0.018f, 0.134f);
        [SerializeField, Tooltip("How the socket turns there; zero points the smoke straight ahead.")]
        private Vector3 _turn;

        private AttachedContainer _container;
        private Transform _head;

        /// <summary>Where the lips are now, and which way a breath goes from them.</summary>
        public static bool TryGetLips(Component body, out Vector3 lips, out Vector3 ahead)
        {
            MouthPresenter mouth = body != null ? body.GetComponentInChildren<MouthPresenter>() : null;
            Transform head = mouth != null ? mouth.Head() : null;
            lips = head != null ? head.TransformPoint(mouth._lips + (Vector3.forward * 0.015f)) : Vector3.zero;
            ahead = head != null ? head.forward : Vector3.forward;
            return head != null;
        }

        public void Present(Item item, AttachedContainer from)
        {
            if (!Shows(item) || Head() is not { } head)
            {
                ItemPlacementApplier.PlaceAtOffset(_container, item);
                return;
            }

            // Its mouth socket on the lips.
            Transform socket = item.GetComponent<SmokableVisuals>().MouthSocket;
            Quaternion turn = Quaternion.Euler(_turn) * Quaternion.Inverse(socket.localRotation);
            item.transform.SetParent(head, false);
            item.transform.localRotation = turn;
            item.transform.localPosition = _lips - (turn * socket.localPosition);
        }

        public void Release(Item item, AttachedContainer to)
        {
            if (_head != null)
            {
                ItemPlacementApplier.LetGo(item, _head);
            }
        }

        public bool Shows(Item item) => item != null && item.TryGetComponent(out SmokableVisuals smoke) && smoke.MouthSocket != null;

        private void Awake()
        {
            _container = GetComponent<AttachedContainer>();
            _container.SetPresenter(this);
        }

        private Transform Head()
        {
            if (_head != null)
            {
                return _head;
            }

            // The nearest Animator is the head part's own, which has no skeleton: the body's is further up.
            foreach (Animator animator in GetComponentsInParent<Animator>(true))
            {
                if (animator.isHuman)
                {
                    _head = animator.GetBoneTransform(HumanBodyBones.Head);
                    break;
                }
            }

            return _head;
        }
    }
}
