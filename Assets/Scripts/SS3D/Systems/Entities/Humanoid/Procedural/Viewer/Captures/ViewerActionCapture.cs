using System;
using System.Collections;
using System.Collections.Generic;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// Captures the actions (swings, throws, interactions and the rifle reload) the procedural body plays from the twin's
    /// clips into the action library.
    /// </summary>
    public sealed class ViewerActionCapture
    {
        /// <summary>The controller's swing transitions: in from Any State over 0.1 s, out at 90% of the clip over 0.15 s.</summary>
        private const float SwingBlendInSeconds = 0.1f;
        private const float SwingExitTime = 0.9f;
        private const float SwingBlendOutSeconds = 0.15f;

        // The controller's reload transitions (HumanoidLocomotionBlendSetup.WireRangedReloadOneshot).
        private const float ReloadBlendInSeconds = 0.1f;
        private const float ReloadBlendOutSeconds = 0.15f;

        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerActionCapture(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        private Coroutine _actionCapture;
        private string _captureStatus;

        public bool IsCapturing => _actionCapture != null;

        /// <summary>Starts capturing the three swings from the twin (a few seconds).</summary>
        public void CaptureSwingsFromTwin()
        {
            CaptureFromTwin(ActionGroup.Swings);
        }

        /// <summary>Starts capturing both throws from the twin (a few seconds).</summary>
        public void CaptureThrowsFromTwin()
        {
            CaptureFromTwin(ActionGroup.Throws);
        }

        /// <summary>Starts capturing the eight interaction one-shots and the two held loops from the twin (several seconds).</summary>
        public void CaptureInteractionsFromTwin()
        {
            CaptureFromTwin(ActionGroup.Interactions);
        }

        /// <summary>Starts capturing the rifle reload from the twin (a few seconds).</summary>
        public void CaptureReloadFromTwin()
        {
            CaptureFromTwin(ActionGroup.Reload);
        }

        private void CaptureFromTwin(ActionGroup group)
        {
            if (_actionCapture != null || _viewer.ActionLibrary == null || _viewer.Twin.Body == null || _viewer.ProceduralAnimator == null || _viewer.ProceduralAnimator.Rig == null)
            {
                return;
            }

            _actionCapture = _viewer.StartCoroutine(CaptureActions(group));
        }

        /// <summary>
        /// Settles the twin in the group's stance (Melee with the baton for the swings, Peaceful empty-handed for the throws
        /// and interactions), then samples each of the group's clips on the twin 60 times a second (the clip's layer set to
        /// each moment in turn: the Upper Body at full weight, so every sample is the clip itself, not a blend, or the Base
        /// Layer with the Upper Body at zero for a whole-body clip), picks the keys that keep both hands and the item's tip
        /// (and for a whole-body clip both feet and the head) within <see cref="ViewerClipCapture.ActionKeyTolerance"/> of the clip along the
        /// curve the body plays, and saves them. A reach with a return segment is captured through it, across the
        /// controller's crossfade into it; a loop is captured over one cycle and wraps.
        /// </summary>
        private IEnumerator CaptureActions(ActionGroup group)
        {
            ViewerProgram program = _viewer.Program;
            ViewerStance stance = _viewer.Stance;
            ViewerAimMode aim = _viewer.AimMode;
            GameObject weapon = _viewer.Loadout.ChosenItem;
            bool weaponInLeftHand = _viewer.Loadout.WeaponInLeftHand;
            bool emptyHanded = _viewer.Loadout.EmptyHanded;
            List<string> captured = new();
            try
            {
                _viewer.Throws.DropUnreleasedThrow();
                _viewer.Program = ViewerProgram.Manual;
                _viewer.AimMode = ViewerAimMode.Off;
                _viewer.Loadout.WeaponInLeftHand = false;
                _viewer.Loadout.EmptyHanded = false;
                if (group == ActionGroup.Swings)
                {
                    _viewer.Stance = ViewerStance.Melee;
                    _viewer.Loadout.ChosenItem = _viewer.Loadout.PreferredMeleeItem();
                }
                else if (group == ActionGroup.Reload)
                {
                    _viewer.Stance = ViewerStance.Rifle;
                    _viewer.Loadout.ChosenItem = _viewer.Loadout.PreferredRifle();
                }
                else
                {
                    _viewer.Stance = ViewerStance.Peaceful;
                }

                _viewer.Loadout.MarkDirty();
                _viewer.Restart();
                _viewer.Twin.Reset();
                _captureStatus = group switch
                {
                    ActionGroup.Swings => "The twin settles into the melee stance...",
                    ActionGroup.Reload => "The twin settles into the rifle stance...",
                    _ => "The twin settles into the standing idle...",
                };
                List<string> contacts = new();
                yield return new WaitForSeconds(ViewerStanceCapture.StanceSettleSeconds);

                Transform hips = ViewerScene.FindDeep(_viewer.Twin.Body.transform, HumanoidBoneNames.Hips);
                Transform hand = ViewerScene.FindDeep(_viewer.Twin.Body.transform, HumanoidBoneNames.HandRight);
                if (hips == null || hand == null)
                {
                    _captureStatus = "The twin has no hips or right hand to capture with.";
                    yield break;
                }

                Func<ProceduralRig, Vector3> tip;
                if (group == ActionGroup.Reload)
                {
                    if (_viewer.Loadout.Weapon == null || _viewer.Loadout.TwinMuzzle == null)
                    {
                        _captureStatus = "No rifle on the viewer to capture the reload with.";
                        yield break;
                    }

                    // The rifle's muzzle; the left hand's middle finger is tracked too, since the magazine rides that hand.
                    Vector3 muzzleInHand = hand.InverseTransformPoint(_viewer.Loadout.TwinMuzzle.position);
                    tip = rig => rig.ArmRight.End.TransformPoint(muzzleInHand);
                }
                else if (group == ActionGroup.Swings)
                {
                    if (_viewer.Loadout.Weapon == null || _viewer.Loadout.TwinStrikePoint == null)
                    {
                        _captureStatus = "No melee weapon on the viewer to capture the swings with.";
                        yield break;
                    }

                    Vector3 tipInHand = hand.InverseTransformPoint(_viewer.Loadout.TwinStrikePoint.position);
                    tip = rig => rig.ArmRight.End.TransformPoint(tipInHand);
                }
                else
                {
                    // Empty-handed, the middle finger's last joint stands in for the item: it turns and curls with the hand.
                    tip = ViewerClipCapture.MiddleFingerEnd;
                }

                foreach (ViewerCaptureSpec spec in CaptureSpecs(group))
                {
                    _captureStatus = $"Capturing {spec.StateName}...";
                    HumanoidAction action = _viewer.ClipCapture.CaptureAction(spec, hips, tip, out int keys, out float worst, out Vector3 contactHand);
                    _viewer.ActionLibrary.SetAction(action);
                    captured.Add($"{spec.StateName} {keys} keys (worst {worst * 100f:F1} cm)");
                    if (spec.MarkName == HumanoidAction.ContactMark)
                    {
                        contacts.Add($"{spec.StateName} ({contactHand.x:+0.00;-0.00}, {contactHand.y:F2}, {contactHand.z:+0.00;-0.00})");
                    }

                    yield return null;
                }

                if (contacts.Count > 0)
                {
                    UnityEngine.Debug.Log("[ProceduralAnimationViewer] Right hand at contact (x right, y up, z ahead of the feet): " + string.Join("; ", contacts), _viewer);
                }

                _viewer.Twin.Reset();
                _viewer.ClipCapture.SaveActionLibrary();
                _viewer.ProceduralAnimator.RefreshActions();
                _captureStatus = $"Captured and saved: {string.Join("; ", captured)}.";
            }
            finally
            {
                _viewer.Program = program;
                _viewer.AimMode = aim;
                _viewer.Loadout.WeaponInLeftHand = weaponInLeftHand;
                _viewer.Loadout.EmptyHanded = emptyHanded;
                _viewer.Stance = stance;
                _viewer.Loadout.ChosenItem = weapon;
                _viewer.Loadout.MarkDirty();
                _actionCapture = null;
            }
        }

        /// <summary>The group's clips with their timing mark and the controller's blend times.</summary>
        private static IEnumerable<ViewerCaptureSpec> CaptureSpecs(ActionGroup group)
        {
            if (group == ActionGroup.Swings)
            {
                foreach (MeleeSwingAnimation.Swing swing in MeleeSwingAnimation.Variants)
                {
                    yield return ViewerCaptureSpec.Plain(swing.StateName, swing.LengthSeconds, HumanoidAction.StrikeMark, swing.StrikeSeconds,
                        SwingBlendInSeconds, SwingExitTime, SwingBlendOutSeconds);
                }

                yield break;
            }

            if (group == ActionGroup.Reload)
            {
                ActionMark[] marks = new ActionMark[ViewerGuns.ReloadMarks.Length];
                for (int i = 0; i < marks.Length; i++)
                {
                    marks[i] = new ActionMark(ViewerGuns.ReloadMarks[i].Name, ViewerGuns.ReloadMarks[i].Seconds);
                }

                yield return ViewerCaptureSpec.Plain(ActionPlayer.ReloadActionName, RifleReloadClipTiming.ClipSeconds, null, 0f,
                    ReloadBlendInSeconds, RifleReloadClipTiming.Normalized(RifleReloadClipTiming.ReadySeconds), ReloadBlendOutSeconds, marks);
                yield break;
            }

            if (group == ActionGroup.Throws)
            {
                for (int variant = 0; variant < ThrowAnimation.Variants.Length; variant++)
                {
                    // The arm comes back as the game hands a throw back in Peaceful: the Upper Body layer fades from PlaySeconds over the
                    // reach fade, ending as the arm reaches the side (develop's character controller port).
                    ThrowAnimation.Clip clip = ThrowAnimation.Variants[variant];
                    float handBack = Mathf.Min(ThrowAnimation.PlaySeconds(variant), clip.LengthSeconds);
                    yield return ViewerCaptureSpec.Plain(clip.StateName, clip.LengthSeconds, HumanoidAction.ReleaseMark, clip.ReleaseSeconds,
                        ThrowAnimation.EntrySeconds, handBack / clip.LengthSeconds, InteractionAnimation.LayerFadeOutSeconds);
                }

                yield break;
            }

            // The Upper Body reaches first, while the twin's Base Layer still stands in the idle; then the Base Layer's clips.
            foreach (ActionBodyPart part in new[] { ActionBodyPart.UpperBody, ActionBodyPart.WholeBody, ActionBodyPart.Loop })
            {
                foreach (InteractionAnimation.Clip clip in InteractionAnimation.All)
                {
                    ViewerCaptureSpec spec = ViewerCaptureSpec.Interaction(clip);
                    if (spec.Part == part)
                    {
                        yield return spec;
                    }
                }
            }
        }

        internal void DrawButtons()
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Capture the swings from the twin"))
            {
                CaptureSwingsFromTwin();
            }

            if (GUILayout.Button("Capture the throws from the twin"))
            {
                CaptureThrowsFromTwin();
            }

            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Capture the interactions from the twin"))
            {
                CaptureInteractionsFromTwin();
            }

            if (GUILayout.Button("Capture the reload from the twin"))
            {
                CaptureReloadFromTwin();
            }

            GUILayout.EndHorizontal();
        }

        internal void DrawStatus()
        {
            string status = IsCapturing && string.IsNullOrEmpty(_captureStatus) ? "Capturing..." : _captureStatus;
            if (!string.IsNullOrEmpty(status))
            {
                GUILayout.Label(status, ViewerGui.SmallLabel());
            }
        }

        /// <summary>The actions captured together, each with its own viewer button.</summary>
        private enum ActionGroup
        {
            Swings,
            Throws,
            Interactions,
            Reload,
        }
    }
}
