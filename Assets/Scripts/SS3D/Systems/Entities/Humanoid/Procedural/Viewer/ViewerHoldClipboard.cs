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
    internal sealed class ViewerHoldClipboard
    {
        private readonly ViewerHoldSetup _setup;

        private ViewerHoldClip _clip;
        private ViewerHoldState? _all;
        private string _allItem;

        internal ViewerHoldClipboard(ViewerHoldSetup setup)
        {
            _setup = setup;
        }

        /// <summary>What is on the clipboard ("CROWBAR · CARRY GRIP"), or null when nothing was copied.</summary>
        internal string ClipLabel => _clip?.Label;

        /// <summary>The item COPY ALL took, or null.</summary>
        internal string AllItem => _allItem;

        /// <summary>Ctrl+Shift+C: copies every hold of the item in the view: grips, hold style and hand poses, for every mode.</summary>
        internal void CopyAll()
        {
            ViewerHoldEdit edit = _setup.Edit;
            if (!_setup.Target.HasItem || edit == null)
            {
                _setup.Say("No item to copy.", ViewerStatusKind.Info);
                return;
            }

            _all = edit.Capture();
            _allItem = edit.Name;
            _setup.Say($"Copied all of {_allItem}.", ViewerStatusKind.Info);
        }

        /// <summary>Ctrl+Shift+V: the item in the view gets every hold of the copied one, as an undo step.</summary>
        internal void PasteAll()
        {
            ViewerHoldEdit edit = _setup.Edit;
            if (_all is not { } all || edit == null || !_setup.Target.HasItem || _setup.Tab == ViewerHoldTab.Objects)
            {
                _setup.Say("Not pasted: copy an item with COPY ALL, then open the item to paste it on.", ViewerStatusKind.Info);
                return;
            }

            _setup.Record("paste all", () =>
            {
                edit.PasteAll(all);
                if (edit.CombatPose != null)
                {
                    _setup.TouchCombat(edit.CombatPose);
                }

                _setup.RefreshStyle();
                _setup.WakeBody();
            });
            _setup.Say($"Pasted all of {_allItem} on {edit.Name}. SAVE keeps it.", ViewerStatusKind.Ok);
        }

        /// <summary>There is something to copy: with an item in hand, the arm as shown at least, for an action.</summary>
        internal bool CanCopy => _setup.Target.HasItem && _setup.Target.Tab != ViewerHoldTab.Objects;

        // The open tab has a part of its own to copy.
        private bool CopiesTab => _setup.Target.Tab == ViewerHoldTab.Grip
            || (_setup.Target.PoseShared ? _setup.Target.PoseEditable : _setup.Poses.HasOwnPose);

        /// <summary>The clipboard can be pasted on what the open tab edits now.</summary>
        internal bool CanPaste => _clip != null && PasteBlock == null;

        /// <summary>Why the clipboard cannot be pasted here (the panel says so), or null when it can.</summary>
        internal string PasteBlock
        {
            get
            {
                if (_clip == null)
                {
                    return "NOTHING COPIED YET";
                }

                if (_setup.Tab == ViewerHoldTab.Objects)
                {
                    return "THE OBJECTS TAB HAS NO CLIPBOARD";
                }

                ViewerHoldTarget target = _setup.Target;
                ViewerHoldEdit edit = _setup.Edit;
                if (!target.HasItem)
                {
                    return "NO ITEM";
                }

                if (target.DualWield && (!edit.DualCustom || target.Tab == ViewerHoldTab.Grip))
                {
                    // A pasted grip or hand pose carries arm turns, which are those of one gun held out (see TwoGunsBlock); two guns with a
                    // pose for each hand have arm turns of their own, laid with the arms spread.
                    return "TWO GUNS ARE A PREVIEW OF THE ONE-HANDED HOLD: SHOW ONE HAND TO PASTE";
                }

                if (_clip.Tab != target.Tab)
                {
                    return _clip.Tab == ViewerHoldTab.Pose ? "A HAND POSE WAS COPIED: OPEN THE HAND POSE TAB TO PASTE IT" : "A GRIP WAS COPIED: OPEN THE ITEM GRIP TAB TO PASTE IT";
                }

                if (target.Tab == ViewerHoldTab.Pose)
                {
                    return PoseBlock(target);
                }

                if (_clip.Context != target.Context)
                {
                    return $"A {ViewerHoldClip.ContextName(_clip.Context)} WAS COPIED: SWITCH TO IT TO PASTE";
                }

                return target.Context == ViewerHoldContext.Combat && edit.CombatPose == null ? "WAITING FOR THE COMBAT STANCE TO TAKE THE ITEM" : null;
            }
        }

        private string PoseBlock(ViewerHoldTarget target)
        {
            if (target.PoseShared)
            {
                if (_clip.Fingers)
                {
                    return "AN ITEM'S POSE WAS COPIED: THE PRESET IS THE HOLD STYLE'S, SHARED BY EVERY ITEM. PASTE IT ON THE ITEM'S OWN POSE";
                }

                return target.PoseEditable ? null : "THIS HOLD HAS NO ARM POSE TO PASTE ON";
            }

            if (target.EditsCarryItem)
            {
                if (_clip.Fingers && _clip.Situation != HeldItemSituation.Carry)
                {
                    return "FINGERS FROM ANOTHER HOLD WERE COPIED: ITS WRIST IS A TURN, THE CARRY ARM IS NOT. COPY A CARRY POSE OR A PRESET";
                }

                return target.PoseEditable ? null : "THIS HOLD HAS NO ARM POSE TO LAY THE ITEM'S OVER";
            }

            if (_clip.Fingers && _clip.Situation == HeldItemSituation.Carry)
            {
                return "A CARRY POSE WAS COPIED: ITS ARM IS NOT A TURN. PASTE IT ON THE CARRY HOLD";
            }

            return null;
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

        /// <summary>
        /// Ctrl+C: copies what the open tab edits, and the arm as it is shown for an action's PASTE and PASTE HAND.
        /// </summary>
        internal void Copy()
        {
            ViewerHoldTarget target = _setup.Target;
            if (!CanCopy)
            {
                _setup.Say("No item to copy.", ViewerStatusKind.Info);
                return;
            }

            _setup.Actions.Editor.Tools.CopyShownArm(_setup.EditLeft);
            if (!CopiesTab)
            {
                _setup.Say("Copied the arm for an action's PASTE. This hold has no hand pose of its own to copy here.", ViewerStatusKind.Info);
                return;
            }

            ViewerHoldEdit edit = _setup.Edit;
            if (target.Tab == ViewerHoldTab.Pose && target.Situation is { } situation)
            {
                _clip = ViewerHoldClip.OfFingers(_setup.Poses.EditedPose().Clone(), situation, edit.Name);
            }
            else if (target.Tab == ViewerHoldTab.Pose)
            {
                HoldStyle held = _setup.Style;
                string style = HoldAnimation.StateName(held) ?? held.ToString();
                _clip = ViewerHoldClip.OfPose(_setup.HandPose.Snapshot(held), style);
            }
            else
            {
                _clip = ViewerHoldClip.OfGrip(edit.Capture(), target.Context, edit.Name);
            }

            _setup.Say($"Copied {_clip.Label}, and the arm for an action's PASTE.", ViewerStatusKind.Info);
        }

        /// <summary>Ctrl+V: puts the clipboard on the item (or hold style) in the view, as an undo step.</summary>
        internal void Paste()
        {
            string block = PasteBlock;
            if (block != null)
            {
                _setup.Say($"Not pasted: {block.ToLowerInvariant()}.", ViewerStatusKind.Info);
                return;
            }

            ViewerHoldTarget target = _setup.Target;
            ViewerHoldEdit edit = _setup.Edit;
            ViewerHoldClip clip = _clip;
            if (clip.Tab == ViewerHoldTab.Pose && target.Situation is { } situation)
            {
                // A preset gives its finger bones to another hold (its arm is the style's) and its arm, wrist and fingers to an item's carry
                // pose; another hold's pose gives the fingers and the wrist turn, and a carry pose its own bones.
                bool secondary = target.EditsOtherHandPose;
                bool carry = situation == HeldItemSituation.Carry;
                _setup.Record("paste fingers", () =>
                {
                    HoldGuide.Pose fingers = new() { Bones = new string[0], Rotations = new Quaternion[0] };
                    for (int i = 0; i < clip.Pose.Bones.Length; i++)
                    {
                        if (clip.Fingers || (carry ? IsCarryBone(clip.Pose.Bones[i]) : IsFingerBone(clip.Pose.Bones[i])))
                        {
                            fingers.SetRotation(clip.Pose.Bones[i], clip.Pose.Rotations[i]);
                        }
                    }

                    edit.SetHandPose(situation, secondary, fingers);
                    _setup.WakeBody();
                });
            }
            else if (clip.Tab == ViewerHoldTab.Pose)
            {
                HoldStyle style = _setup.Style;
                _setup.Record("paste pose", () => _setup.HandPose.Restore(style, clip.Pose));
            }
            else
            {
                _setup.Record("paste grip", () =>
                {
                    if (edit.Paste(clip.Context, clip.State))
                    {
                        if (clip.Context == ViewerHoldContext.Combat)
                        {
                            _setup.TouchCombat(edit.CombatPose);
                        }

                        _setup.RefreshStyle();
                    }
                });
            }

            _setup.Say($"Pasted {clip.Label}.", ViewerStatusKind.Ok);
        }
    }
}
