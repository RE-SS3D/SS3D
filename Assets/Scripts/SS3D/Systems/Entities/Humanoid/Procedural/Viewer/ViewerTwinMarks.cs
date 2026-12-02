using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>Watches the twin for its action's strike, release or contact, which the timing check compares.</summary>
    internal sealed class ViewerTwinMarks
    {
        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerTwinMarks(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        private int _twinTimedState;
        private int _twinTimedLayer = ViewerTwin.UpperBodyLayer;
        private float _twinTimedMark;
        private bool _twinTimingReach;
        private float _twinReachLastWeight;
        private float _twinReachPeakAt;

        /// <summary>When the twin started the watched action.</summary>
        internal float ActionStart { get; private set; } = float.NegativeInfinity;

        /// <summary>When the twin passed its mark (negative infinity before it does).</summary>
        internal float MarkCrossed { get; private set; } = float.NegativeInfinity;

        /// <summary>The longest frame since the timing check last cleared it.</summary>
        internal float LargestFrame { get; set; }

        /// <summary>
        /// Starts watching for the twin's <paramref name="stateHash"/> on <paramref name="layer"/> to pass
        /// <paramref name="markNormalized"/> (its strike, release or contact).
        /// </summary>
        internal void TimeAction(int stateHash, float markNormalized, int layer = ViewerTwin.UpperBodyLayer)
        {
            _twinTimingReach = false;
            _twinTimedState = stateHash;
            _twinTimedLayer = layer;
            _twinTimedMark = markNormalized;
            // The Animator advances a whole frame on the frame its trigger is consumed.
            ActionStart = Time.time - Time.deltaTime;
            MarkCrossed = float.NegativeInfinity;
        }

        /// <summary>Starts watching the twin's reach (<c>HumanoidReachIk</c>, which starts its clock this frame) for its hand's arrival.</summary>
        internal void TimeReach()
        {
            _twinTimedState = 0;
            _twinTimingReach = true;
            _twinReachLastWeight = 0f;
            _twinReachPeakAt = float.NegativeInfinity;
            ActionStart = Time.time;
            MarkCrossed = float.NegativeInfinity;
        }

        /// <summary>After the Animator has run: notes when the twin's action passes its strike, release or contact frame.</summary>
        internal void Track()
        {
            LargestFrame = Mathf.Max(LargestFrame, Time.deltaTime);
            if (_twinTimingReach && _viewer.Twin.Reach != null)
            {
                // The hand arrives where the reach's weight peaks: the frame nearest it, seen once the weight falls again.
                float weight = _viewer.Twin.Reach.Weight;
                if (weight > _twinReachLastWeight)
                {
                    _twinReachPeakAt = Time.time;
                }
                else if (weight < _twinReachLastWeight && _twinReachLastWeight > 0.5f)
                {
                    MarkCrossed = _twinReachPeakAt;
                    _twinTimingReach = false;
                }

                _twinReachLastWeight = weight;
                return;
            }

            int layer = _twinTimedLayer;
            if (_twinTimedState == 0 || _viewer.Twin.Animator == null || _viewer.Twin.Animator.layerCount <= layer)
            {
                return;
            }

            AnimatorStateInfo state = _viewer.Twin.Animator.IsInTransition(layer)
                ? _viewer.Twin.Animator.GetNextAnimatorStateInfo(layer)
                : _viewer.Twin.Animator.GetCurrentAnimatorStateInfo(layer);
            if (state.shortNameHash != _twinTimedState)
            {
                state = _viewer.Twin.Animator.GetCurrentAnimatorStateInfo(layer);
            }

            if (state.shortNameHash == _twinTimedState && state.normalizedTime >= _twinTimedMark)
            {
                MarkCrossed = Time.time;
                _twinTimedState = 0;
            }
        }
    }
}
