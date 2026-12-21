using SS3D.Interactions;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>The viewer's keys (see <see cref="ProceduralAnimationViewer"/>) and Manual movement.</summary>
    internal sealed class ViewerControls
    {
        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerControls(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        /// <summary>Tab: Manual strafes, facing the yaw the camera had then.</summary>
        internal bool ManualStrafe { get; private set; }

        internal float ManualStrafeYaw { get; private set; }

        internal void HandleKeys()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return;
            }

            if (_viewer.HoldSetup.Active)
            {
                HandleHoldKeys(keyboard);
                return;
            }

            Key[] programKeys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8 };
            for (int i = 0; i < programKeys.Length; i++)
            {
                if (keyboard[programKeys[i]].wasPressedThisFrame)
                {
                    _viewer.Program = (ViewerProgram)i;
                }
            }

            if (keyboard.hKey.wasPressedThisFrame)
            {
                _viewer.Panel.Toggle();
            }

            if (keyboard.cKey.wasPressedThisFrame)
            {
                _viewer.Stance = (ViewerStance)(((int)_viewer.Stance + 1) % 4);
            }

            if (keyboard.vKey.wasPressedThisFrame)
            {
                _viewer.AimMode = (ViewerAimMode)(((int)_viewer.AimMode + 1) % 5);
            }

            if (keyboard.qKey.wasPressedThisFrame)
            {
                _viewer.Swings.Swing();
            }

            if (keyboard.tKey.wasPressedThisFrame)
            {
                _viewer.Throws.Throw();
            }

            if (keyboard.eKey.wasPressedThisFrame)
            {
                _viewer.Interactions.InteractAs(InteractionClip.PickUp);
            }

            if (keyboard.xKey.wasPressedThisFrame)
            {
                _viewer.Guns.Fire();
            }

            if (keyboard.zKey.wasPressedThisFrame)
            {
                _viewer.Guns.Reload();
            }

            if (keyboard.jKey.wasPressedThisFrame)
            {
                _viewer.Hits.Flinch();
            }

            if (keyboard.kKey.wasPressedThisFrame)
            {
                _viewer.Hits.Stagger();
            }

            if (keyboard.bKey.wasPressedThisFrame)
            {
                _viewer.Ragdoll.KnockDown();
            }

            if (keyboard.nKey.wasPressedThisFrame)
            {
                if (_viewer.Downed.IsDowned)
                {
                    _viewer.Downed.StandUp();
                }
                else
                {
                    _viewer.Downed.GoDown();
                }
            }

            if (keyboard.tabKey.wasPressedThisFrame)
            {
                ManualStrafe = !ManualStrafe;
                ManualStrafeYaw = _viewer.View.Orbit != null ? _viewer.View.Orbit.Yaw : _viewer.Driver.Yaw;
            }

            if (keyboard.spaceKey.wasPressedThisFrame)
            {
                _viewer.Clock.TogglePause();
            }

            if (keyboard.periodKey.wasPressedThisFrame)
            {
                _viewer.Clock.StepFrame();
            }

            if (keyboard.leftBracketKey.wasPressedThisFrame)
            {
                _viewer.Clock.SetTimeScaleIndex(_viewer.Clock.TimeScaleIndex - 1);
            }

            if (keyboard.rightBracketKey.wasPressedThisFrame)
            {
                _viewer.Clock.SetTimeScaleIndex(_viewer.Clock.TimeScaleIndex + 1);
            }

            if (keyboard.gKey.wasPressedThisFrame && _viewer.ProceduralAnimator != null)
            {
                _viewer.ProceduralAnimator.DebugDraw = !_viewer.ProceduralAnimator.DebugDraw;
            }

            if (keyboard.fKey.wasPressedThisFrame)
            {
                _viewer.View.Focus = (_viewer.View.Focus + 1) % 3;
            }

            if (keyboard.rKey.wasPressedThisFrame)
            {
                _viewer.Restart();
            }
        }

        /// <summary>
        /// Item holds: only the keys that make sense with a body standing holding an item (H hides the panel, Up and Down go
        /// through the items, W and E pick the gizmo, X its axes, Q hides or shows the gizmos, 1 2 3 the hands, F frames the camera on its focus, Ctrl+S saves,
        /// Ctrl+C and Ctrl+V copy and paste the open hold, Space pauses, G toggles the debug lines); the animation tests' keys would swing, throw and fire. None while a text field is typed in.
        /// </summary>
        private void HandleHoldKeys(Keyboard keyboard)
        {
            ViewerHoldSetup holds = _viewer.HoldSetup;
            if (holds.ActionsMode)
            {
                HandleActionKeys(keyboard, holds);
                return;
            }

            bool ctrl = keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed;
            bool shift = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
            if (ctrl && (keyboard.zKey.wasPressedThisFrame || keyboard.yKey.wasPressedThisFrame) && (!holds.IsTyping || holds.IsTypingNumber))
            {
                // Ctrl+Z undoes, Ctrl+Y or Ctrl+Shift+Z redoes; a number box that has the keyboard hands it back first.
                holds.Unfocus();
                if (keyboard.yKey.wasPressedThisFrame || shift)
                {
                    holds.Redo();
                }
                else
                {
                    holds.Undo();
                }

                return;
            }

            if (holds.IsTyping)
            {
                return;
            }

            if (ctrl && keyboard.cKey.wasPressedThisFrame)
            {
                if (shift)
                {
                    holds.Clipboard.CopyAll();
                }
                else
                {
                    holds.Clipboard.Copy();
                }

                return;
            }

            if (ctrl && keyboard.vKey.wasPressedThisFrame)
            {
                if (shift)
                {
                    holds.Clipboard.PasteAll();
                }
                else
                {
                    holds.Clipboard.Paste();
                }

                return;
            }

            if (keyboard.hKey.wasPressedThisFrame)
            {
                _viewer.Panel.Toggle();
            }

            if (keyboard.downArrowKey.wasPressedThisFrame || keyboard.pageDownKey.wasPressedThisFrame)
            {
                holds.Step(1);
            }

            if (keyboard.upArrowKey.wasPressedThisFrame || keyboard.pageUpKey.wasPressedThisFrame)
            {
                holds.Step(-1);
            }

            bool control = keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed;
            if (control && keyboard.sKey.wasPressedThisFrame)
            {
                holds.Saving.SaveCurrent();
            }

            if (!control)
            {
                if (keyboard.wKey.wasPressedThisFrame)
                {
                    holds.Gizmos.Tool = ViewerGizmo.Tool.Move;
                }

                if (keyboard.eKey.wasPressedThisFrame)
                {
                    holds.Gizmos.Tool = ViewerGizmo.Tool.Rotate;
                }

                if (keyboard.xKey.wasPressedThisFrame)
                {
                    holds.Gizmos.Local = !holds.Gizmos.Local;
                }

                if (keyboard.qKey.wasPressedThisFrame)
                {
                    holds.Gizmos.Shown = !holds.Gizmos.Shown;
                }

                if (keyboard.digit1Key.wasPressedThisFrame)
                {
                    holds.Hands = ViewerHands.Right;
                }

                if (keyboard.digit2Key.wasPressedThisFrame)
                {
                    holds.Hands = ViewerHands.Both;
                }

                if (keyboard.digit3Key.wasPressedThisFrame)
                {
                    holds.Hands = ViewerHands.Left;
                }

                if (keyboard.fKey.wasPressedThisFrame)
                {
                    holds.Framing.Frame();
                }
            }

            if (keyboard.spaceKey.wasPressedThisFrame)
            {
                holds.Stage.Paused = !holds.Stage.Paused;
            }

            if (keyboard.enterKey.wasPressedThisFrame)
            {
                holds.Stage.DoAction();
            }

            if (keyboard.gKey.wasPressedThisFrame && _viewer.ProceduralAnimator != null)
            {
                _viewer.ProceduralAnimator.DebugDraw = !_viewer.ProceduralAnimator.DebugDraw;
            }
        }

        /// <summary>
        /// The Actions mode's keys: Space plays or holds, Left and Right step a take frame, Home goes to the start, Up and Down pick
        /// the action, Enter plays it again, H hides the panels, G the debug lines. None while a text field is typed in (but Ctrl+Z
        /// in a number box), and only Esc while something is dragged: it lets go and puts back what the drag moved.
        /// </summary>
        private void HandleActionKeys(Keyboard keyboard, ViewerHoldSetup holds)
        {
            ViewerActionStage stage = holds.Actions;
            bool ctrl = keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed;
            bool undoKey = ctrl && (keyboard.zKey.wasPressedThisFrame || keyboard.yKey.wasPressedThisFrame);
            if (holds.IsTyping && !(undoKey && holds.IsTypingNumber))
            {
                return;
            }

            if (stage.Editor.Busy)
            {
                if (keyboard.escapeKey.wasPressedThisFrame)
                {
                    stage.Editor.CancelDrag();
                }

                return;
            }

            if (undoKey)
            {
                // The clip's edits have their own steps: an undo here never reaches a hold. A number box hands the keyboard back first.
                holds.Unfocus();
                bool shift = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
                if (keyboard.yKey.wasPressedThisFrame || shift)
                {
                    stage.Editor.Edits.Redo();
                }
                else
                {
                    stage.Editor.Edits.Undo();
                }

                return;
            }

            // Ctrl+C and Ctrl+V a key; with Shift, the whole clip (onto another action).
            bool shiftHeld = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
            if (ctrl && keyboard.cKey.wasPressedThisFrame)
            {
                if (shiftHeld)
                {
                    stage.Editor.CopyClip();
                }
                else
                {
                    stage.Editor.Tools.Copy();
                }

                return;
            }

            if (ctrl && keyboard.vKey.wasPressedThisFrame)
            {
                if (shiftHeld)
                {
                    stage.Editor.PasteClip();
                }
                else
                {
                    stage.Editor.Tools.Paste();
                }

                return;
            }

            if (ctrl && keyboard.sKey.wasPressedThisFrame)
            {
                stage.Editor.Edits.Save();
                return;
            }

            if (!ctrl)
            {
                HandleClipToolKeys(keyboard, holds, stage.Editor);
            }

            // Esc lets go of a drag (putting back what it moved), else drops the picked keys.
            if (keyboard.escapeKey.wasPressedThisFrame && !stage.Editor.CancelDrag())
            {
                stage.Editor.Selection.Clear();
            }

            if (keyboard.insertKey.wasPressedThisFrame || keyboard.kKey.wasPressedThisFrame)
            {
                stage.Editor.AddKey();
            }

            if (keyboard.deleteKey.wasPressedThisFrame)
            {
                stage.Editor.DeleteKey();
            }

            if (keyboard.mKey.wasPressedThisFrame)
            {
                stage.Editor.Selection.Merge();
            }

            if (keyboard.hKey.wasPressedThisFrame)
            {
                _viewer.Panel.Toggle();
            }

            if (keyboard.spaceKey.wasPressedThisFrame)
            {
                stage.TogglePlay();
            }

            if (keyboard.enterKey.wasPressedThisFrame)
            {
                stage.Play();
            }

            if (keyboard.leftArrowKey.wasPressedThisFrame)
            {
                stage.StepFrame(-1);
            }

            if (keyboard.rightArrowKey.wasPressedThisFrame)
            {
                stage.StepFrame(1);
            }

            if (keyboard.homeKey.wasPressedThisFrame)
            {
                stage.Hold(0f);
            }

            if (keyboard.downArrowKey.wasPressedThisFrame)
            {
                stage.Step(1);
            }

            if (keyboard.upArrowKey.wasPressedThisFrame)
            {
                stage.Step(-1);
            }

            if (keyboard.gKey.wasPressedThisFrame && _viewer.ProceduralAnimator != null)
            {
                _viewer.ProceduralAnimator.DebugDraw = !_viewer.ProceduralAnimator.DebugDraw;
            }
        }

        /// <summary>The clip editor's tools, as the hold editor's: W move, E turn, X axes, Q gizmos, 1 2 the arm, [ ] the keys.</summary>
        private static void HandleClipToolKeys(Keyboard keyboard, ViewerHoldSetup holds, ViewerClipEditor editor)
        {
            if (keyboard.wKey.wasPressedThisFrame)
            {
                holds.Gizmos.Tool = ViewerGizmo.Tool.Move;
            }

            if (keyboard.eKey.wasPressedThisFrame)
            {
                holds.Gizmos.Tool = ViewerGizmo.Tool.Rotate;
            }

            if (keyboard.xKey.wasPressedThisFrame)
            {
                holds.Gizmos.Local = !holds.Gizmos.Local;
            }

            if (keyboard.qKey.wasPressedThisFrame)
            {
                holds.Gizmos.Shown = !holds.Gizmos.Shown;
            }

            if (keyboard.digit1Key.wasPressedThisFrame)
            {
                editor.ArmIndex = 0;
            }

            if (keyboard.digit2Key.wasPressedThisFrame)
            {
                editor.ArmIndex = 1;
            }

            if (keyboard.leftBracketKey.wasPressedThisFrame)
            {
                editor.StepKey(-1);
            }

            if (keyboard.rightBracketKey.wasPressedThisFrame)
            {
                editor.StepKey(1);
            }
        }

        internal Vector2 ReadManualInput()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || _viewer.Program != ViewerProgram.Manual || _viewer.HoldSetup.Active || _viewer.HoldSetup.IsTyping)
            {
                return Vector2.zero;
            }

            Vector2 input = Vector2.zero;
            if (keyboard.wKey.isPressed)
            {
                input.y += 1f;
            }

            if (keyboard.sKey.isPressed)
            {
                input.y -= 1f;
            }

            if (keyboard.dKey.isPressed)
            {
                input.x += 1f;
            }

            if (keyboard.aKey.isPressed)
            {
                input.x -= 1f;
            }

            if (input.sqrMagnitude < 0.0001f)
            {
                return Vector2.zero;
            }

            // Camera-relative, as the game moves.
            float yaw = _viewer.View.Orbit != null ? _viewer.View.Orbit.Yaw : 0f;
            Vector3 world = Quaternion.Euler(0f, yaw, 0f) * new Vector3(input.x, 0f, input.y);
            return new Vector2(world.x, world.z).normalized;
        }

        internal static bool IsShiftHeld()
        {
            Keyboard keyboard = Keyboard.current;
            return keyboard != null && keyboard.leftShiftKey.isPressed;
        }
    }
}
