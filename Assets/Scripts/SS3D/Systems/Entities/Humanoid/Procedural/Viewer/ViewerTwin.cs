using System.Collections.Generic;
using SS3D.Systems.Entities.Character;
using SS3D.Systems.Entities.Data;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The Animator-driven twin: its body and Animator, driven with the parameters the game sets, from the same viewer state
    /// as the procedural body, and the game's presentation-only body motion on it.
    /// </summary>
    internal sealed class ViewerTwin
    {
        internal const int UpperBodyLayer = 1;

        private static readonly int RifleAimIdleState = Animator.StringToHash("Rifle Aim Idle");
        private static readonly int PistolAimIdleState = Animator.StringToHash(PistolStanceAnimation.AimIdleState);
        private static readonly int HoldDefaultState = Animator.StringToHash("Hold Default");

        /// <summary><c>AnimationOrchestrator.ThrowLayerWeightLerp</c>: the Upper Body layer's rate around a throw.</summary>
        private const float ThrowLayerWeightLerp = 12f;
        /// <summary><c>AnimationOrchestrator._upperBodyWeightLerp</c> on the Human.</summary>
        private const float UpperBodyWeightLerp = 6f;

        /// <summary><c>AnimationOrchestrator.InteractionLayerFadeOutLerp</c>: the Upper Body layer's fade after a reach or a throw.</summary>
        private const float InteractionLayerFadeOutLerp = 1f / InteractionAnimation.LayerFadeOutSeconds;

        /// <summary><c>AnimationOrchestrator.OwnerLocomotionSmoothing</c>: the owner's blend eases at this rate (1/s) on top of the world ramp.</summary>
        private const float OwnerLocomotionSmoothing = 12f;

        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerTwin(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        private readonly HashSet<int> _twinParameters = new();
        private HumanoidCombatMode _twinMode;
        private bool _twinPistolStance;
        private float _twinPistol;
        private float _twinUpperWeight;

        private HumanoidReachIk _twinReach;
        private HumanoidTurnLean _twinTurnLean;
        private Vector2 _easedGait;
        private float _easedSpeed;

        /// <summary>The twin's root object.</summary>
        internal GameObject Body { get; private set; }

        internal Animator Animator { get; private set; }

        /// <summary>The game's reach for pickups and put-downs, which the twin runs.</summary>
        internal HumanoidReachIk Reach => _twinReach;

        /// <summary>The Animator's Speed the last frame published (gait units): it picks the fall, as Ragdoll reads it.</summary>
        internal float PublishedGaitSpeed { get; private set; }

        /// <summary>Stance capture: the twin walks or runs one way where it stands.</summary>
        internal Vector2 CaptureGait { get; set; }

        /// <summary>The twin, copied from <paramref name="humanPrefab"/> under the viewer, with its body motion set up.</summary>
        internal void Build(GameObject humanPrefab)
        {
            Body = OfflineHumanoid.Instantiate(humanPrefab, _viewer.transform, "Animator Human");
            Animator = Body.GetComponent<Animator>();
            SetUpBodyMotion();
            foreach (AnimatorControllerParameter parameter in Animator.parameters)
            {
                _twinParameters.Add(parameter.nameHash);
            }
        }

        /// <summary>The eased locomotion from rest (a restart).</summary>
        internal void ResetEasing()
        {
            _easedGait = Vector2.zero;
            _easedSpeed = 0f;
        }

        /// <summary>After the twin is driven: the Speed the next frame's fall goes by.</summary>
        internal void PublishGaitSpeed()
        {
            PublishedGaitSpeed = _easedSpeed;
        }

        /// <summary>The parameters <c>AnimationOrchestrator</c> sets for locomotion and combat, from the same viewer state.</summary>
        internal void Drive(float dt)
        {
            if (Animator == null || !Body.activeSelf)
            {
                return;
            }

            // The game's Ragdoll runs first; while it holds the pose (a bone blend, a get-up) the drivers are off.
            if (!_viewer.TwinFloor.Tick())
            {
                return;
            }

            _viewer.Swings.TickTwinTempo();
            Vector2 gait = _easedGait;
            float speed = _easedSpeed;
            bool strafing = _viewer.Driver.Strafing;
            if (CaptureGait != Vector2.zero)
            {
                // Stance capture: the twin walks or runs one way where it stands (its clips have no root motion here).
                gait = CaptureGait;
                speed = CaptureGait.magnitude;
                strafing = false;
            }

            HumanoidCombatMode mode = ViewerScene.ModeOf(_viewer.Stance);
            bool combat = mode.IsCombat();
            bool pistol = _viewer.Stance == ViewerStance.Pistol;

            SetBool(Animations.Humanoid.CombatMode, combat || strafing);
            SetInt(Animations.Humanoid.CombatStance, combat ? (int)mode : strafing ? 1 : 0);
            SetFloat(Animations.Humanoid.VelX, gait.x);
            SetFloat(Animations.Humanoid.VelZ, gait.y);
            SetFloat(Animations.Humanoid.RangedVelX, _viewer.Loadout.WeaponInLeftHand ? -gait.x : gait.x);
            SetFloat(Animations.Humanoid.MovementSpeed, speed);
            SetFloat(Animations.Humanoid.Turn, _viewer.Driver.Turn);
            SetFloat(Animations.Humanoid.LocoRate, 1f);
            SetInt(Animations.Humanoid.ArmHold, combat && _viewer.Loadout.Weapon != null ? (int)ArmHoldPose.Weapon : (int)ArmHoldPose.Default);
            SetBool(Animations.Humanoid.MirrorUpperBody, _viewer.Loadout.WeaponInLeftHand);
            // As AnimationOrchestrator.ApplyLocomotion and ApplyFullBodyOverride: Downed crawls on Full Body Override.
            bool downed = _viewer.CurrentPresentation == ProceduralPresentation.Downed;
            SetBool(Animations.Humanoid.IsCrawling, downed);
            if (Animator.layerCount > ViewerTwinFloor.FullBodyOverrideLayer)
            {
                Animator.SetLayerWeight(ViewerTwinFloor.FullBodyOverrideLayer, downed ? 1f : 0f);
            }

            _viewer.Interactions.DriveTwin();
            _viewer.Injuries.DriveTwin();
            _viewer.Hits.DriveTwin(dt);

            _twinPistol = Mathf.MoveTowards(_twinPistol, pistol ? 1f : 0f, dt / PistolStanceAnimation.BlendSeconds);
            SetFloat(Animations.Humanoid.PistolHold, _twinPistol);
            _twinUpperWeight = UpperBodyWeight(combat, dt);
            if (Animator.layerCount > UpperBodyLayer)
            {
                Animator.SetLayerWeight(UpperBodyLayer, _twinUpperWeight);
            }

            // As AnimationOrchestrator.ApplyCombat: entering Ranged cross-fades to the aim idle for the hold.
            if (mode == HumanoidCombatMode.Ranged && (_twinMode != HumanoidCombatMode.Ranged || _twinPistolStance != pistol))
            {
                Animator.CrossFadeInFixedTime(pistol ? PistolAimIdleState : RifleAimIdleState, 0.1f, UpperBodyLayer);
            }
            else if (mode == HumanoidCombatMode.Melee && _twinMode == HumanoidCombatMode.Ranged)
            {
                Animator.CrossFadeInFixedTime(HoldDefaultState, 0.1f, UpperBodyLayer);
            }

            _twinMode = mode;
            _twinPistolStance = pistol;
        }

        internal void SetFloat(int hash, float value)
        {
            if (_twinParameters.Contains(hash))
            {
                Animator.SetFloat(hash, value);
            }
        }

        internal void SetInt(int hash, int value)
        {
            if (_twinParameters.Contains(hash))
            {
                Animator.SetInteger(hash, value);
            }
        }

        internal void SetBool(int hash, bool value)
        {
            if (_twinParameters.Contains(hash))
            {
                Animator.SetBool(hash, value);
            }
        }

        /// <summary>
        /// The game's body motion on the twin (develop's character controller port): <see cref="HumanoidReachIk"/> for pickups and
        /// put-downs, and <see cref="HumanoidTurnLean"/>. <c>OfflineHumanoid</c> turns every behaviour off; both are presentation
        /// only and run after the twin's Animator.
        /// </summary>
        private void SetUpBodyMotion()
        {
            _twinReach = Body.GetComponent<HumanoidReachIk>();
            if (_twinReach != null)
            {
                _twinReach.enabled = true;
            }

            _twinTurnLean = Body.GetComponent<HumanoidTurnLean>();
        }

        /// <summary>
        /// The turn lean runs while the body stands, as the game's checks <c>Ragdoll.Presentation</c> (the twin has no
        /// <c>Ragdoll</c>). Turning it on resets its model, as the game's settles it.
        /// </summary>
        internal void DriveTurnLean()
        {
            bool standing = _viewer.CurrentPresentation == ProceduralPresentation.Standing;
            if (_twinTurnLean != null && _twinTurnLean.enabled != standing)
            {
                _twinTurnLean.enabled = standing;
            }
        }

        /// <summary>As <c>AnimationOrchestrator.ApplyLocomotionVelocity</c> on the owner: the blend eases at 12/s on top of the world ramp.</summary>
        internal void EaseLocomotion(float dt)
        {
            float lerp = 1f - Mathf.Exp(-dt * OwnerLocomotionSmoothing);
            _easedGait = Vector2.Lerp(_easedGait, _viewer.Driver.LocalGait, lerp);
            _easedSpeed = Mathf.Lerp(_easedSpeed, _viewer.Driver.TargetMovement.magnitude, lerp);
        }

        /// <summary>
        /// As <c>AnimationOrchestrator.TickUpperBodyWeight</c>: a throw or a reach holds the twin's Upper Body layer up
        /// (Peaceful keeps it at zero), a floor bend or a held loop holds it down, and after a one-shot it fades over the reach
        /// fade (a throw hands back as gently as a reach); otherwise it follows the stance.
        /// </summary>
        private float UpperBodyWeight(bool combat, float dt)
        {
            float now = Time.time;
            bool fullBody = _viewer.Interactions.TwinFullBodyInteraction;
            bool oneshotUp = !fullBody && (now < _viewer.Throws.TwinLayerUntil || now < _viewer.Interactions.TwinUpperUntil);
            float oneshotEnd = Mathf.Max(_viewer.Throws.TwinLayerUntil, Mathf.Max(_viewer.Interactions.TwinUpperUntil, _viewer.Interactions.TwinFullBodyUntil));
            const float fadeOut = InteractionLayerFadeOutLerp;
            bool fading = !oneshotUp && !fullBody && now < oneshotEnd + (1f / fadeOut);
            float rate = oneshotUp || fullBody ? ThrowLayerWeightLerp : fading ? fadeOut : UpperBodyWeightLerp;
            float target = fullBody ? 0f : oneshotUp || combat ? 1f : 0f;
            return Mathf.MoveTowards(_twinUpperWeight, target, dt * rate);
        }

        /// <summary>The twin's <paramref name="stateHash"/> state's time on <paramref name="layer"/>, seconds, while it plays (or is being entered).</summary>
        internal bool TryGetStateTime(int layer, int stateHash, float length, out float time)
        {
            time = 0f;
            if (Animator == null || !Body.activeSelf || Animator.layerCount <= layer)
            {
                return false;
            }

            AnimatorStateInfo state = Animator.IsInTransition(layer)
                ? Animator.GetNextAnimatorStateInfo(layer)
                : Animator.GetCurrentAnimatorStateInfo(layer);
            if (state.shortNameHash != stateHash)
            {
                state = Animator.GetCurrentAnimatorStateInfo(layer);
            }

            if (state.shortNameHash != stateHash)
            {
                return false;
            }

            time = state.normalizedTime * length;
            return true;
        }

        /// <summary>A clip's length on the twin's controller, or <paramref name="fallback"/> seconds.</summary>
        internal float ClipLength(string clipName, float fallback)
        {
            foreach (AnimationClip clip in Animator.runtimeAnimatorController.animationClips)
            {
                if (clip.name == clipName)
                {
                    return clip.length;
                }
            }

            return fallback;
        }

        /// <summary>
        /// Starts the twin's Animator again from its default states. Its Hold Weapon state does not write defaults, so
        /// what an earlier stance left on the other arm would stay (the rifle's support arm crosses the chest in Melee).
        /// </summary>
        internal void Reset()
        {
            Animator.Rebind();
            Animator.Update(0f);
            _twinMode = HumanoidCombatMode.Peaceful;
            _twinPistolStance = false;
            _twinPistol = 0f;
            _twinUpperWeight = 0f;
            _viewer.Throws.ResetTwin();
            _viewer.Interactions.ResetTwin();
            _viewer.Guns.ResetTwin();
            _viewer.Hits.ResetTwin();
        }
    }
}
