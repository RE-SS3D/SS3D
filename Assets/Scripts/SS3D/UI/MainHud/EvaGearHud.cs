using SS3D.Systems.Health;

namespace SS3D.UI.MainHud
{
    /// <summary>
    /// What the main HUD does with the body's gear switches: the vitals column's internals click and the owner's
    /// refusal notices. The switches themselves are ability-bar slots (<see cref="EvaGearAbilities"/>). Kept out of
    /// <see cref="MainHudSubSystem"/>, which is at its class-size ratchet.
    /// </summary>
    public sealed class EvaGearHud
    {
        private EvaGearController _evaGear;
        private MainHudView _view;

        public void AttachView(MainHudView view)
        {
            _view = view;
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
                _evaGear.OwnerNotice += HudNotices.Show;
            }
        }

        public void Unbind()
        {
            if (_evaGear != null)
            {
                _evaGear.OwnerNotice -= HudNotices.Show;
                _evaGear = null;
            }
        }

        private void ToggleInternals()
        {
            if (_evaGear != null && _evaGear.InternalsAvailable && _evaGear.CanSwitch)
            {
                _evaGear.ClientToggleInternals();
            }
        }
    }
}
