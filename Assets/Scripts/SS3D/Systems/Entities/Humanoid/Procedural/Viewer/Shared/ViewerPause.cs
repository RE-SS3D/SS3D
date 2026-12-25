using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The tester's pause (the PAUSE button, Space): the body holds still while an edit is made. It starts on and stays as the tester
    /// leaves it, from one mode to the next. A change that needs the body to move lets time run until the pose has settled (a stance
    /// blends, an arm lowers, a shot's kick dies away) and freezes it again; the pause shows as on meanwhile.
    /// </summary>
    internal sealed class ViewerPause
    {
        /// <summary>The least the body runs while paused to settle: an arm that let go of the item comes back to the animation in that time.</summary>
        internal const float MinSettleSeconds = 0.25f;

        /// <summary>The most the body runs while paused to settle, waiting for the stance to blend and the arms to come back, before it freezes anyway.</summary>
        private const float MaxSettleSeconds = 3f;

        /// <summary>The stance has blended, an action has let go of the arms and a shot's kick has died away, once they are within this of where they go.</summary>
        private const float SettledBlend = 0.01f;

        private readonly ProceduralAnimationViewer _viewer;

        private bool _latched = true;

        // While settling: from the first time to the last (unscaled) the body may freeze again.
        private float _freezeAfter = float.PositiveInfinity;
        private float _freezeBy = float.PositiveInfinity;

        internal ViewerPause(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        internal bool Paused
        {
            get => _latched;
            set
            {
                _latched = value;
                _freezeAfter = float.PositiveInfinity;
                _viewer.Clock.SetPaused(value);
            }
        }

        /// <summary>A mode starts: the pause as the tester left it.</summary>
        internal void Begin() => _viewer.Clock.SetPaused(_latched);

        /// <summary>A mode ends: nothing is settling any more.</summary>
        internal void End() => _freezeAfter = float.PositiveInfinity;

        /// <summary>
        /// A paused body does not pose, so an arm that lost its hold (one hand let go of the item) stays where it was, and a new
        /// stance or mode would not show: lets time run until the body has settled, then freezes it again. Running, nothing to do.
        /// </summary>
        internal void Settle() => RunUntilSettled(MinSettleSeconds);

        /// <summary>
        /// While paused: time runs until the body has settled, and at least <paramref name="atLeast"/> seconds from now (or
        /// longer, if a settle already under way asked for longer), then freezes again. The pause stays on throughout.
        /// </summary>
        internal void RunUntilSettled(float atLeast)
        {
            if (!_latched)
            {
                return;
            }

            float after = Time.unscaledTime + atLeast;
            _freezeAfter = float.IsPositiveInfinity(_freezeAfter) ? after : Mathf.Max(_freezeAfter, after);
            _freezeBy = _freezeAfter + MaxSettleSeconds;
            _viewer.Clock.SetPaused(false);
        }

        /// <summary>
        /// Every frame: a body running to settle while paused freezes again once it has (<paramref name="settled"/>). One that does
        /// not settle freezes after <see cref="MaxSettleSeconds"/> all the same, so the pause always comes back.
        /// </summary>
        internal void Tick(bool settled)
        {
            float now = Time.unscaledTime;
            if (float.IsPositiveInfinity(_freezeAfter) || now < _freezeAfter || (now < _freezeBy && !settled))
            {
                return;
            }

            _freezeAfter = float.PositiveInfinity;
            _viewer.Clock.SetPaused(_latched);
        }

        /// <summary>
        /// The body has come to rest: its combat blend is at <paramref name="stance"/>, a shot's kick has died away, and no action has
        /// the arms (unless <paramref name="armsHeld"/>: a readied throw keeps them).
        /// </summary>
        internal static bool AtRest(ProceduralHumanoidAnimator body, float stance, bool armsHeld)
        {
            return Mathf.Abs(body.CombatBlend - stance) < SettledBlend
                && (armsHeld || Mathf.Max(body.ArmTaken(true), body.ArmTaken(false)) < SettledBlend)
                && Mathf.Abs(body.ShotKick) < SettledBlend;
        }
    }
}
