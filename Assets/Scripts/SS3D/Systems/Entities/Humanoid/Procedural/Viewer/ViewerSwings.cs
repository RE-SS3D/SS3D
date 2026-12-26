using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Entities.Data;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// Swings played on both bodies the way the game plays them: the twin through <c>AnimationOrchestrator</c>'s parameters,
    /// the procedural body through <see cref="ProceduralCombatState"/>. Part of the Actions section.
    /// </summary>
    public sealed class ViewerSwings
    {
        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerSwings(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        private int _nextSwingVariant;
        private float _windupOverride = -1f;
        private float _twinSwingStrikeTime = float.NegativeInfinity;

        private static readonly string[] SwingNames = { "Horizontal", "Overhead", "Backhand" };

        /// <summary>Swings play in the Melee stance, with the held weapon or the fists.</summary>
        public bool CanSwing => _viewer.Stance == ViewerStance.Melee && _viewer.ProceduralAnimator != null && !_viewer.ActionCapture.IsCapturing && !_viewer.Interactions.FullBodyInteractionPlaying
            && !_viewer.Hits.Staggered;

        /// <summary>The swing's windup: the held weapon's profile (the fists' when empty-handed) unless overridden.</summary>
        public float CurrentWindup
        {
            get
            {
                if (_windupOverride >= 0f)
                {
                    return _windupOverride;
                }

                GameObject weapon = _viewer.Loadout.Weapon;
                return weapon != null && weapon.TryGetComponent(out MeleeWeaponItemExtension melee)
                    ? melee.Profile.WindupSeconds
                    : MeleeWeaponProfile.Fists.WindupSeconds;
            }
        }

        /// <summary>
        /// Swings on both bodies: <paramref name="variant"/> (or the next in the game's cycle when negative) with a windup
        /// of <paramref name="windupSeconds"/> (the weapon's when negative, natural speed when 0), quantized as the snapshot carries it.
        /// </summary>
        public void Swing(int variant = -1, float windupSeconds = -1f)
        {
            if (!CanSwing)
            {
                return;
            }

            int count = MeleeSwingAnimation.Variants.Length;
            if (variant < 0)
            {
                variant = _nextSwingVariant % count;
            }

            _nextSwingVariant = (variant + 1) % count;
            _viewer.Throws.DropUnreleasedThrow();
            float windup = windupSeconds >= 0f ? windupSeconds : CurrentWindup;
            float sent = MeleeSwingAnimation.DequantizeWindup(MeleeSwingAnimation.QuantizeWindup(windup));
            _viewer.Actions.Begin(ProceduralAction.Swing, (byte)variant, sent);
            PlayTwinSwing(variant, sent);
        }

        /// <summary>As <c>AnimationOrchestrator.PlayAttackTrigger</c>: the variant, the windup's rate, then the trigger.</summary>
        private void PlayTwinSwing(int variant, float windup)
        {
            if (_viewer.Twin.Animator == null || !_viewer.Twin.Body.activeSelf || !MeleeSwingAnimation.TryGetSwing(variant, out MeleeSwingAnimation.Swing swing))
            {
                return;
            }

            float rate = MeleeSwingAnimation.ComputeWindupRate(variant, windup);
            _viewer.Twin.SetInt(Animations.Humanoid.AttackVariant, variant);
            _viewer.Twin.SetFloat(Animations.Humanoid.AttackRate, rate);
            _twinSwingStrikeTime = Time.time + (swing.StrikeSeconds / rate);
            _viewer.Twin.Animator.ResetTrigger(Animations.Humanoid.AttackSwing);
            _viewer.Twin.Animator.SetTrigger(Animations.Humanoid.AttackSwing);
            _viewer.TwinMarks.TimeAction(Animator.StringToHash(swing.StateName), swing.StrikeSeconds / swing.LengthSeconds);
        }

        /// <summary>As <c>AnimationOrchestrator.TickSwingTempo</c>: past the strike the follow-through plays at natural speed.</summary>
        internal void TickTwinTempo()
        {
            if (float.IsNegativeInfinity(_twinSwingStrikeTime) || Time.time < _twinSwingStrikeTime)
            {
                return;
            }

            _twinSwingStrikeTime = float.NegativeInfinity;
            _viewer.Twin.SetFloat(Animations.Humanoid.AttackRate, 1f);
        }

        internal void DrawSection()
        {
            GUILayout.Label("Swings", ViewerGui.SmallLabel());
            if (_viewer.Stance != ViewerStance.Melee)
            {
                GUILayout.Label("Swings play in the Melee stance (with the weapon, or the fists when empty-handed).", ViewerGui.SmallLabel());
            }

            GUI.enabled = CanSwing && !_viewer.TimingCheck.IsRunning;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Swing (Q)"))
            {
                Swing();
            }

            for (int variant = 0; variant < MeleeSwingAnimation.Variants.Length; variant++)
            {
                if (GUILayout.Button(SwingNames[variant]))
                {
                    Swing(variant);
                }
            }

            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label($"Windup {CurrentWindup:F2} s", GUILayout.Width(90f));
            float windup = GUILayout.HorizontalSlider(CurrentWindup, 0.04f, MeleeSwingAnimation.WindupQuantizedMax * MeleeSwingAnimation.WindupQuantumSeconds);
            if (Mathf.Abs(windup - CurrentWindup) > 0.001f)
            {
                _windupOverride = windup;
            }

            if (GUILayout.Button("Weapon's", GUILayout.Width(70f)))
            {
                _windupOverride = -1f;
            }

            GUILayout.EndHorizontal();
            GUI.enabled = true;
        }
    }
}
