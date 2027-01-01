using SS3D.Core;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Grabbing;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;
using SS3D.Systems.Hunger;
using SS3D.Systems.Inventory.Restraints;
using SS3D.UI.MainHud.Components;
using UnityEngine;

namespace SS3D.UI.MainHud
{
    /// <summary>
    /// Feeds the main HUD's alert stack from the bound body: its health snapshot, its hunger, its cuffs, who holds it and whether it burns, or the debug
    /// override while one is set. Hunger, cuffs, a hold and a fire are sources of their own, as a healthy body's snapshot doesn't change with them. Kept out of
    /// <see cref="MainHudSubSystem"/>, which is at its class-size ratchet.
    /// </summary>
    public sealed class AlertStackPresenter
    {
        private MainHudView _view;
        private HumanHealthController _health;
        private HungerController _hunger;
        private BodyDraggable _draggable;
        private NapalmSubSystem _napalm;
        private AlertStackState? _debugOverride;

        /// <summary>The stack on the HUD now.</summary>
        public AlertStackState Shown { get; private set; }

        /// <summary>The debug override, or an all-clear stack.</summary>
        public AlertStackState DebugOverride => _debugOverride ?? default;

        public void AttachView(MainHudView view)
        {
            _view = view;
            Refresh();
        }

        public void Bind(GameObject body)
        {
            Unbind();
            _health = body.GetComponentInChildren<HumanHealthController>();
            _hunger = body.GetComponentInChildren<HungerController>();
            if (_health != null)
            {
                _health.SnapshotChanged += HandleSnapshotChanged;
            }

            if (_hunger != null)
            {
                _hunger.Changed += Refresh;
            }

            _draggable = body.GetComponentInChildren<BodyDraggable>();
            if (_draggable != null)
            {
                _draggable.GripChanged += Refresh;
            }

            BodyRestraint.LocalChanged += Refresh;
            if (SubSystems.TryGet(out _napalm) && _napalm != null)
            {
                _napalm.BurningChanged += Refresh;
            }

            Refresh();
        }

        public void Unbind()
        {
            if (_health != null)
            {
                _health.SnapshotChanged -= HandleSnapshotChanged;
            }

            if (_hunger != null)
            {
                _hunger.Changed -= Refresh;
            }

            if (_draggable != null)
            {
                _draggable.GripChanged -= Refresh;
            }

            BodyRestraint.LocalChanged -= Refresh;
            if (_napalm != null)
            {
                _napalm.BurningChanged -= Refresh;
            }

            _napalm = null;

            _health = null;
            _hunger = null;
            _draggable = null;
            Refresh();
        }

        /// <summary>Forces a whole stack over the live one; null goes back to the live one.</summary>
        public void SetDebugOverride(AlertStackState? state)
        {
            _debugOverride = state;
            Refresh();
        }

        private void HandleSnapshotChanged(HealthSnapshot snapshot) => Push(snapshot);

        private void Refresh()
        {
            if (_health != null)
            {
                Push(_health.Snapshot);
            }
            else
            {
                Show(_debugOverride ?? default);
            }
        }

        private void Push(HealthSnapshot snapshot) =>
            Show(_debugOverride ?? AlertStackMapping.ToAlertStackState(
                HealthAlertStackMapper.Compute(snapshot),
                AtmosAlertStackMapper.Compute(snapshot.Environment),
                _hunger != null ? _hunger.Stage : HungerStage.NotHungry,
                _hunger != null && _hunger.IsFull,
                BodyGrab.StageOn(_draggable),
                NapalmSubSystem.IsAlight(_health.NetworkObject)));

        /// <summary>
        /// Single funnel for every stack shown. Fires the personal alert cue (audio.md §6) when a hazard newly appears (an
        /// escalation already showing does not re-trigger it), then forwards to the view.
        /// </summary>
        private void Show(AlertStackState state)
        {
            if (_view == null)
            {
                return;
            }

            if (AlertStackAudioMapper.HasNewAlert(Shown, state))
            {
                SubSystems.GetOrNull<PersonalAudioSubSystem>()?.PlayAlertCue();
            }

            Shown = state;
            _view.SetAlertState(state);
        }
    }
}
