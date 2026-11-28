using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The viewer's debug panel (H): an IMGUI window, as the game's Health and Atmos debug panels are. Picks the program,
    /// stance, held item, aim and a key pose to preview, toggles the twin and debug lines, controls time, and reads out
    /// the gait and aim.
    /// </summary>
    public sealed partial class ProceduralAnimationViewer
    {
        private const float PanelWidth = 340f;
        private static readonly string[] ProgramNames = { "Manual", "Walk course", "Run course", "Strafe box", "Start/stop", "Turn in place", "Circle", "Aim sweep" };
        private static readonly string[] StanceNames = { "Peaceful", "Melee", "Rifle", "Pistol" };
        private static readonly string[] AimNames = { "Off", "Mouse", "Sweep", "Fixed", "Dummy" };
        private static readonly string[] FocusNames = { "Both", "Procedural", "Twin" };
        private static readonly string[] TimeNames = { "0.1x", "0.25x", "0.5x", "1x" };

        private bool _showPanel = true;
        private Rect _panelRect = new(10f, 10f, PanelWidth, 10f);
        private Vector2 _panelScroll;
        private string[] _poseNames;

        /// <summary>True when <paramref name="screen"/> (Input System pixels, origin bottom left) is over the panel.</summary>
        private bool IsOverPanel(Vector2 screen)
        {
            return _showPanel && _panelRect.Contains(new Vector2(screen.x, Screen.height - screen.y));
        }

        private void OnGUI()
        {
            if (!_showPanel || _proceduralAnimator == null)
            {
                return;
            }

            _panelRect.height = 10f;
            _panelRect = GUILayout.Window(GetInstanceID(), _panelRect, DrawPanel, "Procedural animation  (H hides)", GUILayout.Width(PanelWidth));
        }

        private void DrawPanel(int windowId)
        {
            // The window sizes itself to the content; only a short screen needs to scroll it.
            bool scroll = Screen.height < 760;
            if (scroll)
            {
                _panelScroll = GUILayout.BeginScrollView(_panelScroll, GUILayout.Height(Screen.height - 60f));
            }

            Section("Program");
            _program = (ViewerProgram)GUILayout.SelectionGrid((int)_program, ProgramNames, 3);
            if (_program == ViewerProgram.Manual)
            {
                GUILayout.Label("WASD move (camera relative), Shift run, Tab strafe.", SmallLabel());
            }

            Section("Stance");
            Stance = (ViewerStance)GUILayout.Toolbar((int)_stance, StanceNames);
            if (_stance != ViewerStance.Peaceful)
            {
                DrawWeaponPicker();
            }

            Section("Aim");
            _aimMode = (ViewerAimMode)GUILayout.Toolbar((int)_aimMode, AimNames);
            if (_aimMode == ViewerAimMode.Mouse)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label($"Floor aim height {_aimHeight:F2} m", GUILayout.Width(150f));
                _aimHeight = GUILayout.HorizontalSlider(_aimHeight, 0f, 2f);
                GUILayout.EndHorizontal();
            }

            if (_stance == ViewerStance.Peaceful)
            {
                GUILayout.Label("Aim drives a combat stance; Peaceful ignores it.", SmallLabel());
            }

            Section("Actions");
            DrawActions();

            Section("Key pose preview");
            DrawPosePicker();
            DrawStanceCapture();

            Section("Item positioning");
            DrawItemPositioning();

            Section("View");
            GUILayout.BeginHorizontal();
            _showTwin = GUILayout.Toggle(_showTwin, "Animator twin");
            _proceduralAnimator.DebugDraw = GUILayout.Toggle(_proceduralAnimator.DebugDraw, "Debug lines");
            GUILayout.EndHorizontal();
            _focus = GUILayout.Toolbar(_focus, FocusNames);

            Section("Time");
            int timeIndex = GUILayout.Toolbar(_timeScaleIndex, TimeNames);
            if (timeIndex != _timeScaleIndex)
            {
                SetTimeScaleIndex(timeIndex);
            }

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(_paused ? "Resume" : "Pause"))
            {
                TogglePause();
            }

            GUI.enabled = _paused;
            if (GUILayout.Button("Step"))
            {
                StepFrame();
            }

            GUI.enabled = true;
            if (GUILayout.Button("Restart"))
            {
                Restart();
            }

            GUILayout.EndHorizontal();

            Section("Readout");
            DrawReadout();

            if (scroll)
            {
                GUILayout.EndScrollView();
            }

            GUI.DragWindow(new Rect(0f, 0f, 10000f, 20f));
        }

        private void DrawWeaponPicker()
        {
            ViewerItemKind kind = KindFor(_stance);
            List<GameObject> choices = new();
            foreach (GameObject item in _heldItems)
            {
                if (item != null && ViewerHeldItem.KindOf(item) == kind)
                {
                    choices.Add(item);
                }
            }

            if (choices.Count == 0)
            {
                GUILayout.Label($"No {kind.ToString().ToLowerInvariant()} item assigned on the viewer: posing empty-handed.", SmallLabel());
            }
            else
            {
                string[] names = choices.ConvertAll(item => item.name).ToArray();
                int selected = Mathf.Max(0, choices.IndexOf(_weapon));
                int picked = GUILayout.SelectionGrid(selected, names, 3);
                if (choices[picked] != _weapon)
                {
                    _weapon = choices[picked];
                    _heldDirty = true;
                }
            }

            if (_stance == ViewerStance.Melee)
            {
                EmptyHanded = GUILayout.Toggle(_emptyHanded, "Empty-handed (fists)");
            }

            GUILayout.BeginHorizontal();
            bool left = GUILayout.Toggle(_weaponInLeftHand, "In left hand");
            bool busy = _offHandBusy;
            if (_stance == ViewerStance.Pistol)
            {
                busy = GUILayout.Toggle(_offHandBusy, "Off hand busy");
            }

            GUILayout.EndHorizontal();
            if (left != _weaponInLeftHand || busy != _offHandBusy)
            {
                _weaponInLeftHand = left;
                _offHandBusy = busy;
                _heldDirty = true;
            }
        }

        private void DrawPosePicker()
        {
            if (_poseNames == null && _poseLibrary != null)
            {
                List<string> names = new() { "Live" };
                foreach (HumanoidKeyPose pose in _poseLibrary.Poses)
                {
                    names.Add(pose.Name);
                }

                _poseNames = names.ToArray();
            }

            if (_poseNames == null)
            {
                return;
            }

            int current = string.IsNullOrEmpty(_previewPose) ? 0 : Math.Max(0, Array.IndexOf(_poseNames, _previewPose));
            int picked = GUILayout.SelectionGrid(current, _poseNames, 4);
            _previewPose = picked == 0 ? null : _poseNames[picked];
            if (!string.IsNullOrEmpty(_previewPose))
            {
                GUILayout.Label("The procedural body holds the authored pose with every layer off.", SmallLabel());
            }
        }

        private void DrawStanceCapture()
        {
            GUI.enabled = !CapturingStances;
            if (GUILayout.Button(CapturingStances ? "Capturing the stances and grips from the twin..." : "Capture the armed stances and grips from the twin"))
            {
                CaptureStancesFromTwin();
            }

            GUI.enabled = true;
            if (!string.IsNullOrEmpty(_stanceCaptureStatus))
            {
                GUILayout.Label(_stanceCaptureStatus, SmallLabel());
            }
        }

        private static readonly string[] TargetNames = { "Item", "Primary hand", "Secondary hand" };
        private static readonly string[] ToolNames = { "Move", "Rotate" };

        private void DrawItemPositioning()
        {
            ItemPositioning = GUILayout.Toggle(_itemPositioning, "Item positioning mode (the body stands still)");
            if (!_itemPositioning)
            {
                return;
            }

            if (_heldItemPoses == null)
            {
                GUILayout.Label("No held item poses asset on the viewer.", SmallLabel());
                return;
            }

            if (_heldPose == null)
            {
                GUILayout.Label("Pick Melee, Rifle or Pistol and a weapon to position it.", SmallLabel());
                return;
            }

            string source = _heldPose.CapturedFromAnimation ? "captured from the twin's animation" : "from the game's attachment (capturing...)";
            GUILayout.Label($"{_heldPrefab.name}: {source}.", SmallLabel());
            if (_primaryHandLeft)
            {
                GUILayout.Label("In the left hand: the right hand's grip, mirrored. Untick In left hand to capture or move it.", SmallLabel());
            }
            if (GUILayout.Button("Capture from the twin's animation (placement, both hands, fingers)"))
            {
                CaptureFromTwin();
            }

            GUILayout.Label("Scene view handle:", SmallLabel());
            _editTarget = (ViewerGripTarget)GUILayout.Toolbar((int)_editTarget, TargetNames);
            _editRotation = GUILayout.Toolbar(_editRotation ? 1 : 0, ToolNames) == 1;
            GUILayout.Label("Yellow wire hand: primary grip. Blue: secondary grip. White box: the item. "
                + "An orange line: a hand that does not reach its grip. The edited one has a white ring.", SmallLabel());
            GUILayout.BeginHorizontal();
#if UNITY_EDITOR
            if (GUILayout.Button("Fingers and numbers in the Inspector"))
            {
                UnityEditor.Selection.activeGameObject = gameObject;
            }
#endif
            if (GUILayout.Button("Save"))
            {
                SaveHeldItemPoses();
            }

            GUILayout.EndHorizontal();
        }

        private void DrawReadout()
        {
            GaitGenerator gait = _proceduralAnimator.Gait;
            string problem = _proceduralAnimator.Problem;
            if (!string.IsNullOrEmpty(problem))
            {
                GUILayout.Label($"Problem: {problem}");
            }

            if (gait != null)
            {
                GUILayout.Label($"Speed {gait.Speed:F2} m/s   stride {gait.StrideFrequency:F2}/s   duty {gait.DutyFactor:F2}   steps {gait.Left.StepCount + gait.Right.StepCount}");
            }

            string weapon = Weapon != null ? Weapon.name : "none";
            GUILayout.Label($"Stance pose {_proceduralAnimator.StanceName ?? "-"}   held {weapon}");
            float aimError = _proceduralAnimator.AimErrorDegrees;
            string aim = !_hasAim ? "no aim point" : aimError >= 0f ? $"muzzle {aimError:F1}° off the aim point" : "aiming (no muzzle to measure)";
            GUILayout.Label($"Aim: {aim}");
        }

        private static void Section(string title)
        {
            GUILayout.Space(4f);
            GUILayout.Label(title, GUI.skin.box, GUILayout.ExpandWidth(true));
        }

        private static GUIStyle SmallLabel()
        {
            return new GUIStyle(GUI.skin.label) { fontSize = 10, wordWrap = true };
        }
    }
}
