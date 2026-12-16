using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The clip's speed curve: how fast the whole action plays at each moment of it, straight between its points and flat past its
    /// ends (none: at its own speed). <see cref="ActionPlayer"/> runs the action's clock at this rate, so the keys, marks and blends
    /// stay where they are on the clip's time and only take longer or shorter to reach.
    /// </summary>
    public sealed partial class ActionClip
    {
        public const float MinSpeed = 0.25f;
        public const float MaxSpeed = 4f;

        // (clip time, speed), in time order.
        [SerializeField] private List<Vector2> _speed = new();

        /// <summary>The curve's points, (clip time, speed), in time order.</summary>
        public IReadOnlyList<Vector2> Speed => _speed;

        /// <summary>How fast the clip plays at <paramref name="time"/>: 1 is its own speed.</summary>
        public float SpeedAt(float time)
        {
            if (_speed == null || _speed.Count == 0)
            {
                return 1f;
            }

            if (time <= _speed[0].x)
            {
                return _speed[0].y;
            }

            for (int i = 1; i < _speed.Count; i++)
            {
                Vector2 a = _speed[i - 1];
                Vector2 b = _speed[i];
                if (time <= b.x)
                {
                    float span = b.x - a.x;
                    return span > 1e-6f ? Mathf.Lerp(a.y, b.y, (time - a.x) / span) : b.y;
                }
            }

            return _speed[_speed.Count - 1].y;
        }

        /// <summary>How long the clip takes to play through its curve, seconds (its own length with no curve).</summary>
        public float PlayedLength(float length)
        {
            if (_speed == null || _speed.Count == 0 || length <= 0f)
            {
                return length;
            }

            const int steps = 200;
            float step = length / steps;
            float seconds = 0f;
            for (int i = 0; i < steps; i++)
            {
                seconds += step / Mathf.Max(MinSpeed, SpeedAt((i + 0.5f) * step));
            }

            return seconds;
        }

        /// <summary>Adds a point on the curve at <paramref name="time"/>; returns its index.</summary>
        public int AddSpeedPoint(float time, float speed)
        {
            _speed.Add(new Vector2(Mathf.Max(0f, time), Mathf.Clamp(speed, MinSpeed, MaxSpeed)));
            return SortSpeed(_speed.Count - 1);
        }

        /// <summary>Moves point <paramref name="index"/>; returns its index once the points are back in time order.</summary>
        public int SetSpeedPoint(int index, float time, float speed)
        {
            if (index < 0 || index >= _speed.Count)
            {
                return -1;
            }

            _speed[index] = new Vector2(Mathf.Max(0f, time), Mathf.Clamp(speed, MinSpeed, MaxSpeed));
            return SortSpeed(index);
        }

        public void RemoveSpeedPoint(int index)
        {
            if (index >= 0 && index < _speed.Count)
            {
                _speed.RemoveAt(index);
                Touch();
            }
        }

        /// <summary>Back to the clip's own speed all through.</summary>
        public void ClearSpeed()
        {
            _speed.Clear();
            Touch();
        }

        private int SortSpeed(int index)
        {
            Vector2 moved = _speed[index];
            _speed.RemoveAt(index);
            int at = 0;
            while (at < _speed.Count && _speed[at].x <= moved.x)
            {
                at++;
            }

            _speed.Insert(at, moved);
            Touch();
            return at;
        }

        private void StretchSpeed(float from, float to, float factor)
        {
            for (int i = 0; i < _speed.Count; i++)
            {
                _speed[i] = new Vector2(Stretch(_speed[i].x, from, to, factor), _speed[i].y);
            }
        }
    }
}
