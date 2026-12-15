using SS3D.Core;
using SS3D.Systems.Health;
using SS3D.Systems.Inputs;
using UnityEngine.InputSystem;

namespace SS3D.UI.MainHud
{
    /// <summary>
    /// Drives the EVA toggle chips beside the hands (internals, magboots, integrated suit helmet),
    /// their hotkeys, and owner refusal notices. Kept out of <see cref="MainHudSubSystem"/>, which
    /// is at its class-size ratchet.
    /// </summary>
    public sealed class EvaGearHud
    {
        private EvaGearController _evaGear;
        private MainHudView _view;

        public void AttachView(MainHudView view)
        {
            _view = view;
            if (_view == null)
            {
                return;
            }

            _view.InternalsToggleRequested += ToggleInternals;
            _view.MagbootsToggleRequested += ToggleMagboots;
            _view.HelmetToggleRequested += ToggleHelmet;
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

            _view?.SetInternals(false, false);
            _view?.SetMagboots(false, false);
            _view?.SetHelmet(false, false);
        }

        public void Refresh()
        {
            if (_view == null)
            {
                return;
            }

            _view.SetInternals(_evaGear != null && _evaGear.InternalsAvailable, _evaGear != null && _evaGear.InternalsOn);
            _view.SetMagboots(_evaGear != null && _evaGear.MagbootsAvailable, _evaGear != null && _evaGear.MagbootsOn);
            _view.SetHelmet(_evaGear != null && _evaGear.HelmetAvailable, _evaGear != null && _evaGear.HelmetOn);
            _view.SetGearLocked(_evaGear != null && !_evaGear.CanSwitch);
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
