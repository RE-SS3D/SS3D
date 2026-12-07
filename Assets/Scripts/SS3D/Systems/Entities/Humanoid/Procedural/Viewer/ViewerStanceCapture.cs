using System.Collections;
using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// Captures the armed combat stances and every item's grip from the Animator twin, so the procedural body holds a
    /// weapon as the game's clips do. For armed melee, the rifle and the pistol: the twin's standing pose holding the
    /// stance's item (its base clip's legs and hips under the upper-body clip's arms, as the Animator blends them), and
    /// its whole body averaged over a walk and a run cycle in place in each direction of travel (the
    /// <see cref="HumanoidKeyPoseLibrary.MovingSuffixes"/> and <see cref="HumanoidKeyPoseLibrary.RunningSuffixes"/> poses). Then each viewer item of that kind is held in turn and
    /// its grip captured. Run from the debug panel or the viewer's Inspector; the key poses and grips are saved at the end.
    /// Right-handed only: the poses and grips are the right hand's.
    /// </summary>
    public sealed class ViewerStanceCapture
    {
        internal const float StanceSettleSeconds = 2.5f;
        internal const float WalkSettleSeconds = 1.2f;
        internal const float WalkSampleSeconds = 2f;
        private const float GripSettleSeconds = 2.3f;

        /// <summary>Local gait direction per <see cref="MoveDirection"/>, clockwise from forward.</summary>
        internal static readonly Vector2[] MoveDirections =
        {
            Vector2.up, new Vector2(1f, 1f).normalized, Vector2.right, new Vector2(1f, -1f).normalized,
            Vector2.down, new Vector2(-1f, -1f).normalized, Vector2.left, new Vector2(-1f, 1f).normalized,
        };

        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerStanceCapture(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        private Coroutine _stanceCapture;
        private string _stanceCaptureStatus;

        /// <summary>A stance capture is running (the viewer's program, stance, item and aim are borrowed until it ends).</summary>
        public bool IsCapturing => _stanceCapture != null;

        /// <summary>What the stance capture is doing, or what it last did.</summary>
        public string Status => _stanceCaptureStatus;

        /// <summary>Starts capturing the armed stances and grips from the twin (about three and a half minutes of game time).</summary>
        public void CaptureStancesFromTwin()
        {
            if (_stanceCapture != null || _viewer.PoseLibrary == null || _viewer.Twin.Body == null || _viewer.ProceduralAnimator == null)
            {
                return;
            }

            _stanceCapture = _viewer.StartCoroutine(CaptureStances());
        }

        private IEnumerator CaptureStances()
        {
            ViewerProgram program = _viewer.Program;
            ViewerStance stance = _viewer.Stance;
            ViewerAimMode aim = _viewer.AimMode;
            GameObject weapon = _viewer.Loadout.ChosenItem;
            bool weaponInLeftHand = _viewer.Loadout.WeaponInLeftHand;
            bool offHandBusy = _viewer.Loadout.OffHandBusy;
            ProceduralBodySettings body = _viewer.ProceduralAnimator.BodySettings;
            (ViewerStance Stance, string Pose)[] stances =
            {
                (ViewerStance.Melee, body.MeleeWeaponPose),
                (ViewerStance.Rifle, body.RiflePose),
                (ViewerStance.Pistol, body.PistolPose),
            };
            List<string> captured = new();
            int grips = 0;
            try
            {
                _viewer.Program = ViewerProgram.Manual;
                _viewer.AimMode = ViewerAimMode.Off;
                _viewer.Loadout.WeaponInLeftHand = false;
                _viewer.Loadout.OffHandBusy = false;
                foreach ((ViewerStance capturedStance, string poseName) in stances)
                {
                    _viewer.Stance = capturedStance;
                    _viewer.Loadout.ChosenItem = null;
                    _viewer.Loadout.MarkDirty();
                    _viewer.Restart();
                    _viewer.Twin.Reset();
                    _stanceCaptureStatus = $"{poseName}: the twin settles into the stance...";
                    yield return new WaitForSeconds(StanceSettleSeconds);
                    Transform hips = ViewerScene.FindDeep(_viewer.Twin.Body.transform, HumanoidBoneNames.Hips);
                    if (_viewer.Loadout.Weapon == null || hips == null)
                    {
                        _stanceCaptureStatus = $"{poseName}: no item for {capturedStance} on the viewer; skipped.";
                        continue;
                    }

                    List<HumanoidKeyPose> poses = new() { HumanoidKeyPose.Capture(poseName, _viewer.Twin.Body.transform, hips) };
                    for (int i = 0; i < MoveDirections.Length * 2; i++)
                    {
                        int d = i % MoveDirections.Length;
                        bool running = i >= MoveDirections.Length;
                        string movingName = poseName + (running ? HumanoidKeyPoseLibrary.RunningSuffixes : HumanoidKeyPoseLibrary.MovingSuffixes)[d];
                        _viewer.Twin.CaptureGait = MoveDirections[d] * (running ? ViewerLocomotionDriver.RunGait : ViewerLocomotionDriver.WalkGait);
                        _stanceCaptureStatus = $"{movingName}: the twin {(running ? "runs" : "walks")} in place...";
                        yield return new WaitForSeconds(WalkSettleSeconds);
                        List<HumanoidKeyPose> samples = new();
                        float end = Time.time + WalkSampleSeconds;
                        while (Time.time < end)
                        {
                            samples.Add(HumanoidKeyPose.Capture(movingName, _viewer.Twin.Body.transform, hips));
                            yield return null;
                        }

                        poses.Add(HumanoidKeyPose.Average(movingName, samples));
                    }

                    _viewer.Twin.CaptureGait = Vector2.zero;
                    foreach (HumanoidKeyPose pose in poses)
                    {
                        _viewer.PoseLibrary.SetPose(pose);
                    }

                    _viewer.ProceduralAnimator.RefreshPoses();
                    _viewer.Panel.ForgetPoseNames();
                    captured.Add(poseName);

                    // Every item of the stance's kind, held in turn while the twin stands in the stance.
                    ViewerItemKind kind = ViewerLoadout.KindFor(capturedStance);
                    bool firstItem = true;
                    foreach (GameObject item in _viewer.HeldItems)
                    {
                        if (item == null || ViewerHeldItem.KindOf(item) != kind)
                        {
                            continue;
                        }

                        _viewer.Loadout.ChosenItem = item;
                        _viewer.Loadout.MarkDirty();
                        _stanceCaptureStatus = $"{poseName}: capturing the grip of {item.name}...";
                        // The first waits for the twin to stand again after walking; the rest only for the new item.
                        yield return new WaitForSeconds(firstItem ? StanceSettleSeconds : GripSettleSeconds);
                        firstItem = false;
                        if (_viewer.ItemPositioning.CaptureFromTwin())
                        {
                            grips++;
                        }
                    }
                }

                _viewer.ClipCapture.SaveKeyPoses();
                _viewer.ItemPositioning.SaveAllHeldItemPoses();
                _stanceCaptureStatus = captured.Count > 0
                    ? $"Captured {string.Join(", ", captured)} (standing, walking and running each way) and {grips} grips; saved."
                    : "Nothing captured: the viewer has no melee weapon, rifle or pistol to hold.";
            }
            finally
            {
                _viewer.Twin.CaptureGait = Vector2.zero;
                _viewer.Program = program;
                _viewer.AimMode = aim;
                _viewer.Loadout.WeaponInLeftHand = weaponInLeftHand;
                _viewer.Loadout.OffHandBusy = offHandBusy;
                _viewer.Stance = stance;
                _viewer.Loadout.ChosenItem = weapon;
                _viewer.Loadout.MarkDirty();
                _stanceCapture = null;
            }
        }

        internal void DrawSection()
        {
            GUI.enabled = !IsCapturing;
            if (GUILayout.Button(IsCapturing ? "Capturing the stances and grips from the twin..." : "Capture the armed stances and grips from the twin"))
            {
                CaptureStancesFromTwin();
            }

            GUI.enabled = true;
            if (!string.IsNullOrEmpty(_stanceCaptureStatus))
            {
                GUILayout.Label(_stanceCaptureStatus, ViewerGui.SmallLabel());
            }
        }
    }
}
