using SS3D.Systems.Combat;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The viewer's ragdoll commands (Phase 4, decisions 28, 29, 38, 39): Knock down (a timed combat knockdown, the taser's
    /// 2.5 s, pushed by the movement), Collapse (Critical: until Recover), Recover and Kill. The presentation follows the
    /// game's order: dead, then a collapse (Critical or a knockdown's timer), then Downed, then standing, so a knockdown that
    /// runs out on a Downed body goes back to lying. The ragdoll itself is <see cref="ViewerTwinRagdoll"/>'s.
    /// </summary>
    public sealed class ViewerRagdoll
    {
        private const float KnockdownSeconds = RangedWeaponProfile.TaserKnockdownSeconds;

        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerRagdoll(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        private bool _dead;
        private bool _critical;
        private float _knockdownLeft;

        internal bool IsDead => _dead;
        internal bool IsCritical => _critical;

        /// <summary>Seconds until a timed knockdown runs out (0 when none runs).</summary>
        public float KnockdownLeft => _knockdownLeft;

        /// <summary>The ragdoll needs the twin: only its ragdoll is simulated (decision 38).</summary>
        private bool CanRagdoll => _viewer.Twin.Body != null && _viewer.ShowTwin && _viewer.TwinRagdoll.HasParts
            && !_viewer.ActionCapture.IsCapturing && !_viewer.InjuryCapture.IsCapturing && !_viewer.DownedCapture.IsCapturing;

        /// <summary>A timed combat knockdown (the taser's), as <c>ServerKnockdownAtLeast</c>: the longer of the time left and this one.</summary>
        public void KnockDown()
        {
            if (_dead || _critical || !CanRagdoll)
            {
                return;
            }

            _knockdownLeft = Mathf.Max(_knockdownLeft, KnockdownSeconds);
        }

        /// <summary>Critical (health's Collapsed): down until Recover. Drops a knockdown's timer, as health's untimed collapse does.</summary>
        public void Collapse()
        {
            if (_dead || !CanRagdoll)
            {
                return;
            }

            _critical = true;
            _knockdownLeft = 0f;
        }

        /// <summary>Ends a collapse or a knockdown: the body gets up, or lies down if it is still Downed.</summary>
        public void Recover()
        {
            _critical = false;
            _knockdownLeft = 0f;
        }

        /// <summary>Dead: a ragdoll for good (until Restart).</summary>
        public void Kill()
        {
            if (CanRagdoll)
            {
                _dead = true;
            }
        }

        /// <summary>As the server's <c>Ragdoll.Update</c>: a timed knockdown runs down and recovers the frame it runs out.</summary>
        internal void TickKnockdown(float dt)
        {
            if (_knockdownLeft <= 0f || _dead || _critical)
            {
                return;
            }

            _knockdownLeft -= dt;
            if (_knockdownLeft <= 0f)
            {
                _knockdownLeft = 0f;
            }
        }

        /// <summary>Alive, not collapsed and no timer, and the twin's ragdoll back under its Animator (a restart).</summary>
        internal void Reset()
        {
            _dead = false;
            _critical = false;
            _knockdownLeft = 0f;
            _viewer.TwinRagdoll.Reset();
        }

        internal void DrawSection()
        {
            GUILayout.Label("Ragdoll (the twin's, copied onto the procedural body)", ViewerGui.SmallLabel());
            GUILayout.BeginHorizontal();
            GUI.enabled = CanRagdoll && !_dead && !_critical;
            if (GUILayout.Button("Knock down (B)"))
            {
                KnockDown();
            }

            if (GUILayout.Button("Collapse"))
            {
                Collapse();
            }

            GUI.enabled = !_dead && (_critical || _knockdownLeft > 0f);
            if (GUILayout.Button("Recover"))
            {
                Recover();
            }

            GUI.enabled = CanRagdoll && !_dead;
            if (GUILayout.Button("Kill"))
            {
                Kill();
            }

            GUI.enabled = true;
            GUILayout.EndHorizontal();
            if (_viewer.ProceduralAnimator != null)
            {
                string timer = _knockdownLeft > 0f ? $", up in {_knockdownLeft:F1} s" : "";
                string twin = _viewer.ShowTwin ? "" : " (show the twin to use the ragdoll)";
                GUILayout.Label($"{_viewer.BodyFeed.Presentation}{timer}; procedural {_viewer.ProceduralAnimator.FloorPhase}, twin {_viewer.TwinFloor.RagdollStatus()}{twin}", ViewerGui.SmallLabel());
            }
        }
    }
}
