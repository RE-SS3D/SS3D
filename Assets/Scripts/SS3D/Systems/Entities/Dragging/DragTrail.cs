using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Dragging
{
    /// <summary>
    /// The way the dragger walked, for furniture on the rope (<see cref="RopeDrag"/>): it heads straight for the dragger while
    /// nothing is between them, and else for the latest point of their walk it can reach, so it comes round a corner
    /// behind them instead of being pulled into the wall. All of it is planar.
    /// </summary>
    public sealed class DragTrail
    {
        /// <summary>A point every so many metres walked.</summary>
        public const float Spacing = 0.2f;

        /// <summary>This close to a point it is there, and heads for the one after it.</summary>
        public const float Near = 0.25f;

        /// <summary>A dragger who moves further than this in one frame was put there: the walk before it leads nowhere.</summary>
        private const float Jump = 1f;

        /// <summary>Well past <see cref="DragRules.BreakDistance"/>, where the drag snags.</summary>
        private const int Most = 24;

        private readonly List<Vector3> _points = new(Most);

        /// <summary>A new drag: from the target straight to the dragger.</summary>
        public void Begin(Vector3 target, Vector3 dragger)
        {
            _points.Clear();
            _points.Add(target);
            _points.Add(dragger);
        }

        /// <summary>Takes the dragger's place this frame.</summary>
        public void Watch(Vector3 dragger)
        {
            float walked = _points.Count > 0 ? Planar(_points[_points.Count - 1], dragger) : float.MaxValue;
            if (walked < Spacing)
            {
                return;
            }

            if (walked > Jump)
            {
                _points.Clear();
            }
            else if (_points.Count == Most)
            {
                _points.RemoveAt(0);
            }

            _points.Add(dragger);
        }

        /// <summary>
        /// Where a target at <paramref name="from"/> heads: the dragger, or the latest point of their walk that is
        /// <paramref name="open"/> from there. <paramref name="length"/> is how far that way it is to the dragger, m.
        /// </summary>
        public Vector3 Next(Vector3 from, Vector3 dragger, Func<Vector3, bool> open, out float length)
        {
            length = Planar(from, dragger);
            if (open(dragger))
            {
                return dragger;
            }

            Vector3 after = dragger;
            float rest = 0f;
            for (int i = _points.Count - 1; i >= 0; i--)
            {
                float leg = Planar(_points[i], after);
                float away = Planar(from, _points[i]);
                if (away <= Near)
                {
                    length = Planar(from, after) + rest;
                    return after;
                }

                rest += leg;
                after = _points[i];
                if (open(after))
                {
                    length = away + rest;
                    return after;
                }
            }

            return dragger;
        }

        private static float Planar(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
    }
}
