using System;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The motion a floor blend carries on from the pose it starts from (the owner, 2026-12-08: "the going to downed animation
    /// is very rough"). The pose the body showed over its last two frames gives each bone's turning speed and the hips' speed.
    /// A blend from that pose plays it on, slowing by half every <see cref="ProceduralBodySettings.FloorCarryHalfLife"/>,
    /// instead of freezing it: a body that goes down mid-stride swings on into the blend rather than stopping dead first.
    /// </summary>
    internal sealed class PoseCarry
    {
        /// <summary>The fastest a bone's carried turn goes, radians a second (a snap in the last frame is not motion to carry).</summary>
        internal const float MaxTurnSpeed = 2f * Mathf.PI;

        /// <summary>The fastest the hips' carried move goes in root space, metres a second.</summary>
        internal const float MaxHipsSpeed = 2f;

        private Quaternion[] _recent;
        private Quaternion[] _older;
        private Vector3 _recentHips;
        private Vector3 _olderHips;
        private Quaternion _recentHipsRotation = Quaternion.identity;
        private Quaternion _olderHipsRotation = Quaternion.identity;
        private float _recentDt;
        private float _pairDt;
        private int _seen;

        private Vector3[] _turn;
        private Vector3 _hipsVelocity;
        private Vector3 _hipsTurn;
        private bool _carrying;
        private float _time;
        private float _carried;

        /// <summary>Seconds of the start's motion played on so far (its speed times this is how far it has carried).</summary>
        internal float Carried => _carrying ? _carried : 0f;

        /// <summary>
        /// Each frame before the pose is built: keeps the pose the body showed last frame (<paramref name="pose"/>, the hips in root
        /// space) and the one before it. <paramref name="dt"/> is this frame's time, the time to the pose it will show.
        /// </summary>
        public void Observe(Quaternion[] pose, Vector3 hips, Quaternion hipsRotation, float dt)
        {
            if (_recent == null || _recent.Length != pose.Length)
            {
                _recent = new Quaternion[pose.Length];
                _older = new Quaternion[pose.Length];
                _turn = new Vector3[pose.Length];
                _seen = 0;
            }

            (_older, _recent) = (_recent, _older);
            Array.Copy(pose, _recent, pose.Length);
            _olderHips = _recentHips;
            _olderHipsRotation = _recentHipsRotation;
            _recentHips = hips;
            _recentHipsRotation = hipsRotation;
            _pairDt = _recentDt;
            _recentDt = dt;
            _seen = Mathf.Min(_seen + 1, 2);
        }

        /// <summary>Nothing shown to carry from (no pose yet): the next blend starts still.</summary>
        public void Forget() => _seen = 0;

        /// <summary>A blend starts from the pose the body showed last: carry the motion it had then.</summary>
        public void Begin()
        {
            _time = 0f;
            _carried = 0f;
            _carrying = _seen >= 2 && _pairDt > 1e-4f;
            if (!_carrying)
            {
                return;
            }

            float perSecond = 1f / _pairDt;
            for (int b = 0; b < _turn.Length; b++)
            {
                _turn[b] = Vector3.ClampMagnitude(TurnBetween(_older[b], _recent[b]) * perSecond, MaxTurnSpeed);
            }

            _hipsVelocity = Vector3.ClampMagnitude((_recentHips - _olderHips) * perSecond, MaxHipsSpeed);
            _hipsTurn = Vector3.ClampMagnitude(TurnBetween(_olderHipsRotation, _recentHipsRotation) * perSecond, MaxTurnSpeed);
        }

        /// <summary>
        /// Runs the carry on by <paramref name="dt"/>: the motion slows by half every <paramref name="halfLife"/> seconds, so it
        /// carries <paramref name="halfLife"/> / ln 2 seconds' worth at most. A half-life of 0 carries nothing.
        /// </summary>
        public void Advance(float dt, float halfLife)
        {
            _time += dt;
            if (halfLife <= 0f)
            {
                _carried = 0f;
                return;
            }

            float slowing = 0.6931472f / halfLife;
            _carried = (1f - Mathf.Exp(-slowing * _time)) / slowing;
        }

        /// <summary>
        /// <paramref name="from"/> (the pose the blend started from) played on by the carried motion, into <paramref name="into"/>,
        /// and the hips (root space) with it.
        /// </summary>
        public void PlayOn(Quaternion[] from, Quaternion[] into, ref Vector3 hips, ref Quaternion hipsRotation)
        {
            float carried = Carried;
            if (carried <= 0f || _turn.Length != from.Length)
            {
                Array.Copy(from, into, from.Length);
                return;
            }

            for (int b = 0; b < from.Length; b++)
            {
                into[b] = Turn(_turn[b] * carried) * from[b];
            }

            hips += _hipsVelocity * carried;
            hipsRotation = Turn(_hipsTurn * carried) * hipsRotation;
        }

        /// <summary>The turn from <paramref name="from"/> to <paramref name="to"/> (applied before <paramref name="from"/>), as axis times radians.</summary>
        internal static Vector3 TurnBetween(Quaternion from, Quaternion to)
        {
            Quaternion delta = to * Quaternion.Inverse(from);
            if (delta.w < 0f)
            {
                delta = new Quaternion(-delta.x, -delta.y, -delta.z, -delta.w);
            }

            Vector3 axis = new(delta.x, delta.y, delta.z);
            float sine = axis.magnitude;
            if (sine < 1e-7f)
            {
                return axis * 2f;
            }

            return axis * (2f * Mathf.Atan2(sine, delta.w) / sine);
        }

        /// <summary>The turn of <paramref name="axisRadians"/> (axis times radians).</summary>
        internal static Quaternion Turn(Vector3 axisRadians)
        {
            float radians = axisRadians.magnitude;
            return radians < 1e-7f ? Quaternion.identity : Quaternion.AngleAxis(radians * Mathf.Rad2Deg, axisRadians / radians);
        }
    }
}
