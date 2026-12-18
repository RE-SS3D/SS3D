using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>A point on a clip's speed curve, and how the speed goes on to the next point (the keys' timing curves).</summary>
    [Serializable]
    public struct ActionClipSpeedPoint
    {
        public float Time;
        public float Speed;
        public ActionClipEase Ease;
        public Vector4 Handles;

        public ActionClipSpeedPoint(float time, float speed, ActionClipEase ease = ActionClipEase.Smooth, Vector4 handles = default)
        {
            Time = time;
            Speed = speed;
            Ease = ease;
            Handles = handles;
        }
    }

    /// <summary>
    /// The clip's speed curve: how fast the whole action plays at each moment of it, from point to point by each point's timing
    /// curve (<see cref="ActionClipEasing"/>, straight by default) and flat past its ends (none: at its own speed).
    /// <see cref="ActionPlayer"/> runs the action's clock at this rate, so the keys, marks and blends stay where they are on the
    /// clip's time and only take longer or shorter to reach.
    /// </summary>
    public sealed partial class ActionClip
    {
        public const float MinSpeed = 0.25f;
        public const float MaxSpeed = 4f;

        // In time order.
        [SerializeField] private List<ActionClipSpeedPoint> _speed = new();

        /// <summary>The curve's points, in time order.</summary>
        public IReadOnlyList<ActionClipSpeedPoint> Speed => _speed;

        /// <summary>How fast the clip plays at <paramref name="time"/>: 1 is its own speed.</summary>
        public float SpeedAt(float time)
        {
            if (_speed == null || _speed.Count == 0)
            {
                return 1f;
            }

            if (time <= _speed[0].Time)
            {
                return _speed[0].Speed;
            }

            for (int i = 1; i < _speed.Count; i++)
            {
                ActionClipSpeedPoint a = _speed[i - 1];
                ActionClipSpeedPoint b = _speed[i];
                if (time <= b.Time)
                {
                    float span = b.Time - a.Time;
                    float speed = span > 1e-6f ? Mathf.LerpUnclamped(a.Speed, b.Speed, ActionClipEasing.Apply(a.Ease, a.Handles, (time - a.Time) / span)) : b.Speed;
                    return Mathf.Clamp(speed, MinSpeed, MaxSpeed);
                }
            }

            return _speed[_speed.Count - 1].Speed;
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
            _speed.Add(new ActionClipSpeedPoint(Mathf.Max(0f, time), Mathf.Clamp(speed, MinSpeed, MaxSpeed)));
            return SortSpeed(_speed.Count - 1);
        }

        /// <summary>Moves point <paramref name="index"/> (its timing curve kept); returns its index once the points are back in time order.</summary>
        public int SetSpeedPoint(int index, float time, float speed)
        {
            if (index < 0 || index >= _speed.Count)
            {
                return -1;
            }

            ActionClipSpeedPoint point = _speed[index];
            point.Time = Mathf.Max(0f, time);
            point.Speed = Mathf.Clamp(speed, MinSpeed, MaxSpeed);
            _speed[index] = point;
            return SortSpeed(index);
        }

        /// <summary>The speed goes from point <paramref name="index"/> to the next by <paramref name="ease"/> (CUSTOM: <paramref name="handles"/>).</summary>
        public void SetSpeedEase(int index, ActionClipEase ease, Vector4 handles)
        {
            if (index < 0 || index >= _speed.Count)
            {
                return;
            }

            ActionClipSpeedPoint point = _speed[index];
            point.Ease = ease;
            point.Handles = ease == ActionClipEase.Custom ? ActionClipEasing.Clamped(handles) : Vector4.zero;
            _speed[index] = point;
            Touch();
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
            ActionClipSpeedPoint moved = _speed[index];
            _speed.RemoveAt(index);
            int at = 0;
            while (at < _speed.Count && _speed[at].Time <= moved.Time)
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
                ActionClipSpeedPoint point = _speed[i];
                point.Time = Stretch(point.Time, from, to, factor);
                _speed[i] = point;
            }
        }

        private void ScaleSpeed(float factor)
        {
            for (int i = 0; i < _speed.Count; i++)
            {
                ActionClipSpeedPoint point = _speed[i];
                point.Time *= factor;
                _speed[i] = point;
            }
        }
    }
}
