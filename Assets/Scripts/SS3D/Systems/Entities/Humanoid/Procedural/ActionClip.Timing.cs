using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The clip's own timing: its length, marks and blends, and a time map onto its take (clip time to take time, straight between
    /// its points), so the rest of the body follows a stretch of the clip sped up or slowed down. A clip without timing (converted
    /// before it had any) plays on the take's.
    /// </summary>
    public sealed partial class ActionClip
    {
        [SerializeField] private bool _timed;
        [SerializeField] private float _length;
        [SerializeField] private float _blendInSeconds;
        [SerializeField] private float _blendOutStart;
        [SerializeField] private float _blendOutSeconds;
        [SerializeField] private List<ActionMark> _marks = new();
        // (clip time, take time), in order: the take plays at the clip's time through these.
        [SerializeField] private List<Vector2> _warp = new();

        [NonSerialized] private int _timingVersion;
        [NonSerialized] private HumanoidAction _timedSource;
        [NonSerialized] private HumanoidAction _timedTake;
        [NonSerialized] private int _timedVersion;

        /// <summary>The clip has its own timing (every clip converted since clips had it).</summary>
        public bool HasTiming => _timed && _length > 0f;

        public float Length => _length;

        public float BlendInSeconds => _blendInSeconds;

        public float BlendOutStart => _blendOutStart;

        public float BlendOutSeconds => _blendOutSeconds;

        public IReadOnlyList<ActionMark> Marks => _marks;

        /// <summary>The time map's points (clip time, take time).</summary>
        public IReadOnlyList<Vector2> Warp => _warp;

        /// <summary>The timing changed (with every edit of it): the timed take is made again.</summary>
        public void TouchTiming()
        {
            _timingVersion++;
            Touch();
        }

        /// <summary>Starts the clip on <paramref name="take"/>'s timing, the time map straight through.</summary>
        public void TakeTiming(HumanoidAction take)
        {
            _timed = true;
            _length = take.Length;
            _blendInSeconds = take.BlendInSeconds;
            _blendOutStart = take.BlendOutStart;
            _blendOutSeconds = take.BlendOutSeconds;
            _marks = new List<ActionMark>(take.Marks);
            _warp = new List<Vector2> { Vector2.zero, new(take.Length, take.Length) };
            TouchTiming();
        }

        /// <summary>The take's time shown at <paramref name="clipTime"/>.</summary>
        public float TakeTime(float clipTime) => Map(_warp, clipTime, false);

        /// <summary>The clip's time at which the take shows <paramref name="takeTime"/>.</summary>
        public float ClipTime(float takeTime) => Map(_warp, takeTime, true);

        /// <summary>
        /// <paramref name="take"/> on the clip's timing: its keys moved through the time map, the clip's length, marks and blends.
        /// The take itself while the clip has no timing. Made again only when the timing changes.
        /// </summary>
        public HumanoidAction Timed(HumanoidAction take)
        {
            if (!HasTiming || take == null)
            {
                return take;
            }

            if (_timedTake != null && _timedSource == take && _timedVersion == _timingVersion)
            {
                return _timedTake;
            }

            List<ActionKey> keys = new(take.Keys.Count);
            foreach (ActionKey key in take.Keys)
            {
                keys.Add(new ActionKey { Time = ClipTime(key.Time), HipsPosition = key.HipsPosition, HipsRotation = key.HipsRotation, Rotations = key.Rotations });
            }

            string[] bones = new string[take.BoneNames.Count];
            for (int b = 0; b < bones.Length; b++)
            {
                bones[b] = take.BoneNames[b];
            }

            _timedTake = new HumanoidAction(take.Name, _length, take.Part, _blendInSeconds, _blendOutStart, _blendOutSeconds, bones, _marks, keys);
            _timedSource = take;
            _timedVersion = _timingVersion;
            return _timedTake;
        }

        /// <summary>Moves mark <paramref name="index"/> to <paramref name="time"/>, within the clip.</summary>
        public void SetMark(int index, float time)
        {
            if (index < 0 || index >= _marks.Count)
            {
                return;
            }

            _marks[index] = new ActionMark(_marks[index].Name, Mathf.Clamp(time, 0f, _length));
            TouchTiming();
        }

        /// <summary>The blends: in over <paramref name="blendIn"/>, out from <paramref name="outStart"/> over <paramref name="outSeconds"/>.</summary>
        public void SetBlends(float blendIn, float outStart, float outSeconds)
        {
            _blendInSeconds = Mathf.Clamp(blendIn, 0f, _length);
            _blendOutStart = Mathf.Clamp(outStart, 0f, _length);
            _blendOutSeconds = Mathf.Max(0f, outSeconds);
            TouchTiming();
        }

        /// <summary>
        /// Plays the whole clip in <paramref name="length"/> seconds: every key, mark, blend and speed point scales with it, and the
        /// take's body follows through the time map. Shorter is faster, longer slower; the motion keeps its shape.
        /// </summary>
        public void Rescale(float length)
        {
            if (!HasTiming)
            {
                return;
            }

            float factor = Mathf.Max(length, 0.05f) / _length;
            for (int i = 0; i < _warp.Count; i++)
            {
                _warp[i] = new Vector2(_warp[i].x * factor, _warp[i].y);
            }

            foreach (ActionClipArm arm in _arms)
            {
                foreach (ActionClipKey key in arm.Keys)
                {
                    key.Time *= factor;
                }
            }

            for (int i = 0; i < _marks.Count; i++)
            {
                _marks[i] = new ActionMark(_marks[i].Name, _marks[i].Time * factor);
            }

            for (int i = 0; i < _speed.Count; i++)
            {
                _speed[i] = new Vector2(_speed[i].x * factor, _speed[i].y);
            }

            _blendInSeconds *= factor;
            _blendOutStart *= factor;
            _blendOutSeconds *= factor;
            _length *= factor;
            TouchTiming();
        }

        /// <summary>
        /// This clip as <paramref name="name"/>'s, on <paramref name="take"/> (another action's): the same arms, length, blends and
        /// speed, the take's marks (its impact mark, a strike, release or contact, where this clip's is), and the take's body timed
        /// so its impact lands on that mark too.
        /// </summary>
        public ActionClip CopyFor(string name, HumanoidAction take)
        {
            List<ActionClipArm> arms = new(_arms.Count);
            foreach (ActionClipArm arm in _arms)
            {
                arms.Add(arm.Clone());
            }

            ActionClip copy = new(name, arms);
            copy.CopyTimingFrom(this);
            if (!HasTiming || take == null || take.Length <= 0f)
            {
                return copy;
            }

            bool hasImpact = TryGetImpact(_marks, out ActionMark impact);
            bool takeHasImpact = TryGetImpact(take.Marks, out ActionMark takeImpact);
            copy._marks.Clear();
            foreach (ActionMark mark in take.Marks)
            {
                float time = hasImpact && takeHasImpact && mark.Name == takeImpact.Name ? impact.Time : mark.Time * (_length / take.Length);
                copy._marks.Add(new ActionMark(mark.Name, Mathf.Clamp(time, 0f, _length)));
            }

            copy._warp.Clear();
            copy._warp.Add(Vector2.zero);
            if (hasImpact && takeHasImpact && impact.Time > 0f && impact.Time < _length && takeImpact.Time > 0f && takeImpact.Time < take.Length)
            {
                copy._warp.Add(new Vector2(impact.Time, takeImpact.Time));
            }

            copy._warp.Add(new Vector2(_length, take.Length));
            copy.TouchTiming();
            return copy;
        }

        /// <summary>The action's impact mark, as the player times it: a swing's strike, a throw's release, an interaction's contact.</summary>
        private static bool TryGetImpact(IReadOnlyList<ActionMark> marks, out ActionMark impact)
        {
            foreach (string name in new[] { HumanoidAction.StrikeMark, HumanoidAction.ReleaseMark, HumanoidAction.ContactMark })
            {
                foreach (ActionMark mark in marks)
                {
                    if (mark.Name == name)
                    {
                        impact = mark;
                        return true;
                    }
                }
            }

            impact = default;
            return false;
        }

        /// <summary>
        /// Plays the stretch from <paramref name="from"/> to <paramref name="to"/> in <paramref name="factor"/> times its time (0.5 twice
        /// as fast, 2 half as fast): the keys, marks and blend-out inside it close up or spread out, everything after moves with
        /// its end, and the take's body follows through the time map.
        /// </summary>
        public void Retime(float from, float to, float factor)
        {
            if (!HasTiming || to <= from || factor <= 0f)
            {
                return;
            }

            InsertWarp(from);
            InsertWarp(to);
            for (int i = 0; i < _warp.Count; i++)
            {
                _warp[i] = new Vector2(Stretch(_warp[i].x, from, to, factor), _warp[i].y);
            }

            foreach (ActionClipArm arm in _arms)
            {
                foreach (ActionClipKey key in arm.Keys)
                {
                    key.Time = Stretch(key.Time, from, to, factor);
                }
            }

            for (int i = 0; i < _marks.Count; i++)
            {
                _marks[i] = new ActionMark(_marks[i].Name, Stretch(_marks[i].Time, from, to, factor));
            }

            _blendOutStart = Stretch(_blendOutStart, from, to, factor);
            _length = Stretch(_length, from, to, factor);
            StretchSpeed(from, to, factor);
            TouchTiming();
        }

        /// <summary><paramref name="time"/> after the stretch from <paramref name="from"/> to <paramref name="to"/> takes <paramref name="factor"/> times its time.</summary>
        public static float Stretch(float time, float from, float to, float factor)
        {
            if (time <= from)
            {
                return time;
            }

            return time <= to ? from + ((time - from) * factor) : time + ((to - from) * (factor - 1f));
        }

        private void InsertWarp(float clipTime)
        {
            int index = 0;
            while (index < _warp.Count && _warp[index].x < clipTime - 1e-5f)
            {
                index++;
            }

            if (index < _warp.Count && Mathf.Abs(_warp[index].x - clipTime) <= 1e-5f)
            {
                return;
            }

            _warp.Insert(index, new Vector2(clipTime, TakeTime(clipTime)));
        }

        private void CopyTimingFrom(ActionClip other)
        {
            _timed = other._timed;
            _length = other._length;
            _blendInSeconds = other._blendInSeconds;
            _blendOutStart = other._blendOutStart;
            _blendOutSeconds = other._blendOutSeconds;
            _marks = new List<ActionMark>(other._marks);
            _warp = new List<Vector2>(other._warp);
            _speed = new List<Vector2>(other._speed);
        }

        /// <summary>A point's other coordinate on the piecewise-straight map through <paramref name="points"/> (held flat past its ends).</summary>
        private static float Map(List<Vector2> points, float value, bool inverse)
        {
            if (points == null || points.Count == 0)
            {
                return value;
            }

            float In(Vector2 p) => inverse ? p.y : p.x;
            float Out(Vector2 p) => inverse ? p.x : p.y;
            if (value <= In(points[0]))
            {
                return Out(points[0]) + (value - In(points[0]));
            }

            for (int i = 1; i < points.Count; i++)
            {
                Vector2 a = points[i - 1];
                Vector2 b = points[i];
                if (value <= In(b))
                {
                    float span = In(b) - In(a);
                    return span > 1e-6f ? Mathf.Lerp(Out(a), Out(b), (value - In(a)) / span) : Out(b);
                }
            }

            return Out(points[points.Count - 1]) + (value - In(points[points.Count - 1]));
        }
    }
}
