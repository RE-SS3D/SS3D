using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MainHud.Vitals
{
    /// <summary>
    /// The vitals column (main-hud.md §5; UI bible #gameplay/vitals): health, body and internals down the right edge, with
    /// no panel. <see cref="VitalsHud"/> feeds it the local body's state; one ticker moves what animates in all three
    /// while the column is on screen.
    /// </summary>
    public sealed class VitalsColumn : VisualElement
    {
        private const long TickMs = 16;

        private readonly VitalsHealthIcon _health = new();
        private readonly VitalsBodyIcon _body = new();
        private readonly VitalsInternalsIcon _internals = new();
        private IVisualElementScheduledItem _ticker;

        public VitalsColumn()
        {
            AddToClassList("vitals");
            pickingMode = PickingMode.Ignore;
            Add(_health);
            Add(_body);
            Add(_internals);

            _body.Clicked += () => BodyClicked?.Invoke();
            _internals.Clicked += () => InternalsClicked?.Invoke();

            RegisterCallback<AttachToPanelEvent>(_ =>
            {
                _ticker ??= schedule.Execute(Tick).Every(TickMs);
                _ticker.Resume();
            });
            RegisterCallback<DetachFromPanelEvent>(_ => _ticker?.Pause());
        }

        /// <summary>The body icon was clicked: examine yourself.</summary>
        public event Action BodyClicked;

        /// <summary>The internals icon was clicked: turn internals on or off.</summary>
        public event Action InternalsClicked;

        public void SetHealth(VitalsHealthBand band) => _health.SetBand(band);

        /// <summary>Every part, indexed by <see cref="SS3D.Systems.Health.BodyZone"/>.</summary>
        public void SetBody(VitalsPart[] parts) => _body.SetParts(parts);

        public void SetInternals(VitalsInternals state) => _internals.SetState(state);

        /// <summary>Hidden for a body with no health to read.</summary>
        public void SetShown(bool shown)
        {
            DisplayStyle display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            if (style.display != display)
            {
                style.display = display;
            }
        }

        private void Tick()
        {
            if (!IsOnScreen())
            {
                return;
            }

            float now = Time.realtimeSinceStartup;
            _health.Tick(now);
            _body.Tick(now);
            _internals.Tick(now);
        }

        /// <summary>False while this or the HUD around it is hidden, so nothing repaints off screen.</summary>
        private bool IsOnScreen()
        {
            for (VisualElement element = this; element != null; element = element.parent)
            {
                if (element.resolvedStyle.display == DisplayStyle.None)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
