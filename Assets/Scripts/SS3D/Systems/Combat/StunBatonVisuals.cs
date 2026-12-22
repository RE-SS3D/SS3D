using SS3D.Rendering.URP;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// The stun baton's look on every client (/tg/ <c>stunbaton_active</c> and its orange light): while it is switched on,
    /// its head glows and a small warm light shines round it. Both go dark while the baton is stored out of sight or its
    /// holder is stowed, so a bag never glows.
    /// </summary>
    [RequireComponent(typeof(StunBaton))]
    public sealed class StunBatonVisuals : MonoBehaviour
    {
        [SerializeField]
        [Tooltip("/tg/ light_range 1.5, light_power 0.5, LIGHT_COLOR_ORANGE: off until the baton is switched on.")]
        private Light _light;

        [SerializeField]
        [Tooltip("The baton's mesh; its head is one of its materials.")]
        private MeshRenderer _body;

        [SerializeField]
        [Tooltip("Which of the body's materials is the head.")]
        private int _headMaterialIndex = 1;

        [SerializeField]
        private Material _headOff;

        [SerializeField]
        private Material _headOn;

        private StunBaton _baton;
        private Item _item;
        private bool _shown;
        private bool _shownLit;

        private void Awake()
        {
            _baton = GetComponent<StunBaton>();
            _item = GetComponent<Item>();

            // A copy that never spawns (the inventory icon's preview clone) stays dark.
            Show(false);
        }

        private void LateUpdate()
        {
            bool lit = _baton.IsSpawned && _baton.IsOn && !IsOutOfView();
            if (!_shown || lit != _shownLit)
            {
                Show(lit);
            }
        }

        private void OnDisable()
        {
            Show(false);
            _shown = false;
        }

        /// <summary>Stored where no one sees it, or held by a stowed body (a held item isn't under the body's renderers).</summary>
        private bool IsOutOfView() =>
            (_item != null && !_item.IsShown) || (_body != null && RendererHiding.IsHidden(_body, RendererHiding.Reason.Stowed));

        private void Show(bool lit)
        {
            _shown = true;
            _shownLit = lit;
            if (_light != null)
            {
                BodyLight.Of(_light).Switch(lit);
            }

            Material head = lit ? _headOn : _headOff;
            if (_body == null || head == null)
            {
                return;
            }

            Material[] materials = _body.sharedMaterials;
            if (_headMaterialIndex < 0 || _headMaterialIndex >= materials.Length || materials[_headMaterialIndex] == head)
            {
                return;
            }

            materials[_headMaterialIndex] = head;
            _body.sharedMaterials = materials;
        }
    }
}
