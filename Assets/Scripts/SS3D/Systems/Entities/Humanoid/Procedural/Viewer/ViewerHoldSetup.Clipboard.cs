using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// Copy and paste in the Item holds mode: COPY (Ctrl+C) takes what the open tab edits (the open hold of this item, or that
    /// hold's hand pose), PASTE (Ctrl+V) puts it on the item now in the view (or the style's pose): a hold set up once goes
    /// onto every item that sits the same way. A grip pastes into the same kind of hold it was copied from, as the numbers it
    /// holds (the item's own units, so an item of another scale takes the same numbers, not the same millimetres). An item's
    /// carry pose (its arm, wrist and fingers, absolute) pastes onto another item's carry pose, and so does a preset; the
    /// fingers and wrist turn of the other holds paste among themselves, and never into the preset (a hold style's pose, whose
    /// fingers they would change for every item). Each paste is an undo step.
    /// </summary>
    public sealed partial class ViewerHoldSetup
    {
        private ViewerHoldClip _clip;

        /// <summary>What is on the clipboard ("CROWBAR · CARRY GRIP"), or null when nothing was copied.</summary>
        public string ClipLabel => _clip?.Label;

        /// <summary>The open tab has something to copy.</summary>
        public bool CanCopy => _active && _edit != null && (_tab == ViewerHoldTab.Grip || (PoseShared ? PoseEditable : HasOwnPose));

        /// <summary>The clipboard can be pasted on what the open tab edits now.</summary>
        public bool CanPaste => _clip != null && PasteBlock == null;

        /// <summary>Why the clipboard cannot be pasted here (the panel says so), or null when it can.</summary>
        public string PasteBlock
        {
            get
            {
                if (_clip == null)
                {
                    return "NOTHING COPIED YET";
                }

                if (!_active || _edit == null)
                {
                    return "NO ITEM";
                }

                if (DualWield && (!_edit.DualCustom || _tab == ViewerHoldTab.Grip))
                {
                    // A pasted grip or hand pose carries arm turns, which are those of one gun held out (see TwoGunsBlock); two guns with a
                    // pose for each hand have arm turns of their own, laid with the arms spread.
                    return "TWO GUNS ARE A PREVIEW OF THE ONE-HANDED HOLD: SHOW ONE HAND TO PASTE";
                }

                if (_clip.Tab != _tab)
                {
                    return _clip.Tab == ViewerHoldTab.Pose ? "A HAND POSE WAS COPIED: OPEN THE HAND POSE TAB TO PASTE IT" : "A GRIP WAS COPIED: OPEN THE ITEM GRIP TAB TO PASTE IT";
                }

                if (_tab == ViewerHoldTab.Pose)
                {
                    if (PoseShared)
                    {
                        if (_clip.Fingers)
                        {
                            return "AN ITEM'S POSE WAS COPIED: THE PRESET IS THE HOLD STYLE'S, SHARED BY EVERY ITEM. PASTE IT ON THE ITEM'S OWN POSE";
                        }

                        return PoseEditable ? null : "THIS HOLD HAS NO ARM POSE TO PASTE ON";
                    }

                    if (EditsCarryItem)
                    {
                        if (_clip.Fingers && _clip.Situation != HeldItemSituation.Carry)
                        {
                            return "FINGERS FROM ANOTHER HOLD WERE COPIED: ITS WRIST IS A TURN, THE CARRY ARM IS NOT. COPY A CARRY POSE OR A PRESET";
                        }

                        return PoseEditable ? null : "THIS HOLD HAS NO ARM POSE TO LAY THE ITEM'S OVER";
                    }

                    if (_clip.Fingers && _clip.Situation == HeldItemSituation.Carry)
                    {
                        return "A CARRY POSE WAS COPIED: ITS ARM IS NOT A TURN. PASTE IT ON THE CARRY HOLD";
                    }

                    return null;
                }

                if (_clip.Context != Context)
                {
                    return $"A {ViewerHoldClip.ContextName(_clip.Context)} WAS COPIED: SWITCH TO IT TO PASTE";
                }

                return Context == ViewerHoldContext.Combat && _edit.CombatPose == null ? "WAITING FOR THE COMBAT STANCE TO TAKE THE ITEM" : null;
            }
        }

        private static bool IsFingerBone(string bone)
        {
            foreach (HandPart part in ViewerHandPose.Parts)
            {
                if (part.IsFinger && part.Bone == bone)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The bone is one a carry pose can set: the arm, the wrist or a finger joint (not the preset's grip point or anything else in its pose).</summary>
        private static bool IsCarryBone(string bone)
        {
            foreach (HandPart part in ViewerHandPose.Parts)
            {
                if (!part.IsGrip && part.Bone == bone)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Ctrl+C: copies what the open tab edits.</summary>
        public void Copy()
        {
            if (!CanCopy)
            {
                Say(_active && _edit != null ? "This hold has no hand pose to copy." : "No item to copy.", ViewerStatusKind.Info);
                return;
            }

            if (_tab == ViewerHoldTab.Pose && Situation is { } situation)
            {
                _clip = ViewerHoldClip.OfFingers(EditedPose().Clone(), situation, _edit.Name);
            }
            else if (_tab == ViewerHoldTab.Pose)
            {
                string style = HoldAnimation.StateName(_style) ?? _style.ToString();
                _clip = ViewerHoldClip.OfPose(_handPose.Snapshot(_style), style);
            }
            else
            {
                _clip = ViewerHoldClip.OfGrip(_edit.Capture(), Context, _edit.Name);
            }

            Say($"Copied {_clip.Label}.", ViewerStatusKind.Info);
        }

        /// <summary>Ctrl+V: puts the clipboard on the item (or hold style) in the view, as an undo step.</summary>
        public void Paste()
        {
            string block = PasteBlock;
            if (block != null)
            {
                Say($"Not pasted: {block.ToLowerInvariant()}.", ViewerStatusKind.Info);
                return;
            }

            ViewerHoldClip clip = _clip;
            if (clip.Tab == ViewerHoldTab.Pose && Situation is { } situation)
            {
                // A preset gives its finger bones to another hold (its arm is the style's) and its arm, wrist and fingers to an item's carry
                // pose; another hold's pose gives the fingers and the wrist turn, and a carry pose its own bones.
                bool secondary = EditsOtherHandPose;
                bool carry = situation == HeldItemSituation.Carry;
                Record("paste fingers", () =>
                {
                    HoldGuide.Pose fingers = new() { Bones = new string[0], Rotations = new Quaternion[0] };
                    for (int i = 0; i < clip.Pose.Bones.Length; i++)
                    {
                        if (clip.Fingers || (carry ? IsCarryBone(clip.Pose.Bones[i]) : IsFingerBone(clip.Pose.Bones[i])))
                        {
                            fingers.SetRotation(clip.Pose.Bones[i], clip.Pose.Rotations[i]);
                        }
                    }

                    _edit.SetHandPose(situation, secondary, fingers);
                    TouchSituation();
                });
            }
            else if (clip.Tab == ViewerHoldTab.Pose)
            {
                Record("paste pose", () => _handPose.Restore(_style, clip.Pose));
            }
            else
            {
                Record("paste grip", () =>
                {
                    if (_edit.Paste(clip.Context, clip.State))
                    {
                        if (clip.Context == ViewerHoldContext.Combat)
                        {
                            TouchCombat(_edit.CombatPose);
                        }

                        RefreshStyle();
                    }
                });
            }

            Say($"Pasted {clip.Label}.", ViewerStatusKind.Ok);
        }
    }
}
