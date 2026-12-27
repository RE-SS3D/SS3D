using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Smoking
{
    /// <summary>
    /// The lid of a <see cref="CigarettePack"/>: it flips open while its holder pulls a cigarette out, showing the ones left, and
    /// shuts after.
    /// </summary>
    [RequireComponent(typeof(CigarettePack))]
    public sealed class CigarettePackVisuals : MonoBehaviour
    {
        [SerializeField, Tooltip("The lid, its origin on the hinge.")]
        private Transform _lid;
        [SerializeField, Tooltip("How far it opens about its X, degrees.")]
        private float _lidOpens = -110f;
        [SerializeField, Tooltip("Seconds into the gesture it opens, and shuts.")]
        private Vector2 _openBetween = new(0.2f, 1.25f);
        [SerializeField] private float _lidSeconds = 0.14f;
        [SerializeField, Tooltip("The cigarettes in it, in the order they stay.")]
        private GameObject[] _cigarettes;

        private CigarettePack _pack;
        private Item _item;
        private InteractionController _holder;
        private float _since = float.PositiveInfinity;
        private float _open;

        private void Awake()
        {
            _pack = GetComponent<CigarettePack>();
            _item = GetComponent<Item>();
            enabled = SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
            Show();
        }

        private void OnDestroy() => Watch(null);

        private void LateUpdate()
        {
            AttachedContainer container = _item.Container;
            Watch(container != null && container.Type == ContainerType.Hand ? container.GetComponentInParent<InteractionController>() : null);
            _since += Time.deltaTime;
            bool opens = _since >= _openBetween.x && _since < _openBetween.y;
            float open = Mathf.MoveTowards(_open, opens ? 1f : 0f, Time.deltaTime / Mathf.Max(_lidSeconds, 0.01f));
            if (open > 0f || _open > 0f)
            {
                _open = open;
                Show();
            }
        }

        private void Show()
        {
            _lid.localRotation = Quaternion.Euler(_lidOpens * Mathf.SmoothStep(0f, 1f, _open), 0f, 0f);
            for (int i = 0; i < _cigarettes.Length; i++)
            {
                _cigarettes[i].SetActive(_open > 0f && i < _pack.Left);
            }
        }

        private void Watch(InteractionController holder)
        {
            if (ReferenceEquals(holder, _holder))
            {
                return;
            }

            if (_holder != null)
            {
                _holder.OnInteractionAnimationPlayed -= HandleGesture;
            }

            _holder = holder;
            if (holder != null)
            {
                holder.OnInteractionAnimationPlayed += HandleGesture;
            }
        }

        private void HandleGesture(int clip, Vector3 point)
        {
            Hands hands = _holder.GetComponent<Hands>();
            Hand hand = hands != null ? hands.SelectedHand : null;
            if (clip == InteractionAnimation.TakeCigarette && hand != null && hand.ItemInHand == _item)
            {
                _since = 0f;
            }
        }
    }
}
