using System;
using SS3D.Systems.Abilities;
using UnityEngine;

namespace SS3D.UI.MainHud
{
    /// <summary>
    /// One EVA switch on the ability bar (internals, magboots, a suit's helmet): <see cref="EvaGearHud"/> registers it while
    /// its gear is worn and pushes its state every frame; a press asks the <c>EvaGearController</c>.
    /// </summary>
    public sealed class EvaSwitchAbility : IAbilitySwitch
    {
        private readonly Action _toggle;
        private bool _on;
        private bool _locked;

        public EvaSwitchAbility(string id, string displayName, Sprite icon, Action toggle)
        {
            Definition = ScriptableObject.CreateInstance<AbilityDefinition>();
            Definition.hideFlags = HideFlags.HideAndDontSave;
            Definition.Configure(id, displayName, string.Empty, null, icon);
            _toggle = toggle;
        }

        public event Action StateChanged;

        public AbilityDefinition Definition { get; }

        public bool IsActive => _on;

        public bool IsLocked => _locked;

        /// <summary>True while it is on the bar.</summary>
        public bool Registered { get; set; }

        public void SetState(bool on, bool locked)
        {
            if (on == _on && locked == _locked)
            {
                return;
            }

            _on = on;
            _locked = locked;
            StateChanged?.Invoke();
        }

        public void Activate() => _toggle?.Invoke();
    }
}
