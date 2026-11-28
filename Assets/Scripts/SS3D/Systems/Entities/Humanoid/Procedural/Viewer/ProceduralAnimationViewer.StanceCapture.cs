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
    public sealed partial class ProceduralAnimationViewer
    {
        private const float StanceSettleSeconds = 2.5f;
        private const float WalkSettleSeconds = 1.2f;
        private const float WalkSampleSeconds = 2f;
        private const float GripSettleSeconds = 2.3f;

        /// <summary>Local gait direction per <see cref="MoveDirection"/>, clockwise from forward.</summary>
        private static readonly Vector2[] MoveDirections =
        {
            Vector2.up, new Vector2(1f, 1f).normalized, Vector2.right, new Vector2(1f, -1f).normalized,
            Vector2.down, new Vector2(-1f, -1f).normalized, Vector2.left, new Vector2(-1f, 1f).normalized,
        };

        private Coroutine _stanceCapture;
        private string _stanceCaptureStatus;
        private Vector2 _twinGait;

        /// <summary>A stance capture is running (the viewer's program, stance, item and aim are borrowed until it ends).</summary>
        public bool CapturingStances => _stanceCapture != null;

        /// <summary>What the stance capture is doing, or what it last did.</summary>
        public string StanceCaptureStatus => _stanceCaptureStatus;

        /// <summary>Starts capturing the armed stances and grips from the twin (about three and a half minutes of game time).</summary>
        public void CaptureStancesFromTwin()
        {
            if (_stanceCapture != null || _poseLibrary == null || _twin == null || _proceduralAnimator == null)
            {
                return;
            }

            _stanceCapture = StartCoroutine(CaptureStances());
        }

        private IEnumerator CaptureStances()
        {
            ViewerProgram program = _program;
            ViewerStance stance = _stance;
            ViewerAimMode aim = _aimMode;
            GameObject weapon = _weapon;
            bool weaponInLeftHand = _weaponInLeftHand;
            bool offHandBusy = _offHandBusy;
            ProceduralBodySettings body = _proceduralAnimator.BodySettings;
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
                _program = ViewerProgram.Manual;
                _aimMode = ViewerAimMode.Off;
                _weaponInLeftHand = false;
                _offHandBusy = false;
                foreach ((ViewerStance capturedStance, string poseName) in stances)
                {
                    Stance = capturedStance;
                    _weapon = null;
                    _heldDirty = true;
                    Restart();
                    ResetTwin();
                    _stanceCaptureStatus = $"{poseName}: the twin settles into the stance...";
                    yield return new WaitForSeconds(StanceSettleSeconds);
                    Transform hips = FindDeep(_twin.transform, HumanoidBoneNames.Hips);
                    if (Weapon == null || hips == null)
                    {
                        _stanceCaptureStatus = $"{poseName}: no item for {capturedStance} on the viewer; skipped.";
                        continue;
                    }

                    List<HumanoidKeyPose> poses = new() { HumanoidKeyPose.Capture(poseName, _twin.transform, hips) };
                    for (int i = 0; i < MoveDirections.Length * 2; i++)
                    {
                        int d = i % MoveDirections.Length;
                        bool running = i >= MoveDirections.Length;
                        string movingName = poseName + (running ? HumanoidKeyPoseLibrary.RunningSuffixes : HumanoidKeyPoseLibrary.MovingSuffixes)[d];
                        _twinGait = MoveDirections[d] * (running ? ViewerLocomotionDriver.RunGait : ViewerLocomotionDriver.WalkGait);
                        _stanceCaptureStatus = $"{movingName}: the twin {(running ? "runs" : "walks")} in place...";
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
                    foreach (HumanoidKeyPose pose in poses)
                    {
                        _poseLibrary.SetPose(pose);
                    }

                    _proceduralAnimator.RefreshPoses();
                    _poseNames = null;
                    captured.Add(poseName);

                    // Every item of the stance's kind, held in turn while the twin stands in the stance.
                    ViewerItemKind kind = KindFor(capturedStance);
                    bool firstItem = true;
                    foreach (GameObject item in _heldItems)
                    {
                        if (item == null || ViewerHeldItem.KindOf(item) != kind)
                        {
                            continue;
                        }

                        _weapon = item;
                        _heldDirty = true;
                        _stanceCaptureStatus = $"{poseName}: capturing the grip of {item.name}...";
                        // The first waits for the twin to stand again after walking; the rest only for the new item.
                        yield return new WaitForSeconds(firstItem ? StanceSettleSeconds : GripSettleSeconds);
                        firstItem = false;
                        if (CaptureFromTwin())
                        {
                            grips++;
                        }
                    }
                }

                SaveKeyPoses();
                SaveHeldItemPoses();
                _stanceCaptureStatus = captured.Count > 0
                    ? $"Captured {string.Join(", ", captured)} (standing, walking and running each way) and {grips} grips; saved."
                    : "Nothing captured: the viewer has no melee weapon, rifle or pistol to hold.";
            }
            finally
            {
                _twinGait = Vector2.zero;
                _program = program;
                _aimMode = aim;
                _weaponInLeftHand = weaponInLeftHand;
                _offHandBusy = offHandBusy;
                Stance = stance;
                _weapon = weapon;
                _heldDirty = true;
                _stanceCapture = null;
            }
        }

        /// <summary>
        /// Starts the twin's Animator again from its default states. Its Hold Weapon state does not write defaults, so
        /// what an earlier stance left on the other arm would stay (the rifle's support arm crosses the chest in Melee).
        /// </summary>
        private void ResetTwin()
        {
            _twinAnimator.Rebind();
            _twinAnimator.Update(0f);
            _twinMode = HumanoidCombatMode.Peaceful;
            _twinPistolStance = false;
            _twinPistol = 0f;
            _twinUpperWeight = 0f;
            _twinThrowLayerUntil = float.NegativeInfinity;
            _twinInteractUpperUntil = float.NegativeInfinity;
            _twinInteractFullBodyUntil = float.NegativeInfinity;
            ResetTwinGuns();
            ResetTwinHits();
        }

        private void SaveKeyPoses()
        {
#if UNITY_EDITOR
            if (_poseLibrary != null)
            {
                UnityEditor.EditorUtility.SetDirty(_poseLibrary);
                UnityEditor.AssetDatabase.SaveAssetIfDirty(_poseLibrary);
            }
#endif
        }
    }
}
