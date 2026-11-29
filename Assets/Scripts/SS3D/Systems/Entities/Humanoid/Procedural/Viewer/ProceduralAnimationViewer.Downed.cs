using System;
using System.Collections;
using System.Collections.Generic;
using SS3D.Systems.Entities.Data;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// Downed in the viewer (Phase 4, decisions 29, 31, 37–39): Go down falls by the current gait, Stand up and Help up stand
    /// the body back up, WASD crawls at the game's crawl speed (no running), and a one-handed gun with an aim stops the crawl for
    /// the prone aim. The procedural body plays its own floor states and asks for the fall's travel and its pose blends' root
    /// shifts, which the driver applies to both bodies; while it falls, blends, rolls or gets up the driver stands still, as the
    /// game's controller is off then. The twin runs a copy of <c>Ragdoll.Downed</c>: the fall's cross-fade on Full Body Override
    /// with its root motion applied, the game's own bone blend (<see cref="RagdollPoseBlend"/>) into lying, the roll and the
    /// get-up, and control back at 80%. Its root keeps its own offset from the driver while the two differ.
    /// </summary>
    public sealed partial class ProceduralAnimationViewer
    {
        private const int FullBodyOverrideLayer = DownedAnimation.Layer;
        private const float TwinOffsetFadeRate = 0.5f;
        private const float TwinYawFadeRate = 90f;

        private enum TwinRagdollState
        {
            Walking,
            Ragdoll,
            BonesReset,
            StandingUp,
        }

        private bool _downed;
        private float _unsteadyUntil = float.NegativeInfinity;
        private string _downedCaptureStatus;
        private Coroutine _downedCapture;

        private ViewerRootMotionSink _twinSink;
        private RagdollPoseBlend _twinPoseBlend;
        private Transform _twinHips;
        private Transform _twinArmature;
        private TwinRagdollState _twinRagdoll;
        private bool _twinFalling;
        private bool _twinWasFalling;
        private bool _twinInDownedPose;
        private bool _twinDownedFaceUp;
        private bool _twinBlendIntoDowned;
        private bool _twinControllerOn = true;
        private bool _twinDriversOn = true;
        private string _twinDownedTarget = DownedAnimation.CrawlState;
        private int _twinFallHash;
        private int _twinFallFrame;
        private int _twinStandUpFrame;
        private GetUpAnimation.Clip _twinGetUp = GetUpAnimation.FaceUp;
        private Vector3 _twinRootOffset;
        private float _twinYawOffset;
        /// <summary>The Animator's Speed the last frame published (gait units): it picks the fall, as Ragdoll reads it.</summary>
        private float _publishedGaitSpeed;

        /// <summary>The body is Downed (the game's presentation): it falls, lies and crawls until it stands up.</summary>
        public bool IsDowned => _downed;

        /// <summary>Time the twin's fall ended (the game freezing it for the blend into lying), for the timing probes.</summary>
        public float TwinFallEndTime { get; private set; } = float.NegativeInfinity;

        /// <summary>Time the twin's get-up handed control back, for the timing probes.</summary>
        public float TwinControlBackTime { get; private set; } = float.NegativeInfinity;

        public bool CapturingDowned => _downedCapture != null;

        /// <summary>Health's movement multiplier: the crawl's while Downed (it replaces the injuries'), else the injuries' and a help-up's unsteadiness.</summary>
        private float MovementMultiplier => CurrentPresentation == ProceduralPresentation.Downed ? HealthConstants.DownedCrawlSpeedMultiplier
            : InjurySpeedMultiplier * (Time.time < _unsteadyUntil ? HealthConstants.UnsteadySpeedMultiplier : 1f);

        /// <summary>Downed with a one-handed gun and an aim: the body stops crawling and aims from the floor (decision 37).</summary>
        private bool ProneAiming => CurrentPresentation == ProceduralPresentation.Downed && _stance == ViewerStance.Pistol && _hasAim;

        /// <summary>Goes Downed: the fall for the current gait.</summary>
        public void GoDown()
        {
            if (!CapturingActions && !CapturingInjuries && !CapturingDowned && !_dead)
            {
                _downed = true;
            }
        }

        /// <summary>Stands up on its own (shock fell under the stand line): the get-up for the hips' facing.</summary>
        public void StandUp()
        {
            _downed = false;
        }

        /// <summary>Helped up (health.md §4): stands up the same way, then is unsteady (slower) for a few seconds.</summary>
        public void HelpUp()
        {
            if (!_downed)
            {
                return;
            }

            _downed = false;
            _unsteadyUntil = Time.time + HealthConstants.UnsteadySeconds;
        }

        private void ResetDowned()
        {
            _downed = false;
            _unsteadyUntil = float.NegativeInfinity;
            _twinRootOffset = Vector3.zero;
            _twinYawOffset = 0f;
            _twinRagdoll = TwinRagdollState.Walking;
            _twinFalling = false;
            _twinWasFalling = false;
            _twinInDownedPose = false;
            _twinDownedFaceUp = false;
            _twinBlendIntoDowned = false;
            _twinControllerOn = true;
            _twinDriversOn = true;
            if (_twinAnimator != null)
            {
                _twinAnimator.enabled = true;
                if (_twinAnimator.layerCount > FullBodyOverrideLayer)
                {
                    _twinAnimator.SetLayerWeight(FullBodyOverrideLayer, 0f);
                }
            }

            _twinSink?.Take();
            ResetRagdoll();
            _proceduralAnimator?.ResetFloor();
        }

        private void SetUpTwinFloor()
        {
            _twinSink = _twin.AddComponent<ViewerRootMotionSink>();
            _twinHips = FindDeep(_twin.transform, HumanoidBoneNames.Hips);
            _twinArmature = _twinHips != null ? _twinHips.parent : null;
            List<Transform> bones = new();
            if (_twinAnimator.isHuman)
            {
                for (int bone = 0; bone < (int)HumanBodyBones.LastBone; bone++)
                {
                    Transform found = _twinAnimator.GetBoneTransform((HumanBodyBones)bone);
                    if (found != null)
                    {
                        bones.Add(found);
                    }
                }
            }

            _twinPoseBlend = new RagdollPoseBlend(bones.ToArray());
            SetUpTwinRagdoll();
        }

        /// <summary>
        /// Before the driver moves: the procedural body's fall travel and pose-blend root shifts move the driver (both bodies);
        /// the twin keeps its own root by taking them back off its offset, and adds its own fall's root motion.
        /// </summary>
        private void ApplyFloorRootMotion()
        {
            Vector3 travel = _proceduralAnimator.TakeRootTravel();
            if (_proceduralAnimator.TakeRootShift(out Vector3 shift, out float turn))
            {
                _driver.Yaw += turn;
                _twinYawOffset -= turn;
            }

            Vector3 moved = travel + shift;
            moved.y = 0f;
            _driver.Position += moved;
            _twinRootOffset -= moved;

            Vector3 twinTravel = _twinSink != null ? _twinSink.Take() : Vector3.zero;
            if (_twinWasFalling)
            {
                twinTravel.y = 0f;
                _twinRootOffset += twinTravel;
            }

            // Both standing again: the twin eases back onto the driver.
            bool bothUp = _proceduralAnimator.FloorPhase == ProceduralFloorPhase.None && _twinRagdoll == TwinRagdollState.Walking
                && !_twinInDownedPose && !_twinFalling && CurrentPresentation == ProceduralPresentation.Standing;
            if (bothUp)
            {
                _twinRootOffset = Vector3.MoveTowards(_twinRootOffset, Vector3.zero, TwinOffsetFadeRate * Time.deltaTime);
                _twinYawOffset = Mathf.MoveTowards(_twinYawOffset, 0f, TwinYawFadeRate * Time.deltaTime);
            }
        }

        /// <summary>
        /// The twin's copy of <c>Ragdoll</c>'s timeline (Downed and the ragdoll), run before its Animator evaluates. False while its
        /// drivers are off.
        /// </summary>
        private bool TickTwinFloor()
        {
            ProceduralPresentation presentation = CurrentPresentation;
            if (_twinPresentation != presentation)
            {
                ProceduralPresentation previous = _twinPresentation;
                _twinPresentation = presentation;
                if (_twinRagdoll == TwinRagdollState.Ragdoll)
                {
                    // The pose both bodies get up from (decision 38), as the ragdoll leaves it this frame.
                    CopyRagdollToProcedural(1f);
                }

                TwinApplyPresentation(presentation, previous);
            }

            switch (_twinRagdoll)
            {
                case TwinRagdollState.Walking:
                    TwinTickDownedPose();
                    break;
                case TwinRagdollState.Ragdoll:
                    TwinRagdollBehavior();
                    break;
                case TwinRagdollState.BonesReset:
                    if (_twinPoseBlend.Tick(Time.deltaTime, GetUpAnimation.BlendInSeconds))
                    {
                        if (_twinBlendIntoDowned)
                        {
                            TwinPlayDownedPose(_twinDownedTarget);
                        }
                        else
                        {
                            TwinStandUp();
                        }
                    }

                    break;
                case TwinRagdollState.StandingUp:
                    TwinStandingUp();
                    break;
            }

            _twinWasFalling = _twinFalling;
            return _twinDriversOn;
        }

        /// <summary>As <c>Ragdoll.ApplyPresentation</c> (the push only from standing, as <c>ServerSetPresentation</c> decides it).</summary>
        private void TwinApplyPresentation(ProceduralPresentation next, ProceduralPresentation previous)
        {
            if (IsRagdolled(next))
            {
                if (next == ProceduralPresentation.Dead)
                {
                    _twinDead = true;
                }

                TwinApplyCollapse(next == ProceduralPresentation.Collapsed && previous == ProceduralPresentation.Standing);
                return;
            }

            if (_twinDead)
            {
                return;
            }

            if (next == ProceduralPresentation.Downed)
            {
                TwinEnterDowned();
                return;
            }

            if ((_twinInDownedPose || _twinFalling) && _twinRagdoll == TwinRagdollState.Walking)
            {
                _twinInDownedPose = false;
                _twinFalling = false;
                TwinFreezePose();
                TwinBonesReset(false);
            }
            else if (_twinRagdoll != TwinRagdollState.Walking)
            {
                TwinBonesReset(false);
            }
            else
            {
                _twinControllerOn = true;
                _twinDriversOn = true;
                _twinAnimator.enabled = true;
                SetTwinPhysics(false);
            }
        }

        /// <summary>As <c>Ragdoll.EnterDowned</c>: fall from standing, blend a ragdoll straight into lying, or go back down mid get-up.</summary>
        private void TwinEnterDowned()
        {
            switch (_twinRagdoll)
            {
                case TwinRagdollState.Walking:
                    if (!_twinInDownedPose && !_twinFalling)
                    {
                        TwinStartFall();
                    }

                    return;
                case TwinRagdollState.Ragdoll:
                    // Critical or a knockdown already has the body on the floor.
                    TwinBonesReset(true);
                    return;
                default:
                    if (_twinRagdoll == TwinRagdollState.BonesReset && _twinBlendIntoDowned)
                    {
                        return;
                    }

                    // Mid get-up: back down from the current pose.
                    TwinFreezePose();
                    TwinBonesReset(true);
                    return;
            }
        }

        private void TwinStartFall()
        {
            DownedAnimation.Clip fall = DownedAnimation.FallFor(_twinAnimator.GetFloat(Animations.Humanoid.MovementSpeed));
            _twinFalling = true;
            _twinFallHash = Animator.StringToHash(fall.StateName);
            _twinFallFrame = Time.frameCount;
            _twinControllerOn = false;
            _twinSink.Take();
            _twinAnimator.SetLayerWeight(FullBodyOverrideLayer, 1f);
            _twinAnimator.CrossFadeInFixedTime(fall.StateName, 0.15f, FullBodyOverrideLayer, 0f);
        }

        private void TwinTickDownedPose()
        {
            if (_twinFalling)
            {
                AnimatorStateInfo state = _twinAnimator.GetCurrentAnimatorStateInfo(FullBodyOverrideLayer);
                if (Time.frameCount > _twinFallFrame + 1 && !_twinAnimator.IsInTransition(FullBodyOverrideLayer)
                    && (state.shortNameHash != _twinFallHash || state.normalizedTime >= 1f))
                {
                    _twinFalling = false;
                    TwinFallEndTime = Time.time;
                    TwinFreezePose();
                    TwinBonesReset(true);
                }

                return;
            }

            bool wantsToCrawl = (_twinControllerOn && _driver.HasMovementInput) || _twinAnimator.GetFloat(Animations.Humanoid.MovementSpeed) > 0.05f;
            if (_twinInDownedPose && _twinDownedFaceUp && wantsToCrawl)
            {
                TwinFreezePose();
                TwinBonesReset(true);
            }
        }

        /// <summary>As <c>Ragdoll.BonesReset</c>: the game's bone blend into the lying frame (turning the root) or the get-up's first frame.</summary>
        private void TwinBonesReset(bool intoDowned)
        {
            if (_twinDead)
            {
                return;
            }

            _twinRagdoll = TwinRagdollState.BonesReset;
            _twinBlendIntoDowned = intoDowned;
            SetTwinPhysics(false);
            bool facingDown = _twinHips.forward.y < 0f;
            _twinGetUp = GetUpAnimation.For(facingDown);
            string target = _twinGetUp.StateName;
            if (intoDowned)
            {
                bool rollToBelly = _twinInDownedPose && _twinDownedFaceUp;
                _twinDownedTarget = rollToBelly || facingDown ? DownedAnimation.CrawlState : DownedAnimation.FaceUpState;
                _twinInDownedPose = false;
                target = _twinDownedTarget;
            }

            Vector3 rootBefore = _twin.transform.position;
            float yawBefore = _twin.transform.eulerAngles.y;
            _twinPoseBlend.Begin(_twinAnimator, _twinArmature, _twinHips, _twin.transform, target, intoDowned ? FullBodyOverrideLayer : 0, intoDowned);
            Vector3 moved = _twin.transform.position - rootBefore;
            moved.y = 0f;
            _twinRootOffset += moved;
            _twinYawOffset += Mathf.DeltaAngle(yawBefore, _twin.transform.eulerAngles.y);
        }

        private void TwinPlayDownedPose(string stateName)
        {
            _twinBlendIntoDowned = false;
            _twinRagdoll = TwinRagdollState.Walking;
            _twinInDownedPose = true;
            _twinDownedFaceUp = stateName == DownedAnimation.FaceUpState;
            _twinAnimator.enabled = true;
            _twinAnimator.SetLayerWeight(FullBodyOverrideLayer, 1f);
            _twinAnimator.Play(stateName, FullBodyOverrideLayer, 0f);
            _twinControllerOn = true;
            _twinDriversOn = true;
        }

        private void TwinStandUp()
        {
            _twinRagdoll = TwinRagdollState.StandingUp;
            _twinAnimator.enabled = true;
            _twinAnimator.SetLayerWeight(FullBodyOverrideLayer, 0f);
            _twinAnimator.Play(_twinGetUp.StateName, 0, 0f);
            _twinStandUpFrame = Time.frameCount;
        }

        private void TwinStandingUp()
        {
            if (Time.frameCount == _twinStandUpFrame)
            {
                return;
            }

            AnimatorStateInfo state = _twinAnimator.GetCurrentAnimatorStateInfo(0);
            if (!state.IsName(_twinGetUp.StateName) || state.normalizedTime >= GetUpAnimation.BlendOutStart || _twinAnimator.IsInTransition(0))
            {
                _twinRagdoll = TwinRagdollState.Walking;
                _twinControllerOn = true;
                _twinDriversOn = true;
                TwinControlBackTime = Time.time;
            }
        }

        private void TwinFreezePose()
        {
            _twinControllerOn = false;
            _twinDriversOn = false;
            _twinAnimator.enabled = false;
        }

        private string TwinFloorStatus()
        {
            string where = _twinFalling ? "falling"
                : _twinRagdoll == TwinRagdollState.BonesReset ? (_twinBlendIntoDowned ? $"blending into {_twinDownedTarget}" : $"blending into {_twinGetUp.StateName}")
                : _twinRagdoll == TwinRagdollState.StandingUp ? _twinGetUp.StateName
                : _twinInDownedPose ? (_twinDownedFaceUp ? "lying face up" : "lying face down")
                : "standing";
            return where;
        }

        private void DrawDowned()
        {
            GUILayout.Label("Downed", SmallLabel());
            GUILayout.BeginHorizontal();
            GUI.enabled = !_downed && !_dead && !CapturingActions && !CapturingInjuries && !CapturingDowned;
            if (GUILayout.Button("Go down (N)"))
            {
                GoDown();
            }

            GUI.enabled = _downed;
            if (GUILayout.Button("Stand up (N)"))
            {
                StandUp();
            }

            if (GUILayout.Button("Help up"))
            {
                HelpUp();
            }

            GUI.enabled = true;
            GUILayout.EndHorizontal();
            if (_proceduralAnimator != null)
            {
                string phase = _proceduralAnimator.FloorPhase.ToString();
                string oneShot = _proceduralAnimator.FloorOneShotName != null ? $" {_proceduralAnimator.FloorOneShotName} {_proceduralAnimator.FloorClock:F2} s" : "";
                string facing = _proceduralAnimator.FloorPhase == ProceduralFloorPhase.Lying ? (_proceduralAnimator.FloorFaceUp ? " face up" : $" face down, crawl {_proceduralAnimator.CrawlWeight:F2}") : "";
                string unsteady = Time.time < _unsteadyUntil ? ", unsteady" : "";
                GUILayout.Label($"Procedural {phase}{oneShot}{facing}; twin {TwinFloorStatus()}{unsteady}{(ProneAiming ? ", aiming prone" : "")}", SmallLabel());
            }

            GUI.enabled = !CapturingActions && !CapturingInjuries && !CapturingDowned && !CheckingTiming && _actionLibrary != null;
            if (GUILayout.Button(CapturingDowned ? "Capturing..." : "Capture the falls, lying, crawl and get-ups from the twin"))
            {
                CaptureDownedFromTwin();
            }

            GUI.enabled = true;
            if (!string.IsNullOrEmpty(_downedCaptureStatus))
            {
                GUILayout.Label(_downedCaptureStatus, SmallLabel());
            }
        }

        /// <summary>Starts capturing the three falls (with their travel), the lying and crawl loops and both get-ups from the twin.</summary>
        public void CaptureDownedFromTwin()
        {
            if (_downedCapture != null || _actionCapture != null || _injuryCapture != null || _actionLibrary == null || _twin == null
                || _proceduralAnimator == null || _proceduralAnimator.Rig == null)
            {
                return;
            }

            _downedCapture = StartCoroutine(CaptureDowned());
        }

        /// <summary>
        /// Standing in Peaceful: each fall as a whole-body action on Full Body Override with its root path (the clip's root motion,
        /// stepped through), the belly-down still pose and the crawl at full crawl speed (the Crawl tree at Speed 0 and at the walk
        /// value) and the face-up pose as loops, and both get-ups on the Base Layer as the controller plays them (2.5×), leaving at
        /// 80% over the rest. Saves the action library.
        /// </summary>
        private IEnumerator CaptureDowned()
        {
            ViewerProgram program = _program;
            ViewerStance stance = _stance;
            ViewerAimMode aim = _aimMode;
            (float, float, float, float, float) injuries = (_legLeft, _legRight, _armLeft, _armRight, _shock);
            List<string> captured = new();
            try
            {
                DropUnreleasedThrow();
                _program = ViewerProgram.Manual;
                _aimMode = ViewerAimMode.Off;
                Stance = ViewerStance.Peaceful;
                _legLeft = _legRight = _armLeft = _armRight = _shock = 0f;
                _heldDirty = true;
                Restart();
                ResetTwin();
                _downedCaptureStatus = "The twin settles...";
                yield return new WaitForSeconds(0.5f);
                Transform hips = FindDeep(_twin.transform, HumanoidBoneNames.Hips);
                foreach (DownedAnimation.Clip fall in DownedAnimation.Falls)
                {
                    // Set before each capture: the viewer drives the twin's layers every frame in between.
                    PrepareTwinForFloorCapture(true, 0f);
                    float length = TwinClipLength(fall.ClipName, (fall.LastFrame - fall.FirstFrame) / 30f);
                    CaptureSpec spec = CaptureSpec.Floor(fall.StateName, fall.StateName, length, ActionBodyPart.WholeBody, FullBodyOverrideLayer, 0.15f, length, 0f);
                    HumanoidAction action = CaptureAction(spec, hips, MiddleFingerEnd, out int keys, out float worst, out _);
                    Vector3[] path = CaptureRootPath(fall.StateName, FullBodyOverrideLayer, length);
                    action.SetRootPath(path);
                    _actionLibrary.SetAction(action);
                    Vector3 end = path[path.Length - 1];
                    captured.Add($"{fall.StateName} {keys} keys (worst {worst * 100f:F1} cm), travels {end.magnitude:F2} m");
                    yield return null;
                }

                (string Name, string State, float Speed)[] loops =
                {
                    (ProceduralHumanoidAnimator.DownedStillActionName, DownedAnimation.CrawlState, 0f),
                    (ProceduralHumanoidAnimator.DownedCrawlActionName, DownedAnimation.CrawlState, ViewerLocomotionDriver.WalkGait),
                    (ProceduralHumanoidAnimator.DownedFaceUpActionName, DownedAnimation.FaceUpState, 0f),
                };
                foreach ((string loopName, string state, float speed) in loops)
                {
                    PrepareTwinForFloorCapture(true, speed);
                    float length = TwinStateLength(state, FullBodyOverrideLayer);
                    CaptureSpec spec = CaptureSpec.Floor(loopName, state, length, ActionBodyPart.Loop, FullBodyOverrideLayer, 0f, length, 0f);
                    HumanoidAction action = CaptureAction(spec, hips, MiddleFingerEnd, out int keys, out float worst, out _);
                    _actionLibrary.SetAction(action);
                    captured.Add($"{loopName} {length:F2} s, {keys} keys (worst {worst * 100f:F1} cm)");
                    yield return null;
                }

                foreach (GetUpAnimation.Clip getUp in GetUpAnimation.All)
                {
                    PrepareTwinForFloorCapture(false, 0f);
                    float length = getUp.DurationSeconds;
                    CaptureSpec spec = CaptureSpec.Floor(getUp.StateName, getUp.StateName, length, ActionBodyPart.WholeBody, 0, GetUpAnimation.BlendInSeconds,
                        GetUpAnimation.BlendOutStart * length, getUp.BlendOutSeconds);
                    HumanoidAction action = CaptureAction(spec, hips, MiddleFingerEnd, out int keys, out float worst, out _);
                    _actionLibrary.SetAction(action);
                    captured.Add($"{getUp.StateName} {length:F2} s, {keys} keys (worst {worst * 100f:F1} cm)");
                    yield return null;
                }

                ResetTwin();
                SaveActionLibrary();
                _proceduralAnimator.RefreshActions();
                _downedCaptureStatus = $"Captured and saved {string.Join("; ", captured)}.";
            }
            finally
            {
                _program = program;
                _aimMode = aim;
                (_legLeft, _legRight, _armLeft, _armRight, _shock) = injuries;
                Stance = stance;
                _heldDirty = true;
                _downedCapture = null;
            }
        }

        /// <summary>
        /// The twin's layers for a Downed capture: the Upper Body and Additive layers off, Full Body Override on (with IsCrawling
        /// held, as the game holds it while Downed: every Downed state leaves when it clears) or off for a get-up, and Speed.
        /// </summary>
        private void PrepareTwinForFloorCapture(bool fullBodyOverride, float speed)
        {
            _twinAnimator.SetLayerWeight(UpperBodyLayer, 0f);
            _twinAnimator.SetLayerWeight(AdditiveLayer, 0f);
            _twinAnimator.SetLayerWeight(FullBodyOverrideLayer, fullBodyOverride ? 1f : 0f);
            _twinAnimator.SetBool(Animations.Humanoid.IsCrawling, fullBodyOverride);
            _twinAnimator.SetFloat(Animations.Humanoid.MovementSpeed, speed);
        }

        /// <summary>
        /// A state's root travel, stepped through from its start at 60 per second: the root's distance from where it started, in
        /// its starting frame, at evenly spread moments from 0 to <paramref name="length"/> (what <c>Ragdoll.OnAnimatorMove</c> applies).
        /// </summary>
        private Vector3[] CaptureRootPath(string stateName, int layer, float length)
        {
            int steps = Mathf.Max(2, Mathf.CeilToInt(length * 60f));
            Vector3[] path = new Vector3[steps + 1];
            _twinAnimator.Play(Animator.StringToHash(stateName), layer, 0f);
            _twinAnimator.Update(0f);
            _twinSink.Take();
            Quaternion inverse = Quaternion.Inverse(_twin.transform.rotation);
            Vector3 total = Vector3.zero;
            for (int i = 1; i <= steps; i++)
            {
                _twinAnimator.Update(length / steps);
                total += _twinSink.Take();
                Vector3 local = inverse * total;
                path[i] = new Vector3(local.x, 0f, local.z);
            }

            return path;
        }

        /// <summary>A state's length as the twin plays it now (a blend tree's at its parameters), seconds.</summary>
        private float TwinStateLength(string stateName, int layer)
        {
            _twinAnimator.Play(Animator.StringToHash(stateName), layer, 0f);
            _twinAnimator.Update(0f);
            AnimatorStateInfo state = _twinAnimator.GetCurrentAnimatorStateInfo(layer);
            return state.length > 0.01f ? state.length / Mathf.Max(0.01f, Mathf.Abs(state.speed * state.speedMultiplier)) : 1f;
        }
    }
}
