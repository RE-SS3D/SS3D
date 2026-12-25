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

            if (_viewer.Workbench.Active)
            {
                _viewer.Workbench.HandleKeys(keyboard);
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

        internal Vector2 ReadManualInput()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || _viewer.Program != ViewerProgram.Manual || _viewer.Workbench.Active || _viewer.Workbench.IsTyping)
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
