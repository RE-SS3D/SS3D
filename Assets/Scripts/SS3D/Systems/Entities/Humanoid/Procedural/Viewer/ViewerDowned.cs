using SS3D.Systems.Health;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// Downed in the viewer (Phase 4, decisions 29, 31, 37–39): Go down falls by the current gait, Stand up and Help up stand
    /// the body back up, WASD crawls at the game's crawl speed (no running), and a one-handed gun with an aim stops the crawl for
    /// the prone aim. The procedural body plays its own floor states and asks for the fall's travel and its pose blends' root
    /// shifts, which the driver applies to both bodies; while it falls, blends, rolls or gets up the driver stands still, as the
    /// game's controller is off then. The twin runs its own copy of the game's timeline (<see cref="ViewerTwinFloor"/>).
    /// </summary>
    public sealed class ViewerDowned
    {
        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerDowned(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        private bool _downed;
        private float _unsteadyUntil = float.NegativeInfinity;

        /// <summary>The body is Downed (the game's presentation): it falls, lies and crawls until it stands up.</summary>
        public bool IsDowned => _downed;

        /// <summary>Health's movement multiplier: the crawl's while Downed (it replaces the injuries'), else the injuries' and a help-up's unsteadiness.</summary>
        internal float MovementMultiplier => _viewer.CurrentPresentation == ProceduralPresentation.Downed ? HealthConstants.DownedCrawlSpeedMultiplier
            : _viewer.Injuries.InjurySpeedMultiplier * (Time.time < _unsteadyUntil ? HealthConstants.UnsteadySpeedMultiplier : 1f);

        /// <summary>Downed with a one-handed gun and an aim: the body stops crawling and aims from the floor (decision 37).</summary>
        internal bool ProneAiming => _viewer.CurrentPresentation == ProceduralPresentation.Downed && _viewer.Stance == ViewerStance.Pistol && _viewer.Aim.HasAim;

        /// <summary>Goes Downed: the fall for the current gait.</summary>
        public void GoDown()
        {
            if (!_viewer.ActionCapture.IsCapturing && !_viewer.InjuryCapture.IsCapturing && !_viewer.DownedCapture.IsCapturing && !_viewer.Ragdoll.IsDead)
            {
                _downed = true;
            }
        }

        /// <summary>Stands up on its own (shock fell under the stand line): the get-up for the hips' facing.</summary>
        public void StandUp()
        {
            _downed = false;
        }

        /// <summary>Helped up (health.md §4): stands up the same way, then is unsteady (slower) for a few seconds.</summary>
        public void HelpUp()
        {
            if (!_downed)
            {
                return;
            }

            _downed = false;
            _unsteadyUntil = Time.time + HealthConstants.UnsteadySeconds;
        }

        internal void Reset()
        {
            _downed = false;
            _unsteadyUntil = float.NegativeInfinity;
        }

        internal void DrawSection()
        {
            GUILayout.Label("Downed", ViewerGui.SmallLabel());
            GUILayout.BeginHorizontal();
            GUI.enabled = !_downed && !_viewer.Ragdoll.IsDead && !_viewer.ActionCapture.IsCapturing && !_viewer.InjuryCapture.IsCapturing && !_viewer.DownedCapture.IsCapturing;
            if (GUILayout.Button("Go down (N)"))
            {
                GoDown();
            }

            GUI.enabled = _downed;
            if (GUILayout.Button("Stand up (N)"))
            {
                StandUp();
            }

            if (GUILayout.Button("Help up"))
            {
                HelpUp();
            }

            GUI.enabled = true;
            GUILayout.EndHorizontal();
            if (_viewer.ProceduralAnimator != null)
            {
                string phase = _viewer.ProceduralAnimator.FloorPhase.ToString();
                string oneShot = _viewer.ProceduralAnimator.FloorOneShotName != null ? $" {_viewer.ProceduralAnimator.FloorOneShotName} {_viewer.ProceduralAnimator.FloorClock:F2} s" : "";
                string facing = _viewer.ProceduralAnimator.FloorPhase == ProceduralFloorPhase.Lying ? (_viewer.ProceduralAnimator.FloorFaceUp ? " face up" : $" face down, crawl {_viewer.ProceduralAnimator.CrawlWeight:F2}") : "";
                string unsteady = Time.time < _unsteadyUntil ? ", unsteady" : "";
                GUILayout.Label($"Procedural {phase}{oneShot}{facing}; twin {_viewer.TwinFloor.Status()}{unsteady}{(ProneAiming ? ", aiming prone" : "")}", ViewerGui.SmallLabel());
            }

            _viewer.DownedCapture.DrawSection();
        }
    }
}
