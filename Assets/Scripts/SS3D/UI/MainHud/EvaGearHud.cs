using SS3D.Core;
using SS3D.Systems.Abilities;
using SS3D.Systems.Health;
using SS3D.Systems.Inputs;
using UnityEngine.InputSystem;

namespace SS3D.UI.MainHud
{
    /// <summary>
    /// Drives the EVA switches (internals, magboots, integrated suit helmet): each is an ability on the bar while its
    /// gear is worn, in the top-left corner where /tg/ keeps its action buttons (owner, 2026-12-16), green while on.
    /// Also their hotkeys, the vitals column's internals click and owner refusal notices. Kept out of
    /// <see cref="MainHudSubSystem"/>, which is at its class-size ratchet.
    /// </summary>
    public sealed class EvaGearHud
    {
        private EvaGearController _evaGear;
        private MainHudView _view;
        private EvaSwitchAbility _internals;
        private EvaSwitchAbility _magboots;
        private EvaSwitchAbility _helmet;

        public void AttachView(MainHudView view, AlertIconSet alertIcons, MainHudIconSet icons)
        {
            _view = view;
            _internals ??= new EvaSwitchAbility("eva-internals", "Internals", alertIcons.Internals, ToggleInternals);
            _magboots ??= new EvaSwitchAbility("eva-magboots", "Magboots", alertIcons.Magboots, ToggleMagboots);
            _helmet ??= new EvaSwitchAbility("eva-helmet", "Helmet", icons.Head, ToggleHelmet);
            if (_view != null)
            {
                _view.InternalsToggleRequested += ToggleInternals;
            }
        }

        public void Bind(EvaGearController evaGear)
        {
            Unbind();
            _evaGear = evaGear;
            if (_evaGear != null)
            {
                _evaGear.OwnerNotice += HandleOwnerNotice;
            }

            if (SubSystems.TryGet(out InputSubSystem input))
            {
                input.Inputs.Hotkeys.ToggleInternals.performed += HandleToggleInternals;
                input.Inputs.Hotkeys.ToggleMagboots.performed += HandleToggleMagboots;
            }
        }

        public void Unbind()
        {
            if (_evaGear != null)
            {
                _evaGear.OwnerNotice -= HandleOwnerNotice;
                _evaGear = null;
            }

            if (SubSystems.TryGet(out InputSubSystem input))
            {
                input.Inputs.Hotkeys.ToggleInternals.performed -= HandleToggleInternals;
                input.Inputs.Hotkeys.ToggleMagboots.performed -= HandleToggleMagboots;
            }

            Show(_internals, false, false, false);
            Show(_magboots, false, false, false);
            Show(_helmet, false, false, false);
        }

        public void Refresh()
        {
            bool bound = _evaGear != null;
            bool locked = bound && !_evaGear.CanSwitch;
            Show(_internals, bound && _evaGear.InternalsAvailable, bound && _evaGear.InternalsOn, locked);
            Show(_magboots, bound && _evaGear.MagbootsAvailable, bound && _evaGear.MagbootsOn, locked);
            Show(_helmet, bound && _evaGear.HelmetAvailable, bound && _evaGear.HelmetOn, locked);
        }

        // On the bar while its gear is worn, in the order the gear went on (the bar's grant order).
        private static void Show(EvaSwitchAbility ability, bool available, bool on, bool locked)
        {
            if (ability == null)
            {
                return;
            }

            ability.SetState(on, locked);
            if (available == ability.Registered || !SubSystems.TryGet(out AbilitySubSystem abilities))
            {
                return;
            }

            if (available)
            {
                abilities.Register(ability);
            }
            else
            {
                abilities.Unregister(ability);
            }

            ability.Registered = available;
        }

        private void HandleOwnerNotice(string message) => _view?.ShowNotice(message);

        private void HandleToggleInternals(InputAction.CallbackContext context) => ToggleInternals();

        private void ToggleInternals()
        {
            if (_evaGear != null && _evaGear.InternalsAvailable && _evaGear.CanSwitch)
            {
                _evaGear.ClientToggleInternals();
            }
        }

        private void HandleToggleMagboots(InputAction.CallbackContext context) => ToggleMagboots();

        private void ToggleMagboots()
        {
            if (_evaGear != null && _evaGear.MagbootsAvailable && _evaGear.CanSwitch)
            {
                _evaGear.ClientToggleMagboots();
            }
        }

        private void ToggleHelmet()
        {
            if (_evaGear != null && _evaGear.HelmetAvailable && _evaGear.CanSwitch)
            {
                _evaGear.ClientToggleHelmet();
            }
        }
    }
}
