using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Abilities
{
    /// <summary>
    /// What an ability looks like on the ability bar (<c>main-hud.md</c> §8a): its id, name, one line of description and
    /// its icon, a vector image or a sprite (an item's own glyph, such as the EVA switches'). Behaviour lives on the
    /// <see cref="IAbilitySource"/> that grants it.
    /// </summary>
    [CreateAssetMenu(menuName = "SS3D/Abilities/Ability Definition", fileName = "AbilityDefinition")]
    public sealed class AbilityDefinition : ScriptableObject
    {
        [SerializeField]
        private string _id;

        [SerializeField]
        private string _displayName;

        [SerializeField]
        [TextArea]
        private string _description;

        [SerializeField]
        private VectorImage _icon;

        [SerializeField]
        private Sprite _sprite;

        /// <summary>Stable id, for logs and tests.</summary>
        public string Id => _id;

        /// <summary>The name on the slot's tooltip.</summary>
        public string DisplayName => _displayName;

        public string Description => _description ?? string.Empty;

        /// <summary>The slot's glyph (an SVG imported as a UI Toolkit vector image).</summary>
        public VectorImage Icon => _icon;

        /// <summary>The slot's glyph when it has no <see cref="Icon"/>: a sprite, tinted like one.</summary>
        public Sprite Sprite => _sprite;

        /// <summary>Fills a definition made in code: the prefab recipe, the EVA switches and tests.</summary>
        public void Configure(string id, string displayName, string description, VectorImage icon, Sprite sprite = null)
        {
            _id = id;
            _displayName = displayName;
            _description = description;
            _icon = icon;
            _sprite = sprite;
        }
    }
}
