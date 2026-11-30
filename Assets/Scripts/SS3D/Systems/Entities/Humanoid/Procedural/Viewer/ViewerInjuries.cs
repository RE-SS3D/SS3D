using SS3D.Systems.Entities.Data;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The Floor section's injuries (Phase 4). Sliders set each leg's and arm's damage (as a share of the 75-brute disabled
    /// line) and the shock, and the viewer works out what the game would send from them, as <c>HumanoidBodyStateBridge</c> and
    /// health do: the limp side (a leg past 30%, the worse one), <c>InjuredLeg</c> (the worse leg, or the shock stumble when
    /// higher), each arm's injury, and how much slower the body moves (the worse leg's wound tier, and 0.85 more from shock 35).
    /// Both bodies get them; the twin's Additive layer takes the game's injury weight.
    /// </summary>
    public sealed class ViewerInjuries
    {
        // HumanoidBodyStateBridge.LimpThreshold, and the leg wound tiers' movement (HealthConstants, OrganSimulation).
        private const float LimpThreshold = 0.3f;
        private const float WoundShare = HealthConstants.WoundThreshold / HealthConstants.DisabledThreshold;
        private const float SevereShare = HealthConstants.SevereThreshold / HealthConstants.DisabledThreshold;

        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerInjuries(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        private float _legLeft;
        private float _legRight;
        private float _armLeft;
        private float _armRight;
        private float _shock;
        private int _waveSequence;

        public float LegLeft { get => _legLeft; set => _legLeft = Mathf.Clamp01(value); }
        public float LegRight { get => _legRight; set => _legRight = Mathf.Clamp01(value); }
        public float ArmLeft { get => _armLeft; set => _armLeft = Mathf.Clamp01(value); }
        public float ArmRight { get => _armRight; set => _armRight = Mathf.Clamp01(value); }

        /// <summary>Shock, 0 to just under the Downed line (the Downed states come later).</summary>
        public float Shock { get => _shock; set => _shock = Mathf.Clamp(value, 0f, HealthConstants.ShockDownedThreshold - 0.01f); }

        /// <summary>The leg the body limps on, as <c>HumanoidBodyStateBridge</c> picks it.</summary>
        public LimpSide Limp => _legLeft > LimpThreshold && _legLeft > _legRight ? LimpSide.Left
            : _legRight > LimpThreshold ? LimpSide.Right
            : LimpSide.None;

        /// <summary>The game's <c>InjuredLeg</c>: the worse leg, or the shock stumble when that is higher.</summary>
        public float InjuredLeg => Mathf.Max(Mathf.Max(_legLeft, _legRight), ShockSimulation.StumbleIntensity(_shock));

        /// <summary>Health's movement multiplier: the worse leg's wound tier, and 0.85 more from shock 35.</summary>
        public float InjurySpeedMultiplier => Mathf.Min(LegSpeed(_legLeft), LegSpeed(_legRight))
            * (_shock >= HealthConstants.ShockWarningThreshold ? HealthConstants.ShockStumbleSpeedMultiplier : 1f);

        internal int WaveSequence => _waveSequence;

        /// <summary>Every injury and the shock at once, unclamped: a capture borrows them and puts them back.</summary>
        internal (float LegLeft, float LegRight, float ArmLeft, float ArmRight, float Shock) Levels
        {
            get => (_legLeft, _legRight, _armLeft, _armRight, _shock);
            set => (_legLeft, _legRight, _armLeft, _armRight, _shock) = value;
        }

        /// <summary>The injured wave on both bodies (the game's Emote trigger: it plays only while limping).</summary>
        public void Wave()
        {
            if (Limp == LimpSide.None || _viewer.ActionCapture.IsCapturing || _viewer.InjuryCapture.IsCapturing)
            {
                return;
            }

            _waveSequence++;
            if (_viewer.Twin.Animator != null && _viewer.Twin.Body.activeSelf)
            {
                _viewer.Twin.Animator.ResetTrigger(Animations.Humanoid.Emote);
                _viewer.Twin.Animator.SetTrigger(Animations.Humanoid.Emote);
            }
        }

        private static float LegSpeed(float damage)
        {
            return damage >= 1f ? HealthConstants.LimbDisabledMovementMultiplier
                : damage >= SevereShare ? HealthConstants.LimbSevereMovementMultiplier
                : damage >= WoundShare ? HealthConstants.LimbWoundMovementMultiplier
                : 1f;
        }

        /// <summary>As <c>AnimationOrchestrator.ApplyInjuries</c>: the limp, the injuries and the Additive layer's injury weight.</summary>
        internal void DriveTwin()
        {
            _viewer.Twin.SetInt(Animations.Humanoid.LimpSide, (int)Limp);
            _viewer.Twin.SetFloat(Animations.Humanoid.InjuredLeg, InjuredLeg);
            _viewer.Twin.SetFloat(Animations.Humanoid.InjuredArmLeft, _armLeft);
            _viewer.Twin.SetFloat(Animations.Humanoid.InjuredArmRight, _armRight);
        }

        /// <summary>The twin's Additive layer target without a stagger or flinch: the game's injury weight.</summary>
        internal float TwinAdditive => HurtingOverlay.TargetWeight(InjuredLeg, Mathf.Max(_armLeft, _armRight));

        internal void DrawSection()
        {
            GUILayout.Label("Injuries", ViewerGui.SmallLabel());
            _legLeft = InjurySlider("Left leg", _legLeft);
            _legRight = InjurySlider("Right leg", _legRight);
            _armLeft = InjurySlider("Left arm", _armLeft);
            _armRight = InjurySlider("Right arm", _armRight);
            GUILayout.BeginHorizontal();
            GUILayout.Label($"Shock {_shock:F0}", GUILayout.Width(110f));
            _shock = GUILayout.HorizontalSlider(_shock, 0f, HealthConstants.ShockDownedThreshold - 1f);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Healthy"))
            {
                _legLeft = _legRight = _armLeft = _armRight = _shock = 0f;
            }

            GUI.enabled = Limp != LimpSide.None && !_viewer.ActionCapture.IsCapturing && !_viewer.InjuryCapture.IsCapturing;
            if (GUILayout.Button("Wave"))
            {
                Wave();
            }

            GUI.enabled = true;
            GUILayout.EndHorizontal();
            string limp = _viewer.ProceduralAnimator != null ? $"{_viewer.ProceduralAnimator.Limp:F2}" : "-";
            string overlay = _viewer.ProceduralAnimator != null ? $"{_viewer.ProceduralAnimator.HurtingOverlayWeight:F2}" : "-";
            GUILayout.Label($"Limp {Limp} (InjuredLeg {InjuredLeg:F2}, limp {limp}), speed x{InjurySpeedMultiplier:F2}, hurting overlay {overlay}", ViewerGui.SmallLabel());

            _viewer.InjuryCapture.DrawSection();
        }

        private static float InjurySlider(string label, float value)
        {
            string tier = value >= 1f ? "disabled" : value >= SevereShare ? "severe" : value >= WoundShare ? "wound" : value > 0f ? "bruised" : "";
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{label} {value * 100f:F0}% {tier}", GUILayout.Width(150f));
            float result = GUILayout.HorizontalSlider(value, 0f, 1f);
            GUILayout.EndHorizontal();
            return result;
        }
    }
}
