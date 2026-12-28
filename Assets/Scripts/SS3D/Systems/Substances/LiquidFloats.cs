using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// What floats on one drink in an open cup: a cocoa's marshmallows, a latte's foam. Shown while the cup holds any of that
    /// drink, so a cup refilled with something else doesn't keep them. They are a child of the <see cref="LiquidSurface"/>'s disc,
    /// which carries them as it falls and sloshes and hides them with it when the cup is empty. Presentation only.
    /// </summary>
    public sealed class LiquidFloats : MonoBehaviour
    {
        [SerializeField] private SubstanceContainer _container;
        [SerializeField] private GameObject _floats;

        [Tooltip("The drink they float on, a reagent's id.")]
        [SerializeField] private string _reagentId;

        private ReagentRegistry _resolvedFor;
        private ushort _reagent = ReagentRegistry.None;
        private bool _changed = true;

        private void OnEnable()
        {
            _changed = true;
            _container.ContentsChanged += HandleContentsChanged;
        }

        private void OnDisable() => _container.ContentsChanged -= HandleContentsChanged;

        private void HandleContentsChanged(SubstanceContainer container) => _changed = true;

        private void LateUpdate()
        {
            // Until the registry is up there is no telling what it holds.
            if (!_changed || !Resolve())
            {
                return;
            }

            _changed = false;
            _floats.SetActive(_reagent != ReagentRegistry.None && _container.GetVolume(_reagent) > 0f);
        }

        [ReagentIdBoundary("the prefab's authored drink, resolved once per registry")]
        private bool Resolve()
        {
            ReagentRegistry registry = SubstancesSubSystem.CurrentRegistry;
            if (registry == null)
            {
                return false;
            }

            if (!ReferenceEquals(registry, _resolvedFor))
            {
                _reagent = registry.IndexOf(_reagentId);
                _resolvedFor = registry;
            }

            return true;
        }
    }
}
