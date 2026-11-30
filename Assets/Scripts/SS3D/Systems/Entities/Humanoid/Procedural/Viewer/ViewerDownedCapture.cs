using System.Collections;
using System.Collections.Generic;
using SS3D.Systems.Entities.Data;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>Captures the falls, the lying and crawl loops and the get-ups from the twin into the action library.</summary>
    public sealed class ViewerDownedCapture
    {
        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerDownedCapture(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        private string _downedCaptureStatus;
        private Coroutine _downedCapture;

        public bool IsCapturing => _downedCapture != null;

        /// <summary>Starts capturing the three falls (with their travel), the lying and crawl loops and both get-ups from the twin.</summary>
        public void CaptureDownedFromTwin()
        {
            if (_downedCapture != null || _viewer.ActionCapture.IsCapturing || _viewer.InjuryCapture.IsCapturing || _viewer.ActionLibrary == null || _viewer.Twin.Body == null
                || _viewer.ProceduralAnimator == null || _viewer.ProceduralAnimator.Rig == null)
            {
                return;
            }

            _downedCapture = _viewer.StartCoroutine(CaptureDowned());
        }

        /// <summary>
        /// Standing in Peaceful: each fall as a whole-body action on Full Body Override with its root path (the clip's root motion,
        /// stepped through), the belly-down still pose and the crawl at full crawl speed (the Crawl tree at Speed 0 and at the walk
        /// value) and the face-up pose as loops, and both get-ups on the Base Layer as the controller plays them (2.5×), leaving at
        /// 80% over the rest. Saves the action library.
        /// </summary>
        private IEnumerator CaptureDowned()
        {
            ViewerProgram program = _viewer.Program;
            ViewerStance stance = _viewer.Stance;
            ViewerAimMode aim = _viewer.AimMode;
            (float, float, float, float, float) injuries = _viewer.Injuries.Levels;
            List<string> captured = new();
            try
            {
                _viewer.Throws.DropUnreleasedThrow();
                _viewer.Program = ViewerProgram.Manual;
                _viewer.AimMode = ViewerAimMode.Off;
                _viewer.Stance = ViewerStance.Peaceful;
                _viewer.Injuries.Levels = default;
                _viewer.Loadout.MarkDirty();
                _viewer.Restart();
                _viewer.Twin.Reset();
                _downedCaptureStatus = "The twin settles...";
                yield return new WaitForSeconds(0.5f);
                Transform hips = ViewerScene.FindDeep(_viewer.Twin.Body.transform, HumanoidBoneNames.Hips);
                foreach (DownedAnimation.Clip fall in DownedAnimation.Falls)
                {
                    // Set before each capture: the viewer drives the twin's layers every frame in between.
                    PrepareTwinForFloorCapture(true, 0f);
                    float length = _viewer.Twin.ClipLength(fall.ClipName, (fall.LastFrame - fall.FirstFrame) / 30f);
                    ViewerCaptureSpec spec = ViewerCaptureSpec.Floor(fall.StateName, fall.StateName, length, ActionBodyPart.WholeBody, ViewerTwinFloor.FullBodyOverrideLayer, 0.15f, length, 0f);
                    HumanoidAction action = _viewer.ClipCapture.CaptureAction(spec, hips, ViewerClipCapture.MiddleFingerEnd, out int keys, out float worst, out _);
                    Vector3[] path = CaptureRootPath(fall.StateName, ViewerTwinFloor.FullBodyOverrideLayer, length);
                    action.SetRootPath(path);
                    _viewer.ActionLibrary.SetAction(action);
                    Vector3 end = path[path.Length - 1];
                    captured.Add($"{fall.StateName} {keys} keys (worst {worst * 100f:F1} cm), travels {end.magnitude:F2} m");
                    yield return null;
                }

                (string Name, string State, float Speed)[] loops =
                {
                    (FloorTimeline.DownedStillActionName, DownedAnimation.CrawlState, 0f),
                    (FloorTimeline.DownedCrawlActionName, DownedAnimation.CrawlState, ViewerLocomotionDriver.WalkGait),
                    (FloorTimeline.DownedFaceUpActionName, DownedAnimation.FaceUpState, 0f),
                };
                foreach ((string loopName, string state, float speed) in loops)
                {
                    PrepareTwinForFloorCapture(true, speed);
                    float length = TwinStateLength(state, ViewerTwinFloor.FullBodyOverrideLayer);
                    ViewerCaptureSpec spec = ViewerCaptureSpec.Floor(loopName, state, length, ActionBodyPart.Loop, ViewerTwinFloor.FullBodyOverrideLayer, 0f, length, 0f);
                    HumanoidAction action = _viewer.ClipCapture.CaptureAction(spec, hips, ViewerClipCapture.MiddleFingerEnd, out int keys, out float worst, out _);
                    _viewer.ActionLibrary.SetAction(action);
                    captured.Add($"{loopName} {length:F2} s, {keys} keys (worst {worst * 100f:F1} cm)");
                    yield return null;
                }

                foreach (GetUpAnimation.Clip getUp in GetUpAnimation.All)
                {
                    PrepareTwinForFloorCapture(false, 0f);
                    float length = getUp.DurationSeconds;
                    ViewerCaptureSpec spec = ViewerCaptureSpec.Floor(getUp.StateName, getUp.StateName, length, ActionBodyPart.WholeBody, 0, GetUpAnimation.BlendInSeconds,
                        GetUpAnimation.BlendOutStart * length, getUp.BlendOutSeconds);
                    HumanoidAction action = _viewer.ClipCapture.CaptureAction(spec, hips, ViewerClipCapture.MiddleFingerEnd, out int keys, out float worst, out _);
                    _viewer.ActionLibrary.SetAction(action);
                    captured.Add($"{getUp.StateName} {length:F2} s, {keys} keys (worst {worst * 100f:F1} cm)");
                    yield return null;
                }

                _viewer.Twin.Reset();
                _viewer.ClipCapture.SaveActionLibrary();
                _viewer.ProceduralAnimator.RefreshActions();
                _downedCaptureStatus = $"Captured and saved {string.Join("; ", captured)}.";
            }
            finally
            {
                _viewer.Program = program;
                _viewer.AimMode = aim;
                _viewer.Injuries.Levels = injuries;
                _viewer.Stance = stance;
                _viewer.Loadout.MarkDirty();
                _downedCapture = null;
            }
        }

        /// <summary>
        /// The twin's layers for a Downed capture: the Upper Body and Additive layers off, Full Body Override on (with IsCrawling
        /// held, as the game holds it while Downed: every Downed state leaves when it clears) or off for a get-up, and Speed.
        /// </summary>
        private void PrepareTwinForFloorCapture(bool fullBodyOverride, float speed)
        {
            _viewer.Twin.Animator.SetLayerWeight(ViewerTwin.UpperBodyLayer, 0f);
            _viewer.Twin.Animator.SetLayerWeight(ViewerHits.AdditiveLayer, 0f);
            _viewer.Twin.Animator.SetLayerWeight(ViewerTwinFloor.FullBodyOverrideLayer, fullBodyOverride ? 1f : 0f);
            _viewer.Twin.Animator.SetBool(Animations.Humanoid.IsCrawling, fullBodyOverride);
            _viewer.Twin.Animator.SetFloat(Animations.Humanoid.MovementSpeed, speed);
        }

        /// <summary>
        /// A state's root travel, stepped through from its start at 60 per second: the root's distance from where it started, in
        /// its starting frame, at evenly spread moments from 0 to <paramref name="length"/> (what <c>Ragdoll.OnAnimatorMove</c> applies).
        /// </summary>
        private Vector3[] CaptureRootPath(string stateName, int layer, float length)
        {
            int steps = Mathf.Max(2, Mathf.CeilToInt(length * 60f));
            Vector3[] path = new Vector3[steps + 1];
            _viewer.Twin.Animator.Play(Animator.StringToHash(stateName), layer, 0f);
            _viewer.Twin.Animator.Update(0f);
            _viewer.TwinFloor.Sink.Take();
            Quaternion inverse = Quaternion.Inverse(_viewer.Twin.Body.transform.rotation);
            Vector3 total = Vector3.zero;
            for (int i = 1; i <= steps; i++)
            {
                _viewer.Twin.Animator.Update(length / steps);
                total += _viewer.TwinFloor.Sink.Take();
                Vector3 local = inverse * total;
                path[i] = new Vector3(local.x, 0f, local.z);
            }

            return path;
        }

        /// <summary>A state's length as the twin plays it now (a blend tree's at its parameters), seconds.</summary>
        private float TwinStateLength(string stateName, int layer)
        {
            _viewer.Twin.Animator.Play(Animator.StringToHash(stateName), layer, 0f);
            _viewer.Twin.Animator.Update(0f);
            AnimatorStateInfo state = _viewer.Twin.Animator.GetCurrentAnimatorStateInfo(layer);
            return state.length > 0.01f ? state.length / Mathf.Max(0.01f, Mathf.Abs(state.speed * state.speedMultiplier)) : 1f;
        }

        internal void DrawSection()
        {
            GUI.enabled = !_viewer.ActionCapture.IsCapturing && !_viewer.InjuryCapture.IsCapturing && !IsCapturing && !_viewer.TimingCheck.IsRunning && _viewer.ActionLibrary != null;
            if (GUILayout.Button(IsCapturing ? "Capturing..." : "Capture the falls, lying, crawl and get-ups from the twin"))
            {
                CaptureDownedFromTwin();
            }

            GUI.enabled = true;
            if (!string.IsNullOrEmpty(_downedCaptureStatus))
            {
                GUILayout.Label(_downedCaptureStatus, ViewerGui.SmallLabel());
            }
        }
    }
}
