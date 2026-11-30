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
    /// The Floor section (Phase 4): injuries now, Downed and the ragdoll later. Sliders set each leg's and arm's damage
    /// (as a share of the 75-brute disabled line) and the shock, and the viewer works out what the game would send from them,
    /// as <c>HumanoidBodyStateBridge</c> and health do: the limp side (a leg past 30%, the worse one), <c>InjuredLeg</c> (the
    /// worse leg, or the shock stumble when higher), each arm's injury, and how much slower the body moves (the worse leg's
    /// wound tier, and 0.85 more from shock 35). Both bodies get them; the twin's Additive layer takes the game's injury weight.
    /// The capture button takes the Injured stance (idle, stumble idle, walking and running each way), the injured wave and the
    /// hurting overlay from the twin.
    /// </summary>
    public sealed partial class ProceduralAnimationViewer
    {
        // HumanoidBodyStateBridge.LimpThreshold, and the leg wound tiers' movement (HealthConstants, OrganSimulation).
        private const float LimpThreshold = 0.3f;
        private const float WoundShare = HealthConstants.WoundThreshold / HealthConstants.DisabledThreshold;
        private const float SevereShare = HealthConstants.SevereThreshold / HealthConstants.DisabledThreshold;
        private const float OverlayKeyTolerance = 0.01f;

        private float _legLeft;
        private float _legRight;
        private float _armLeft;
        private float _armRight;
        private float _shock;
        private int _waveSequence;
        private string _injuryCaptureStatus;
        private Coroutine _injuryCapture;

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

        public bool CapturingInjuries => _injuryCapture != null;

        /// <summary>The injured wave on both bodies (the game's Emote trigger: it plays only while limping).</summary>
        public void Wave()
        {
            if (Limp == LimpSide.None || CapturingActions || CapturingInjuries)
            {
                return;
            }

            _waveSequence++;
            if (_twinAnimator != null && _twin.activeSelf)
            {
                _twinAnimator.ResetTrigger(Animations.Humanoid.Emote);
                _twinAnimator.SetTrigger(Animations.Humanoid.Emote);
            }
        }

        private static float LegSpeed(float damage)
        {
            return damage >= 1f ? HealthConstants.LimbDisabledMovementMultiplier
                : damage >= SevereShare ? HealthConstants.LimbSevereMovementMultiplier
                : damage >= WoundShare ? HealthConstants.LimbWoundMovementMultiplier
                : 1f;
        }

        private void DriveProceduralBody()
        {
            _proceduralAnimator.BodyState = new ProceduralBodyState
            {
                Presentation = CurrentPresentation,
                GaitSpeed = _publishedGaitSpeed,
                LimpSide = Limp,
                InjuredLeg = InjuredLeg,
                InjuredArmLeft = _armLeft,
                InjuredArmRight = _armRight,
                WaveSequence = _waveSequence,
                HasIntent = true,
                IntendedVelocity = _driver.IntendedVelocity,
            };
        }

        /// <summary>As <c>AnimationOrchestrator.ApplyInjuries</c>: the limp, the injuries and the Additive layer's injury weight.</summary>
        private void DriveTwinInjuries()
        {
            SetTwinInt(Animations.Humanoid.LimpSide, (int)Limp);
            SetTwinFloat(Animations.Humanoid.InjuredLeg, InjuredLeg);
            SetTwinFloat(Animations.Humanoid.InjuredArmLeft, _armLeft);
            SetTwinFloat(Animations.Humanoid.InjuredArmRight, _armRight);
        }

        /// <summary>The twin's Additive layer target without a stagger or flinch: the game's injury weight.</summary>
        private float TwinInjuryAdditive => ProceduralHumanoidAnimator.HurtingOverlayTarget(InjuredLeg, Mathf.Max(_armLeft, _armRight));

        private void DrawFloor()
        {
            DrawDowned();
            DrawRagdoll();
            GUILayout.Label("Injuries", SmallLabel());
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

            GUI.enabled = Limp != LimpSide.None && !CapturingActions && !CapturingInjuries;
            if (GUILayout.Button("Wave"))
            {
                Wave();
            }

            GUI.enabled = true;
            GUILayout.EndHorizontal();
            string limp = _proceduralAnimator != null ? $"{_proceduralAnimator.Limp:F2}" : "-";
            string overlay = _proceduralAnimator != null ? $"{_proceduralAnimator.HurtingOverlayWeight:F2}" : "-";
            GUILayout.Label($"Limp {Limp} (InjuredLeg {InjuredLeg:F2}, limp {limp}), speed x{InjurySpeedMultiplier:F2}, hurting overlay {overlay}", SmallLabel());

            GUI.enabled = !CapturingActions && !CapturingInjuries && !CheckingTiming && _actionLibrary != null && _poseLibrary != null;
            if (GUILayout.Button(CapturingInjuries ? "Capturing..." : "Capture the Injured stance, wave and hurting overlay from the twin"))
            {
                CaptureInjuriesFromTwin();
            }

            GUI.enabled = true;
            if (!string.IsNullOrEmpty(_injuryCaptureStatus))
            {
                GUILayout.Label(_injuryCaptureStatus, SmallLabel());
            }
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

        /// <summary>Starts capturing the Injured stance, the injured wave and the hurting overlay from the twin (about a minute).</summary>
        public void CaptureInjuriesFromTwin()
        {
            if (_injuryCapture != null || _actionCapture != null || _poseLibrary == null || _actionLibrary == null || _twin == null
                || _proceduralAnimator == null || _proceduralAnimator.Rig == null)
            {
                return;
            }

            _injuryCapture = StartCoroutine(CaptureInjuries());
        }

        /// <summary>
        /// Limping on the right leg in Peaceful (the twin's injured clips limp on the right, whichever side the game asks for):
        /// the twin's standing pose at InjuredLeg 0.4 (the injured idle), its whole body averaged over a walk and a run cycle in
        /// place in each direction, and the standing pose at 0.75 (the stumble idle), as the armed stances are captured. Then
        /// the injured wave as a whole-body action, and the hurting idle's offsets over the upper body as a loop: each moment of
        /// the Additive layer's state, with the layer at full weight against at none. Saves both libraries.
        /// </summary>
        private IEnumerator CaptureInjuries()
        {
            ViewerProgram program = _program;
            ViewerStance stance = _stance;
            ViewerAimMode aim = _aimMode;
            bool weaponInLeftHand = _weaponInLeftHand;
            (float, float, float, float, float) injuries = (_legLeft, _legRight, _armLeft, _armRight, _shock);
            List<string> captured = new();
            try
            {
                DropUnreleasedThrow();
                _program = ViewerProgram.Manual;
                _aimMode = ViewerAimMode.Off;
                _weaponInLeftHand = false;
                Stance = ViewerStance.Peaceful;
                _legLeft = _armLeft = _armRight = _shock = 0f;
                _legRight = 0.4f;
                _heldDirty = true;
                Restart();
                ResetTwin();
                _injuryCaptureStatus = "The twin settles into the injured idle...";
                yield return new WaitForSeconds(StanceSettleSeconds);
                Transform hips = FindDeep(_twin.transform, HumanoidBoneNames.Hips);
                ProceduralBodySettings body = _proceduralAnimator.BodySettings;
                // The injured idles move a lot (9 and 5 s clips): their whole cycle averaged, not one moment.
                List<HumanoidKeyPose> poses = new() { AverageTwinState(InjuredLocomotionState, body.InjuredPose, hips) };
                for (int i = 0; i < MoveDirections.Length * 2; i++)
                {
                    int d = i % MoveDirections.Length;
                    bool running = i >= MoveDirections.Length;
                    string movingName = body.InjuredPose + (running ? HumanoidKeyPoseLibrary.RunningSuffixes : HumanoidKeyPoseLibrary.MovingSuffixes)[d];
                    _twinGait = MoveDirections[d] * (running ? ViewerLocomotionDriver.RunGait : ViewerLocomotionDriver.WalkGait);
                    _injuryCaptureStatus = $"{movingName}: the twin {(running ? "runs" : "walks")} in place...";
                    yield return new WaitForSeconds(WalkSettleSeconds);
                    List<HumanoidKeyPose> samples = new();
                    float end = Time.time + WalkSampleSeconds;
                    while (Time.time < end)
                    {
                        samples.Add(HumanoidKeyPose.Capture(movingName, _twin.transform, hips));
                        yield return null;
                    }

                    poses.Add(HumanoidKeyPose.Average(movingName, samples));
                }

                _twinGait = Vector2.zero;
                _legRight = 0.75f;
                _injuryCaptureStatus = "The twin settles into the stumble idle...";
                yield return new WaitForSeconds(StanceSettleSeconds);
                poses.Add(AverageTwinState(InjuredLocomotionState, body.InjuredStumblePose, hips));
                foreach (HumanoidKeyPose pose in poses)
                {
                    _poseLibrary.SetPose(pose);
                }

                _proceduralAnimator.RefreshPoses();
                _poseNames = null;
                captured.Add($"the Injured stance ({poses.Count} poses)");

                // The wave, on the Base Layer with the Upper Body at zero, still limping (the controller plays it only then).
                _legRight = 0.8f;
                _injuryCaptureStatus = "Capturing the injured wave...";
                yield return null;
                CaptureSpec wave = CaptureSpec.Whole(ProceduralHumanoidAnimator.WaveActionName, TwinClipLength("Mix_InjuredWaveIdle", 152f / 30f),
                    0.05f, 0.85f, 0.1f);
                HumanoidAction waveAction = CaptureAction(wave, hips, MiddleFingerEnd, out int waveKeys, out float waveWorst, out _);
                _actionLibrary.SetAction(waveAction);
                captured.Add($"{wave.StateName} {waveKeys} keys (worst {waveWorst * 100f:F1} cm)");

                _legRight = 0f;
                ResetTwin();
                _injuryCaptureStatus = "Capturing the hurting overlay...";
                yield return new WaitForSeconds(StanceSettleSeconds);
                HumanoidAction overlay = CaptureHurtingOverlay(out int overlayKeys, out float overlayWorst);
                if (overlay != null)
                {
                    _actionLibrary.SetAction(overlay);
                    captured.Add($"the hurting overlay {overlayKeys} keys (worst {overlayWorst * 100f:F1} cm)");
                }

                ResetTwin();
                SaveKeyPoses();
                SaveActionLibrary();
                _proceduralAnimator.RefreshActions();
                _injuryCaptureStatus = $"Captured and saved {string.Join("; ", captured)}.";
            }
            finally
            {
                _twinGait = Vector2.zero;
                _program = program;
                _aimMode = aim;
                _weaponInLeftHand = weaponInLeftHand;
                (_legLeft, _legRight, _armLeft, _armRight, _shock) = injuries;
                Stance = stance;
                _heldDirty = true;
                _injuryCapture = null;
            }
        }

        private const string InjuredLocomotionState = "Injured Locomotion";

        /// <summary>
        /// The twin's whole body averaged over one cycle of a Base Layer state as its parameters stand (held still and stepped
        /// through by hand, so it takes a frame), named <paramref name="poseName"/>.
        /// </summary>
        private HumanoidKeyPose AverageTwinState(string stateName, string poseName, Transform hips, int count = 120)
        {
            int hash = Animator.StringToHash(stateName);
            List<HumanoidKeyPose> samples = new(count);
            for (int i = 0; i < count; i++)
            {
                _twinAnimator.Play(hash, 0, i / (float)count);
                _twinAnimator.Update(0f);
                samples.Add(HumanoidKeyPose.Capture(poseName, _twin.transform, hips));
            }

            return HumanoidKeyPose.Average(poseName, samples);
        }

        /// <summary>A clip's length on the twin's controller, or <paramref name="fallback"/> seconds.</summary>
        private float TwinClipLength(string clipName, float fallback)
        {
            foreach (AnimationClip clip in _twinAnimator.runtimeAnimatorController.animationClips)
            {
                if (clip.name == clipName)
                {
                    return clip.length;
                }
            }

            return fallback;
        }

        /// <summary>
        /// The Additive layer's hurting idle as offsets: at each moment of its state, every upper-body bone's local rotation with
        /// the layer at full weight against at none (the Base Layer held still), kept where both hands and both middle fingers stay
        /// within a centimetre of the offsets laid over the standing pose.
        /// </summary>
        private HumanoidAction CaptureHurtingOverlay(out int keyCount, out float worst)
        {
            keyCount = 0;
            worst = 0f;
            const int additiveLayer = 2;
            const string stateName = "Empty Additive";
            if (_twinAnimator.layerCount <= additiveLayer)
            {
                return null;
            }

            ProceduralRig rig = _proceduralAnimator.Rig;
            Transform[] upper = rig.UpperBodyBones();
            string[] names = Array.ConvertAll(upper, bone => bone.name);
            Transform[] twinBones = Array.ConvertAll(names, boneName => FindDeep(_twin.transform, boneName));
            float length = TwinClipLength("Mix_InjuredHurtingIdle", 181f / 30f);
            int hash = Animator.StringToHash(stateName);

            List<float> times = new();
            List<HumanoidKeyPose> samples = new();
            Quaternion[] withLayer = new Quaternion[names.Length];
            for (int i = 0; i / ActionSampleRate < length; i++)
            {
                float t = i / ActionSampleRate;
                _twinAnimator.Play(hash, additiveLayer, t / length);
                _twinAnimator.SetLayerWeight(additiveLayer, 1f);
                _twinAnimator.Update(0f);
                for (int b = 0; b < names.Length; b++)
                {
                    withLayer[b] = twinBones[b].localRotation;
                }

                _twinAnimator.SetLayerWeight(additiveLayer, 0f);
                _twinAnimator.Update(0f);
                Quaternion[] offsets = new Quaternion[names.Length];
                for (int b = 0; b < names.Length; b++)
                {
                    offsets[b] = Quaternion.Inverse(twinBones[b].localRotation) * withLayer[b];
                }

                times.Add(t);
                samples.Add(new HumanoidKeyPose(HumanoidKeyPoseLibrary.IdlePose, Vector3.zero, Quaternion.identity, names, offsets));
            }

            // Measured on the standing pose with the offsets laid over it.
            HumanoidKeyPose standing = _poseLibrary.TryGet(HumanoidKeyPoseLibrary.IdlePose, out HumanoidKeyPose idle) ? idle : null;
            Func<Vector3[]> points = () => new[]
            {
                rig.ToRootSpace(rig.ArmLeft.End.position), rig.ToRootSpace(rig.ArmRight.End.position),
                rig.ToRootSpace(MiddleFingerEnd(rig, true)), rig.ToRootSpace(MiddleFingerEnd(rig, false)),
            };
            Action<Quaternion[]> layOver = offsets =>
            {
                if (standing != null)
                {
                    rig.ApplyPose(standing);
                }

                for (int b = 0; b < upper.Length; b++)
                {
                    upper[b].localRotation *= offsets[b];
                }
            };
            Vector3[][] reference = new Vector3[samples.Count][];
            Quaternion[] scratch = new Quaternion[names.Length];
            for (int i = 0; i < samples.Count; i++)
            {
                for (int b = 0; b < names.Length; b++)
                {
                    scratch[b] = samples[i].GetLocalRotation(b);
                }

                layOver(scratch);
                reference[i] = points();
            }

            List<int> keys = ActionKeyPicker.Pick(samples.Count, Array.Empty<int>(), OverlayKeyTolerance, keyIndices =>
            {
                ActionCurve curve = new(Select(times, keyIndices), Select(samples, keyIndices), true);
                float[] misses = new float[samples.Count];
                for (int i = 0; i < samples.Count; i++)
                {
                    curve.Evaluate(times[i], scratch, out _, out _);
                    layOver(scratch);
                    Vector3[] at = points();
                    for (int p = 0; p < at.Length; p++)
                    {
                        misses[i] = Mathf.Max(misses[i], Vector3.Distance(at[p], reference[i][p]));
                    }
                }

                return misses;
            }, out worst);

            keyCount = keys.Count;
            return HumanoidAction.FromPoses(ProceduralHumanoidAnimator.HurtingOverlayName, length, ActionBodyPart.Loop, 0.125f, length, 0.125f,
                Array.Empty<ActionMark>(), Select(times, keys), Select(samples, keys));
        }
    }
}
