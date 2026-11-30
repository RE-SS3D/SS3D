using System;
using System.Collections;
using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// Captures the Injured stance (idle, stumble idle, walking and running each way), the injured wave and the hurting
    /// overlay from the twin into the key pose and action libraries.
    /// </summary>
    public sealed class ViewerInjuryCapture
    {
        private const float OverlayKeyTolerance = 0.01f;

        private const string InjuredLocomotionState = "Injured Locomotion";

        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerInjuryCapture(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        private string _injuryCaptureStatus;
        private Coroutine _injuryCapture;

        public bool IsCapturing => _injuryCapture != null;

        /// <summary>Starts capturing the Injured stance, the injured wave and the hurting overlay from the twin (about a minute).</summary>
        public void CaptureInjuriesFromTwin()
        {
            if (_injuryCapture != null || _viewer.ActionCapture.IsCapturing || _viewer.PoseLibrary == null || _viewer.ActionLibrary == null || _viewer.Twin.Body == null
                || _viewer.ProceduralAnimator == null || _viewer.ProceduralAnimator.Rig == null)
            {
                return;
            }

            _injuryCapture = _viewer.StartCoroutine(CaptureInjuries());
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
            ViewerProgram program = _viewer.Program;
            ViewerStance stance = _viewer.Stance;
            ViewerAimMode aim = _viewer.AimMode;
            bool weaponInLeftHand = _viewer.Loadout.WeaponInLeftHand;
            (float, float, float, float, float) injuries = _viewer.Injuries.Levels;
            List<string> captured = new();
            try
            {
                _viewer.Throws.DropUnreleasedThrow();
                _viewer.Program = ViewerProgram.Manual;
                _viewer.AimMode = ViewerAimMode.Off;
                _viewer.Loadout.WeaponInLeftHand = false;
                _viewer.Stance = ViewerStance.Peaceful;
                _viewer.Injuries.Levels = (0f, 0.4f, 0f, 0f, 0f);
                _viewer.Loadout.MarkDirty();
                _viewer.Restart();
                _viewer.Twin.Reset();
                _injuryCaptureStatus = "The twin settles into the injured idle...";
                yield return new WaitForSeconds(ViewerStanceCapture.StanceSettleSeconds);
                Transform hips = ViewerScene.FindDeep(_viewer.Twin.Body.transform, HumanoidBoneNames.Hips);
                ProceduralBodySettings body = _viewer.ProceduralAnimator.BodySettings;
                // The injured idles move a lot (9 and 5 s clips): their whole cycle averaged, not one moment.
                List<HumanoidKeyPose> poses = new() { AverageTwinState(InjuredLocomotionState, body.InjuredPose, hips) };
                for (int i = 0; i < ViewerStanceCapture.MoveDirections.Length * 2; i++)
                {
                    int d = i % ViewerStanceCapture.MoveDirections.Length;
                    bool running = i >= ViewerStanceCapture.MoveDirections.Length;
                    string movingName = body.InjuredPose + (running ? HumanoidKeyPoseLibrary.RunningSuffixes : HumanoidKeyPoseLibrary.MovingSuffixes)[d];
                    _viewer.Twin.CaptureGait = ViewerStanceCapture.MoveDirections[d] * (running ? ViewerLocomotionDriver.RunGait : ViewerLocomotionDriver.WalkGait);
                    _injuryCaptureStatus = $"{movingName}: the twin {(running ? "runs" : "walks")} in place...";
                    yield return new WaitForSeconds(ViewerStanceCapture.WalkSettleSeconds);
                    List<HumanoidKeyPose> samples = new();
                    float end = Time.time + ViewerStanceCapture.WalkSampleSeconds;
                    while (Time.time < end)
                    {
                        samples.Add(HumanoidKeyPose.Capture(movingName, _viewer.Twin.Body.transform, hips));
                        yield return null;
                    }

                    poses.Add(HumanoidKeyPose.Average(movingName, samples));
                }

                _viewer.Twin.CaptureGait = Vector2.zero;
                _viewer.Injuries.LegRight = 0.75f;
                _injuryCaptureStatus = "The twin settles into the stumble idle...";
                yield return new WaitForSeconds(ViewerStanceCapture.StanceSettleSeconds);
                poses.Add(AverageTwinState(InjuredLocomotionState, body.InjuredStumblePose, hips));
                foreach (HumanoidKeyPose pose in poses)
                {
                    _viewer.PoseLibrary.SetPose(pose);
                }

                _viewer.ProceduralAnimator.RefreshPoses();
                _viewer.Panel.ForgetPoseNames();
                captured.Add($"the Injured stance ({poses.Count} poses)");

                // The wave, on the Base Layer with the Upper Body at zero, still limping (the controller plays it only then).
                _viewer.Injuries.LegRight = 0.8f;
                _injuryCaptureStatus = "Capturing the injured wave...";
                yield return null;
                ViewerCaptureSpec wave = ViewerCaptureSpec.Whole(LimpModel.WaveActionName, _viewer.Twin.ClipLength("Mix_InjuredWaveIdle", 152f / 30f),
                    0.05f, 0.85f, 0.1f);
                HumanoidAction waveAction = _viewer.ClipCapture.CaptureAction(wave, hips, ViewerClipCapture.MiddleFingerEnd, out int waveKeys, out float waveWorst, out _);
                _viewer.ActionLibrary.SetAction(waveAction);
                captured.Add($"{wave.StateName} {waveKeys} keys (worst {waveWorst * 100f:F1} cm)");

                _viewer.Injuries.LegRight = 0f;
                _viewer.Twin.Reset();
                _injuryCaptureStatus = "Capturing the hurting overlay...";
                yield return new WaitForSeconds(ViewerStanceCapture.StanceSettleSeconds);
                HumanoidAction overlay = CaptureHurtingOverlay(out int overlayKeys, out float overlayWorst);
                if (overlay != null)
                {
                    _viewer.ActionLibrary.SetAction(overlay);
                    captured.Add($"the hurting overlay {overlayKeys} keys (worst {overlayWorst * 100f:F1} cm)");
                }

                _viewer.Twin.Reset();
                _viewer.ClipCapture.SaveKeyPoses();
                _viewer.ClipCapture.SaveActionLibrary();
                _viewer.ProceduralAnimator.RefreshActions();
                _injuryCaptureStatus = $"Captured and saved {string.Join("; ", captured)}.";
            }
            finally
            {
                _viewer.Twin.CaptureGait = Vector2.zero;
                _viewer.Program = program;
                _viewer.AimMode = aim;
                _viewer.Loadout.WeaponInLeftHand = weaponInLeftHand;
                _viewer.Injuries.Levels = injuries;
                _viewer.Stance = stance;
                _viewer.Loadout.MarkDirty();
                _injuryCapture = null;
            }
        }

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
                _viewer.Twin.Animator.Play(hash, 0, i / (float)count);
                _viewer.Twin.Animator.Update(0f);
                samples.Add(HumanoidKeyPose.Capture(poseName, _viewer.Twin.Body.transform, hips));
            }

            return HumanoidKeyPose.Average(poseName, samples);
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
            if (_viewer.Twin.Animator.layerCount <= additiveLayer)
            {
                return null;
            }

            ProceduralRig rig = _viewer.ProceduralAnimator.Rig;
            Transform[] upper = rig.UpperBodyBones();
            string[] names = Array.ConvertAll(upper, bone => bone.name);
            Transform[] twinBones = Array.ConvertAll(names, boneName => ViewerScene.FindDeep(_viewer.Twin.Body.transform, boneName));
            float length = _viewer.Twin.ClipLength("Mix_InjuredHurtingIdle", 181f / 30f);
            int hash = Animator.StringToHash(stateName);

            List<float> times = new();
            List<HumanoidKeyPose> samples = new();
            Quaternion[] withLayer = new Quaternion[names.Length];
            for (int i = 0; i / ViewerClipCapture.ActionSampleRate < length; i++)
            {
                float t = i / ViewerClipCapture.ActionSampleRate;
                _viewer.Twin.Animator.Play(hash, additiveLayer, t / length);
                _viewer.Twin.Animator.SetLayerWeight(additiveLayer, 1f);
                _viewer.Twin.Animator.Update(0f);
                for (int b = 0; b < names.Length; b++)
                {
                    withLayer[b] = twinBones[b].localRotation;
                }

                _viewer.Twin.Animator.SetLayerWeight(additiveLayer, 0f);
                _viewer.Twin.Animator.Update(0f);
                Quaternion[] offsets = new Quaternion[names.Length];
                for (int b = 0; b < names.Length; b++)
                {
                    offsets[b] = Quaternion.Inverse(twinBones[b].localRotation) * withLayer[b];
                }

                times.Add(t);
                samples.Add(new HumanoidKeyPose(HumanoidKeyPoseLibrary.IdlePose, Vector3.zero, Quaternion.identity, names, offsets));
            }

            // Measured on the standing pose with the offsets laid over it.
            HumanoidKeyPose standing = _viewer.PoseLibrary.TryGet(HumanoidKeyPoseLibrary.IdlePose, out HumanoidKeyPose idle) ? idle : null;
            Func<Vector3[]> points = () => new[]
            {
                rig.ToRootSpace(rig.ArmLeft.End.position), rig.ToRootSpace(rig.ArmRight.End.position),
                rig.ToRootSpace(ViewerClipCapture.MiddleFingerEnd(rig, true)), rig.ToRootSpace(ViewerClipCapture.MiddleFingerEnd(rig, false)),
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
                ActionCurve curve = new(ViewerClipCapture.Select(times, keyIndices), ViewerClipCapture.Select(samples, keyIndices), true);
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
            return HumanoidAction.FromPoses(HurtingOverlay.ActionName, length, ActionBodyPart.Loop, 0.125f, length, 0.125f,
                Array.Empty<ActionMark>(), ViewerClipCapture.Select(times, keys), ViewerClipCapture.Select(samples, keys));
        }

        internal void DrawSection()
        {
            GUI.enabled = !_viewer.ActionCapture.IsCapturing && !IsCapturing && !_viewer.TimingCheck.IsRunning && _viewer.ActionLibrary != null && _viewer.PoseLibrary != null;
            if (GUILayout.Button(IsCapturing ? "Capturing..." : "Capture the Injured stance, wave and hurting overlay from the twin"))
            {
                CaptureInjuriesFromTwin();
            }

            GUI.enabled = true;
            if (!string.IsNullOrEmpty(_injuryCaptureStatus))
            {
                GUILayout.Label(_injuryCaptureStatus, ViewerGui.SmallLabel());
            }
        }
    }
}
