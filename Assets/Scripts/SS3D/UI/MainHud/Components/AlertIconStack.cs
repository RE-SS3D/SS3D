#pragma warning disable SS3D0014 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt N1)
using DG.Tweening;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.Inputs;
using SS3D.UI.MainHud;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SS3D.UI.MainHud.Components
{
    /// <summary>
    /// Hazards the alert icon stack can show. Base set matches main-hud.md §9; Bleeding and
    /// CardiacArrest are additions (health vitals) not yet in that design table.
    /// Health hazards (LowOxygen, Dying, Bleeding, CardiacArrest) are live via
    /// <see cref="SS3D.Systems.Health.HealthAlertStackMapper"/>; turf Hot/Cold/pressure/Fire
    /// (+ turf LowOxygen), SealBreach and TankLow via <see cref="SS3D.Systems.Health.AtmosAlertStackMapper"/>. Remaining
    /// hazards stay None until those systems exist (F4 / <c>alertstack</c> full-stack override).
    /// </summary>
    public enum AlertHazard
    {
        Fire,
        Hot,
        Cold,
        LowPressure,
        HighPressure,
        Radiation,
        Hunger,
        Thirst,
        Pulling,
        Restrained,
        LowOxygen,
        Dying,
        Bleeding,
        CardiacArrest,
        SealBreach,
        Invincible,
        TankLow,
        Shock,
        Held,
        Choked,

        /// <summary>The body itself burns, wherever it goes; <see cref="Fire"/> is the air around it.</summary>
        Alight,
    }

    /// <summary>
    /// How urgently a hazard reads: hidden, a plain amber warning, or a pulsing red critical.
    /// <see cref="AlertHazard.Dying"/> and <see cref="AlertHazard.CardiacArrest"/> never use
    /// <see cref="Warning"/> — they either aren't happening or they're critical. Only <see cref="AlertHazard.Hunger"/> uses
    /// <see cref="Serious"/>, an orange step between the two, and <see cref="Good"/>, a green state that is no hazard (full).
    /// </summary>
    public enum AlertSeverity
    {
        None,
        Warning,
        Critical,
        Serious,
        Good,
    }

    /// <summary>
    /// Which hazards are currently active on the local player, and at what severity. Every field defaults to
    /// <see cref="AlertSeverity.None"/> (a healthy, unencumbered character shows an empty stack).
    /// <see cref="MainHudSubSystem"/> fills health fields from <see cref="SS3D.Systems.Health.HealthAlertStackMapper"/>
    /// unless a debug override is set; other systems should write into this struct the same way when they exist.
    /// </summary>
    public struct AlertStackState
    {
        public AlertSeverity Fire;
        public AlertSeverity Hot;
        public AlertSeverity Cold;
        public AlertSeverity LowPressure;
        public AlertSeverity HighPressure;
        public AlertSeverity Radiation;
        public AlertSeverity Hunger;
        public AlertSeverity Thirst;
        public AlertSeverity Pulling;
        public AlertSeverity Restrained;
        public AlertSeverity LowOxygen;
        public AlertSeverity Dying;
        public AlertSeverity Bleeding;
        public AlertSeverity CardiacArrest;
        public AlertSeverity SealBreach;
        public AlertSeverity Invincible;
        public AlertSeverity TankLow;
        public AlertSeverity Shock;
        public AlertSeverity Held;
        public AlertSeverity Choked;
        public AlertSeverity Alight;

        public AlertSeverity this[AlertHazard hazard] => hazard switch
        {
            AlertHazard.Fire => Fire,
            AlertHazard.Hot => Hot,
            AlertHazard.Cold => Cold,
            AlertHazard.LowPressure => LowPressure,
            AlertHazard.HighPressure => HighPressure,
            AlertHazard.Radiation => Radiation,
            AlertHazard.Hunger => Hunger,
            AlertHazard.Thirst => Thirst,
            AlertHazard.Pulling => Pulling,
            AlertHazard.Restrained => Restrained,
            AlertHazard.LowOxygen => LowOxygen,
            AlertHazard.Dying => Dying,
            AlertHazard.Bleeding => Bleeding,
            AlertHazard.CardiacArrest => CardiacArrest,
            AlertHazard.SealBreach => SealBreach,
            AlertHazard.Invincible => Invincible,
            AlertHazard.TankLow => TankLow,
            AlertHazard.Shock => Shock,
            AlertHazard.Held => Held,
            AlertHazard.Choked => Choked,
            AlertHazard.Alight => Alight,
            _ => AlertSeverity.None,
        };
    }

    /// <summary>
    /// Top-right icon-only hazard stack. Only active hazards render; hovering any icon reveals its label.
    /// Each chip re-styles between the plain "warning" border and the pulsing "critical" glow based on its
    /// live <see cref="AlertSeverity"/>, matching the Main HUD mockup.
    /// </summary>
    [UxmlElement]
    public partial class AlertIconStack : VisualElement
    {
        private static readonly (AlertHazard Hazard, string Label)[] Chips =
        {
            (AlertHazard.Fire, "Fire"),
            (AlertHazard.Hot, "Hot"),
            (AlertHazard.Cold, "Cold"),
            (AlertHazard.LowPressure, "Low Pressure"),
            (AlertHazard.HighPressure, "High Pressure"),
            (AlertHazard.Radiation, "Radiation"),
            (AlertHazard.Hunger, "Hunger"),
            (AlertHazard.Thirst, "Thirst"),
            (AlertHazard.Pulling, "Pulling"),
            (AlertHazard.Restrained, "Restrained"),
            (AlertHazard.LowOxygen, "Low Oxygen"),
            (AlertHazard.Dying, "Dying / Critical"),
            (AlertHazard.Bleeding, "Bleeding"),
            (AlertHazard.CardiacArrest, "Cardiac Arrest"),
            (AlertHazard.SealBreach, "Seal Breach"),
            (AlertHazard.Invincible, "Invincible - Editor"),
            (AlertHazard.TankLow, "Tank Low"),
            (AlertHazard.Shock, "Shock"),
            (AlertHazard.Held, "Held"),
            (AlertHazard.Choked, "Choked"),
            (AlertHazard.Alight, "On fire"),
        };

        private readonly AlertChip[] _chips;

        // Parameterless ctor required by [UxmlElement]; real construction happens via the icon-set overload,
        // called from MainHudView once the catalog's AlertIconSet is available.
        public AlertIconStack()
            : this(default)
        {
        }

        public AlertIconStack(AlertIconSet icons)
        {
            AddToClassList("alert-icon-stack");

            // First, so the hazards beside them don't jump when they come and go.
            Add(new EvacChip());
            Add(new BittenChip(icons.Bitten));

            _chips = new AlertChip[Chips.Length];
            for (int i = 0; i < Chips.Length; i++)
            {
                (AlertHazard hazard, string label) = Chips[i];
                AlertChip chip = new(hazard, label, icons[hazard]);
                _chips[i] = chip;
                Add(chip);
            }
        }

        public void SetState(AlertStackState state)
        {
            foreach (AlertChip chip in _chips)
            {
                chip.SetSeverity(state[chip.Hazard]);
            }
        }

        /// <summary>
        /// Every frame: the On fire chip names the resist key only while the key would roll the fire out. In a hold it does something
        /// else, and floating nothing.
        /// </summary>
        public void NameRollKey(bool mayRoll)
        {
            foreach (AlertChip chip in _chips)
            {
                if (chip.Hazard == AlertHazard.Alight)
                {
                    chip.NameRollKey(mayRoll);
                }
            }
        }

        private sealed class AlertChip : VisualElement
        {
            private const float BorderPulseDuration = 0.5f;

            // #b94848 (--ss3d-feedback-danger) at low vs full alpha — only the stroke blinks.
            private static readonly Color BorderCriticalDim = new(0.725f, 0.282f, 0.282f, 0.25f);
            private static readonly Color BorderCriticalBright = new(0.9f, 0.32f, 0.32f, 1f);

            public AlertHazard Hazard { get; }

            private readonly VisualElement _box;
            private readonly VisualElement _glyph;
            private readonly Label _label;
            private readonly string _name;
            private Tween _borderTween;
            private float _borderPulse;
            private AlertSeverity _severity;
            private bool _mayRoll;

            public AlertChip(AlertHazard hazard, string label, Sprite icon)
            {
                Hazard = hazard;
                _name = label;
                AddToClassList("alert-chip");
                EnableInClassList("alert-chip--hunger", hazard == AlertHazard.Hunger);
                style.display = DisplayStyle.None;

                _box = new VisualElement();
                _box.AddToClassList("alert-chip__box");

                VisualElement glyph = _glyph = new VisualElement();
                glyph.AddToClassList("alert-chip__glyph");
                glyph.pickingMode = PickingMode.Ignore;
                if (icon != null)
                {
                    glyph.style.backgroundImage = new StyleBackground(icon);
                }

                _box.Add(glyph);

                Label chipLabel = _label = new Label(label);
                chipLabel.AddToClassList("alert-chip__label");
                chipLabel.AddToClassList("font-arcade");
                chipLabel.pickingMode = PickingMode.Ignore;

                // A chosen state, not a passing hazard: say where it came from without a hover.
                // And someone held or on fire has a way out, which the label names.
                EnableInClassList("alert-chip--labelled", hazard is AlertHazard.Invincible or AlertHazard.Held or AlertHazard.Choked or AlertHazard.Alight);

                Add(_box);
                Add(chipLabel);

                RegisterCallback<PointerEnterEvent>(_ => AddToClassList("alert-chip--hovered"));
                RegisterCallback<PointerLeaveEvent>(_ => RemoveFromClassList("alert-chip--hovered"));
                RegisterCallback<DetachFromPanelEvent>(_ => StopBorderPulse());
            }

            public void SetSeverity(AlertSeverity severity)
            {
                if (_severity == severity)
                {
                    return;
                }

                _severity = severity;
                style.display = severity == AlertSeverity.None ? DisplayStyle.None : DisplayStyle.Flex;
                EnableInClassList("alert-chip--critical", severity == AlertSeverity.Critical);
                EnableInClassList("alert-chip--serious", severity == AlertSeverity.Serious);
                EnableInClassList("alert-chip--good", severity == AlertSeverity.Good);
                bool gripped = Hazard is AlertHazard.Held or AlertHazard.Choked;
                if (gripped)
                {
                    // The interaction's own icon, whose database loads after the HUD is built, so not from the constructor.
                    _glyph.style.backgroundImage = new StyleBackground(InteractionIconLookup.Grab);
                }

                _label.text = severity == AlertSeverity.Good ? "Full" : gripped ? KeyLabel("resist") : _mayRoll ? KeyLabel("roll") : _name;

                if (severity == AlertSeverity.Critical)
                {
                    StartBorderPulse();
                }
                else
                {
                    StopBorderPulse();
                }
            }

            public void NameRollKey(bool mayRoll)
            {
                if (_mayRoll != mayRoll)
                {
                    _mayRoll = mayRoll;
                    _label.text = mayRoll ? KeyLabel("roll") : _name;
                }
            }

            /// <summary>"Held - C to resist", "On fire - C to roll", by the key it is bound to now.</summary>
            private string KeyLabel(string does) => SubSystems.TryGet(out InputSubSystem input) && input != null
                ? $"{_name} - {input.Resist.GetBindingDisplayString()} to {does}"
                : _name;

            // Pulses the box's rounded border color, and hunger's icon with it (owner, 2026-12-24). UITK has no CSS keyframe equivalent, so DOTween
            // drives it the same way MainHudView drives show/hide.
            private void StartBorderPulse()
            {
                StopBorderPulse();
                _borderPulse = 0f;
                ApplyBorderColor(BorderCriticalDim);
                _borderTween = DOTween.To(
                        () => _borderPulse,
                        value =>
                        {
                            _borderPulse = value;
                            ApplyBorderColor(Color.Lerp(BorderCriticalDim, BorderCriticalBright, value));
                        },
                        1f,
                        BorderPulseDuration)
                    .SetLoops(-1, LoopType.Yoyo)
                    .SetEase(Ease.InOutSine)
                    .SetUpdate(true);
            }

            private void StopBorderPulse()
            {
                _borderTween?.Kill();
                _borderTween = null;
                _borderPulse = 0f;
                // Drop inline overrides so USS colors apply again.
                _glyph.style.opacity = StyleKeyword.Null;
                _box.style.borderTopColor = StyleKeyword.Null;
                _box.style.borderRightColor = StyleKeyword.Null;
                _box.style.borderBottomColor = StyleKeyword.Null;
                _box.style.borderLeftColor = StyleKeyword.Null;
            }

            private void ApplyBorderColor(Color color)
            {
                if (Hazard == AlertHazard.Hunger)
                {
                    _glyph.style.opacity = color.a;
                }

                _box.style.borderTopColor = color;
                _box.style.borderRightColor = color;
                _box.style.borderBottomColor = color;
                _box.style.borderLeftColor = color;
            }
        }
    }
}
