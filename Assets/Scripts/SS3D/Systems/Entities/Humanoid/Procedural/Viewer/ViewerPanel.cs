using System;
using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The viewer's debug panel (H): an IMGUI window, as the game's Health and Atmos debug panels are. Picks the program,
    /// stance, held item, aim and a key pose to preview, toggles the twin and debug lines, controls time, and reads out
    /// the gait and aim.
    /// </summary>
    internal sealed class ViewerPanel
    {
        private const float PanelWidth = 340f;
        private static readonly string[] ProgramNames = { "Manual", "Walk course", "Run course", "Strafe box", "Start/stop", "Turn in place", "Circle", "Aim sweep" };
        private static readonly string[] StanceNames = { "Peaceful", "Melee", "Rifle", "Pistol" };
        private static readonly string[] AimNames = { "Off", "Mouse", "Sweep", "Fixed", "Dummy" };
        private static readonly string[] FocusNames = { "Both", "Procedural", "Twin" };
        private static readonly string[] TimeNames = { "0.1x", "0.25x", "0.5x", "1x" };

        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerPanel(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        private bool _showPanel = true;
        private ViewerMode? _pendingMode;
        private Rect _panelRect = new(10f, 10f, PanelWidth, 10f);
        private Vector2 _panelScroll;
        private string[] _poseNames;
        private string[] _modeNames;

        /// <summary>The key pose the procedural body holds instead of living (the pose preview), or null.</summary>
        internal string PreviewPose { get; private set; }

        /// <summary>H: shows or hides the panel (the Item holds mode has a panel of its own, which H hides instead).</summary>
        internal void Toggle()
        {
            if (_viewer.Workbench.Active)
            {
                _viewer.Workbench.TogglePanel();
                return;
            }

            _showPanel = !_showPanel;
        }

        /// <summary>After a capture changes the key pose library: the pose picker reads its names again.</summary>
        internal void ForgetPoseNames()
        {
            _poseNames = null;
        }

        /// <summary>True when <paramref name="screen"/> (Input System pixels, origin bottom left) is over the panel.</summary>
        internal bool IsOver(Vector2 screen)
        {
            if (_viewer.Workbench.Active)
            {
                return _viewer.Workbench.IsOverPanel(screen);
            }

            return _showPanel && _panelRect.Contains(new Vector2(screen.x, Screen.height - screen.y));
        }

        internal void Draw()
        {
            if (!_showPanel || _viewer.ProceduralAnimator == null)
            {
                return;
            }

            // The mode changes between events, not in the middle of one: every event of a frame needs the same controls.
            if (_pendingMode.HasValue && Event.current.type == EventType.Layout)
            {
                _viewer.Workbench.SetMode(_pendingMode.Value);
                _pendingMode = null;
            }

            if (_viewer.Workbench.Active)
            {
                // The Item holds and Objects modes draw their own panel (UI Toolkit), not this window.
                return;
            }

            _panelRect.height = 10f;
            _panelRect = GUILayout.Window(_viewer.GetInstanceID(), _panelRect, DrawPanel, "Procedural animation  (H hides)", GUILayout.Width(PanelWidth));
        }

        private static string[] NameModes(IReadOnlyList<ViewerEditMode> modes)
        {
            string[] names = new string[modes.Count + 1];
            names[0] = "Animation tests";
            for (int i = 0; i < modes.Count; i++)
            {
                names[i + 1] = modes[i].Label;
            }

            return names;
        }

        private void DrawPanel(int windowId)
        {
            // The window sizes itself to the content; only a short screen needs to scroll it.
            bool scroll = Screen.height < 760;
            if (scroll)
            {
                _panelScroll = GUILayout.BeginScrollView(_panelScroll, GUILayout.Height(Screen.height - 60f));
            }

            ViewerGui.Section("Mode");
            // This window shows in the animation tests only: the first button is the mode it is in, the others the workbench's modes.
            _modeNames ??= NameModes(_viewer.Workbench.Modes);
            int picked = GUILayout.SelectionGrid(0, _modeNames, 3);
            if (picked != 0)
            {
                // Switching changes every control of the panel: it waits for the next Layout event (Draw).
                _pendingMode = _viewer.Workbench.Modes[picked - 1].Kind;
            }

            DrawAnimationSections();

            if (scroll)
            {
                GUILayout.EndScrollView();
            }

            GUI.DragWindow(new Rect(0f, 0f, 10000f, 20f));
        }

        /// <summary>The animation tests: program, stance, aim, actions, key poses, the held item, view, time and the readout.</summary>
        private void DrawAnimationSections()
        {
            ViewerGui.Section("Program");
            _viewer.Program = (ViewerProgram)GUILayout.SelectionGrid((int)_viewer.Program, ProgramNames, 3);
            if (_viewer.Program == ViewerProgram.Manual)
            {
                GUILayout.Label("WASD move (camera relative), Shift run, Tab strafe.", ViewerGui.SmallLabel());
            }

            ViewerGui.Section("Stance");
            _viewer.Stance = (ViewerStance)GUILayout.Toolbar((int)_viewer.Stance, StanceNames);
            if (_viewer.Stance != ViewerStance.Peaceful)
            {
                _viewer.Loadout.DrawPicker();
            }

            ViewerGui.Section("Aim");
            _viewer.AimMode = (ViewerAimMode)GUILayout.Toolbar((int)_viewer.AimMode, AimNames);
            if (_viewer.AimMode == ViewerAimMode.Mouse)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label($"Floor aim height {_viewer.AimHeight:F2} m", GUILayout.Width(150f));
                _viewer.AimHeight = GUILayout.HorizontalSlider(_viewer.AimHeight, 0f, 2f);
                GUILayout.EndHorizontal();
            }

            if (_viewer.Stance == ViewerStance.Peaceful)
            {
                _viewer.LooksAtAim = GUILayout.Toggle(_viewer.LooksAtAim, "Look at it (Peaceful: the look button is held)");
            }

            ViewerGui.Section("Actions");
            DrawActions();

            ViewerGui.Section("Key pose preview");
            DrawPosePicker();
            _viewer.StanceCapture.DrawSection();

            ViewerGui.Section("Held item");
            _viewer.HeldPlacement.DrawSection();

            ViewerGui.Section("View");
            GUILayout.BeginHorizontal();
            _viewer.ShowTwin = GUILayout.Toggle(_viewer.ShowTwin, "Animator twin");
            _viewer.ProceduralAnimator.DebugDraw = GUILayout.Toggle(_viewer.ProceduralAnimator.DebugDraw, "Debug lines");
            GUILayout.EndHorizontal();
            _viewer.View.Focus = GUILayout.Toolbar(_viewer.View.Focus, FocusNames);

            ViewerGui.Section("Time");
            int timeIndex = GUILayout.Toolbar(_viewer.Clock.TimeScaleIndex, TimeNames);
            if (timeIndex != _viewer.Clock.TimeScaleIndex)
            {
                _viewer.Clock.SetTimeScaleIndex(timeIndex);
            }

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(_viewer.Clock.Paused ? "Resume" : "Pause"))
            {
                _viewer.Clock.TogglePause();
            }

            GUI.enabled = _viewer.Clock.Paused;
            if (GUILayout.Button("Step"))
            {
                _viewer.Clock.StepFrame();
            }

            GUI.enabled = true;
            if (GUILayout.Button("Restart"))
            {
                _viewer.Restart();
            }

            GUILayout.EndHorizontal();

            ViewerGui.Section("Readout");
            DrawReadout();
        }

        private void DrawActions()
        {
            if (_viewer.ActionLibrary == null)
            {
                GUILayout.Label("No action library on the viewer.", ViewerGui.SmallLabel());
            }

            _viewer.Swings.DrawSection();
            _viewer.Dummies.DrawSection();

            GUILayout.Label("Throws", ViewerGui.SmallLabel());
            _viewer.Throws.DrawSection();

            GUILayout.Label("Interactions", ViewerGui.SmallLabel());
            _viewer.Interactions.DrawSection();

            GUILayout.Label("Guns", ViewerGui.SmallLabel());
            _viewer.Guns.DrawSection();

            GUILayout.Label("Hits", ViewerGui.SmallLabel());
            _viewer.Hits.DrawSection();

            GUILayout.Label("Floor", ViewerGui.SmallLabel());
            DrawFloor();

            string action = _viewer.ProceduralAnimator.ActionName;
            if (action != null)
            {
                GUILayout.Label($"Playing {action}: {_viewer.ProceduralAnimator.ActionTime:F2} s (windup x{_viewer.ProceduralAnimator.ActionWindupRate:F2}), weight {_viewer.ProceduralAnimator.ActionWeight:F2}", ViewerGui.SmallLabel());
            }

            GUI.enabled = !_viewer.ActionCapture.IsCapturing && !_viewer.TimingCheck.IsRunning && _viewer.ActionLibrary != null;
            _viewer.ActionCapture.DrawButtons();
            _viewer.TimingCheck.DrawButton();
            GUI.enabled = true;
            _viewer.ActionCapture.DrawStatus();
            _viewer.TimingCheck.DrawResults();
        }

        private void DrawFloor()
        {
            _viewer.Downed.DrawSection();
            _viewer.Ragdoll.DrawSection();
            _viewer.Injuries.DrawSection();
        }

        private void DrawPosePicker()
        {
            if (_poseNames == null && _viewer.PoseLibrary != null)
            {
                List<string> names = new() { "Live" };
                foreach (HumanoidKeyPose pose in _viewer.PoseLibrary.Poses)
                {
                    names.Add(pose.Name);
                }

                _poseNames = names.ToArray();
            }

            if (_poseNames == null)
            {
                return;
            }

            int current = string.IsNullOrEmpty(PreviewPose) ? 0 : Math.Max(0, Array.IndexOf(_poseNames, PreviewPose));
            int picked = GUILayout.SelectionGrid(current, _poseNames, 4);
            PreviewPose = picked == 0 ? null : _poseNames[picked];
            if (!string.IsNullOrEmpty(PreviewPose))
            {
                GUILayout.Label("The procedural body holds the authored pose with every layer off.", ViewerGui.SmallLabel());
            }
        }

        private void DrawReadout()
        {
            GaitGenerator gait = _viewer.ProceduralAnimator.Gait;
            string problem = _viewer.ProceduralAnimator.Problem;
            if (!string.IsNullOrEmpty(problem))
            {
                GUILayout.Label($"Problem: {problem}");
            }

            if (gait != null)
            {
                GUILayout.Label($"Speed {gait.Speed:F2} m/s   stride {gait.StrideFrequency:F2}/s   duty {gait.DutyFactor:F2}   steps {gait.Left.StepCount + gait.Right.StepCount}");
            }

            string weapon = _viewer.Loadout.Weapon != null ? _viewer.Loadout.Weapon.name : "none";
            GUILayout.Label($"Stance pose {_viewer.ProceduralAnimator.StanceName ?? "-"}   held {weapon}");
            float aimError = _viewer.ProceduralAnimator.AimErrorDegrees;
            string aim = !_viewer.Aim.HasAim ? "no aim point" : aimError >= 0f ? $"muzzle {aimError:F1}° off the aim point" : "aiming (no muzzle to measure)";
            GUILayout.Label($"Aim: {aim}");
        }
    }
}
