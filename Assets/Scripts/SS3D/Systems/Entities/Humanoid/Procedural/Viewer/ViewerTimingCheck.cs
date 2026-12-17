using System.Collections;
using System.Collections.Generic;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The timing check: plays every swing, throw, contact interaction and the reload on both bodies and compares when each
    /// body passes the mark with the game's timing.
    /// </summary>
    public sealed class ViewerTimingCheck
    {
        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerTimingCheck(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        private Coroutine _timingCheck;
        private readonly List<string> _timingResults = new();

        public bool IsRunning => _timingCheck != null;

        /// <summary>
        /// Starts the timing check: every swing at natural speed and at both ends of the windup's range, then both throws, then
        /// every interaction that waits for its contact, on both bodies.
        /// </summary>
        public void Run()
        {
            if (_timingCheck != null || _viewer.ProceduralAnimator == null || _viewer.Twin.Animator == null)
            {
                return;
            }

            _timingCheck = _viewer.StartCoroutine(Check());
        }

        public IReadOnlyList<string> Results => _timingResults;

        /// <summary>
        /// Swings each variant at natural speed, at the fastest windup (the clamp's top rate) and at the slowest the snapshot
        /// can carry, and compares when each body passes the strike frame with when the game's tempo puts it (the windup's
        /// rate within its clamp); then throws each throw and compares each release with the clip's release time; then plays
        /// each interaction with a contact standing in Peaceful and compares each contact with the table's. Passes when the
        /// procedural body lands within one frame; the twin's is shown beside it.
        /// </summary>
        private IEnumerator Check()
        {
            ViewerProgram program = _viewer.Program;
            ViewerStance stance = _viewer.Stance;
            ViewerAimMode aim = _viewer.AimMode;
            _timingResults.Clear();
            int failures = 0;
            try
            {
                _viewer.Program = ViewerProgram.Manual;
                _viewer.AimMode = ViewerAimMode.Off;
                _viewer.Stance = ViewerStance.Melee;
                _viewer.Restart();
                _timingResults.Add("Settling...");
                yield return new WaitForSeconds(ViewerStanceCapture.StanceSettleSeconds);
                _timingResults.Clear();

                (string Label, float Windup)[] windups =
                {
                    ("natural", 0f),
                    ("fastest", 0.1f),
                    ("slowest", MeleeSwingAnimation.WindupQuantizedMax * MeleeSwingAnimation.WindupQuantumSeconds),
                };
                for (int variant = 0; variant < MeleeSwingAnimation.Variants.Length; variant++)
                {
                    MeleeSwingAnimation.Swing swing = MeleeSwingAnimation.Variants[variant];
                    foreach ((string label, float windup) in windups)
                    {
                        _viewer.TwinMarks.LargestFrame = 0f;
                        float started = Time.time;
                        _viewer.Swings.Swing(variant, windup);
                        float rate = MeleeSwingAnimation.ComputeWindupRate(variant, _viewer.Actions.Windup);
                        float expected = swing.StrikeSeconds / rate;
                        yield return WaitForMarks(started, expected);
                        failures += RecordTiming($"{swing.StateName}, {label} (x{rate:F2})", "strike", expected) ? 0 : 1;

                        // Let the follow-through finish, so the next swing starts from the stance.
                        yield return new WaitForSeconds((swing.LengthSeconds - swing.StrikeSeconds) + 0.3f);
                    }
                }

                for (int variant = 0; variant < ThrowAnimation.Variants.Length; variant++)
                {
                    ThrowAnimation.Clip clip = ThrowAnimation.Variants[variant];
                    _viewer.TwinMarks.LargestFrame = 0f;
                    float started = Time.time;
                    _viewer.Throws.Throw(variant);
                    yield return WaitForMarks(started, clip.ReleaseSeconds);
                    failures += RecordTiming(clip.StateName, "release", clip.ReleaseSeconds) ? 0 : 1;
                    yield return new WaitForSeconds(ThrowAnimation.PlaySeconds(variant) - clip.ReleaseSeconds + 0.4f);
                }

                _viewer.Stance = ViewerStance.Peaceful;
                yield return new WaitForSeconds(1f);
                for (int clip = 0; clip < InteractionAnimation.All.Length; clip++)
                {
                    InteractionAnimation.Clip entry = InteractionAnimation.All[clip];
                    if (!entry.WaitsForContact)
                    {
                        continue;
                    }

                    _viewer.TwinMarks.LargestFrame = 0f;
                    float started = Time.time;
                    if (_viewer.Interactions.Interact(clip) != clip)
                    {
                        _timingResults.Add($"FAIL {entry.StateName}: did not play");
                        failures++;
                        continue;
                    }

                    // When the server lands it: a reach's is sooner than its clip's own (ReachPace).
                    float contact = InteractionAnimation.ContactSeconds(clip);
                    yield return WaitForMarks(started, contact);
                    failures += RecordTiming(entry.StateName, "contact", contact) ? 0 : 1;
                    yield return new WaitForSeconds(entry.PlaySeconds - contact + 0.5f);
                }

                _viewer.Stance = ViewerStance.Rifle;
                _viewer.Loadout.ChosenItem = _viewer.Loadout.PreferredRifle();
                _viewer.Loadout.MarkDirty();
                yield return new WaitForSeconds(1.5f);
                _viewer.TwinMarks.LargestFrame = 0f;
                float reloadStarted = Time.time;
                _viewer.Guns.Reload();
                yield return new WaitForSeconds(RifleReloadClipTiming.ReadySeconds + 0.3f);
                bool reloaded = _viewer.ProceduralAnimator.ActionStartTime >= reloadStarted - 0.0001f;
                for (int i = 0; i < ViewerGuns.ReloadMarks.Length; i++)
                {
                    (string markName, float seconds) = ViewerGuns.ReloadMarks[i];
                    float procedural = reloaded && _viewer.ProceduralAnimator.TryGetMarkTime(markName, out float passed)
                        ? passed - _viewer.ProceduralAnimator.ActionStartTime - seconds
                        : float.PositiveInfinity;
                    float twin = _viewer.Guns.TryGetTwinReloadMark(i, out float twinSince) ? twinSince - seconds : float.PositiveInfinity;
                    failures += RecordTiming(ActionPlayer.ReloadActionName, markName, seconds, procedural, twin) ? 0 : 1;
                }

                _timingResults.Insert(0, failures == 0 ? "Every strike, release, contact and reload mark within one frame of the game's." : $"{failures} marks off by more than a frame.");
            }
            finally
            {
                _viewer.Program = program;
                _viewer.AimMode = aim;
                _viewer.Stance = stance;
                _timingCheck = null;
            }
        }

        /// <summary>Until both bodies have passed the action's mark (or a second past when it was due).</summary>
        private IEnumerator WaitForMarks(float started, float expected)
        {
            float deadline = Time.time + expected + 1f;
            while (Time.time < deadline && (float.IsNegativeInfinity(_viewer.TwinMarks.MarkCrossed) || !ProceduralPassedMark(started)))
            {
                yield return null;
            }
        }

        /// <summary>The procedural body started an action at or after <paramref name="started"/> and has passed its mark.</summary>
        private bool ProceduralPassedMark(float started)
        {
            return _viewer.ProceduralAnimator.ActionStartTime >= started - 0.0001f && _viewer.ProceduralAnimator.ActionMarkTime >= _viewer.ProceduralAnimator.ActionStartTime;
        }

        /// <summary>Adds one line to the timing results; true when the procedural body landed within a frame.</summary>
        private bool RecordTiming(string label, string mark, float expected)
        {
            float procedural = _viewer.ProceduralAnimator.ActionMarkTime - _viewer.ProceduralAnimator.ActionStartTime - expected;
            float twin = _viewer.TwinMarks.MarkCrossed - _viewer.TwinMarks.ActionStart - expected;
            return RecordTiming(label, mark, expected, procedural, twin);
        }

        /// <summary>As above, with each body's lateness given (seconds after <paramref name="expected"/>; infinity when it never passed).</summary>
        private bool RecordTiming(string label, string mark, float expected, float procedural, float twin)
        {
            float frame = Mathf.Max(_viewer.TwinMarks.LargestFrame, 1f / 60f);
            // The twin is the reference, not the test: its Animator starts a triggered state a little late.
            bool pass = Mathf.Abs(procedural) <= frame + 0.001f;
            _timingResults.Add($"{(pass ? "ok  " : "FAIL")} {label}: {mark} at {expected * 1000f:F0} ms; "
                + $"procedural {Milliseconds(procedural)} (twin {Milliseconds(twin)}, frame {frame * 1000f:F0} ms)");
            return pass;
        }

        private static string Milliseconds(float seconds)
        {
            return float.IsInfinity(seconds) || float.IsNaN(seconds) ? "never" : $"{seconds * 1000f:+0;-0;0} ms";
        }

        internal void DrawButton()
        {
            if (GUILayout.Button(IsRunning ? "Checking the timing..." : "Run the strike, release, contact and reload timing check (about 45 s)"))
            {
                Run();
            }
        }

        internal void DrawResults()
        {
            foreach (string line in _timingResults)
            {
                GUILayout.Label(line, ViewerGui.SmallLabel());
            }
        }
    }
}
