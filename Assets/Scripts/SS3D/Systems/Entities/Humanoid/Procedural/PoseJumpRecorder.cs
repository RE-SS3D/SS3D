#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Watches a game body while playing in the Editor and logs each jump of its pose (<see cref="PoseJumpDetector"/>) with what it was
    /// doing (<see cref="PoseJumpRecord"/>), so jumps nobody staged are caught too (the owner, 2026-12-24). It says nothing in the
    /// console: <c>SS3D → Animation → Summarize Pose Jumps</c> reads the log. Runs after everything that poses the body, and before the
    /// bob and the shock's jitter, which shake it on purpose.
    /// </summary>
    [DefaultExecutionOrder(90)]
    internal sealed class PoseJumpRecorder : MonoBehaviour
    {
        private const int FramesBefore = 12;
        private const int FramesAfter = 6;

        /// <summary>One thing going wrong logs once, not at each of its frames, seconds.</summary>
        private const float QuietSeconds = 0.5f;

        private readonly PoseJumpDetector _detector = new();
        private readonly Queue<PoseJumpRecord.Frame> _recent = new();
        private readonly Queue<float[]> _spare = new();
        private ProceduralHumanoidAnimator _body;
        private PoseJumpRecord _record;
        private PoseJumpRecord.Doing _lastDoing;
        private float _unposedSeconds;
        private float _quietUntil;
        private int _framesLeft;

        public void Watch(ProceduralHumanoidAnimator body) => _body = body;

        /// <summary>Reads the pose this frame shows, <paramref name="frameSeconds"/> after the last frame.</summary>
        internal void Step(float frameSeconds)
        {
            _unposedSeconds += frameSeconds;
            if (_body == null || _body.Rig == null || !_body.enabled || _body.FloorPhase == ProceduralFloorPhase.Ragdolled)
            {
                Finish();
                _detector.Forget();
                _unposedSeconds = 0f;
                return;
            }

            // Between full poses a distant body shows its last one: the time runs on to the next.
            if (_body.HeldPoseThisFrame)
            {
                return;
            }

            float seconds = _unposedSeconds;
            _unposedSeconds = 0f;
            bool jumped = _detector.Step(_body.Rig, seconds, PoseJumpDetector.Strikes(_body));
            PoseJumpRecord.Doing doing = ReadDoing();
            Remember(seconds);
            if (_record != null)
            {
                _record.Frames.Add(CopyOf(seconds));
                if (--_framesLeft <= 0)
                {
                    Finish();
                }
            }
            else if (jumped && Time.time >= _quietUntil)
            {
                Begin(doing);
            }

            _lastDoing = doing;
        }

        private void LateUpdate() => Step(Time.deltaTime);

        private void OnDisable() => Finish();

        private void Begin(PoseJumpRecord.Doing doing)
        {
            _quietUntil = Time.time + QuietSeconds;
            _framesLeft = FramesAfter;
            _record = new PoseJumpRecord
            {
                Clock = DateTime.Now.ToString("HH:mm:ss"),
                Body = name,
                Scene = gameObject.scene.name,
                Before = _lastDoing,
                At = doing,
                JumpFrame = _recent.Count - 1,
            };
            foreach (PoseJumpRecord.Frame frame in _recent)
            {
                _record.Frames.Add(new PoseJumpRecord.Frame { Seconds = frame.Seconds, Jumps = (float[])frame.Jumps.Clone() });
            }

            List<int> order = new();
            for (int i = 0; i < PoseJumpDetector.Points.Length; i++)
            {
                if (_detector.Shares[i] > 0.5f)
                {
                    order.Add(i);
                }
            }

            order.Sort((a, b) => _detector.Shares[b].CompareTo(_detector.Shares[a]));
            foreach (int i in order)
            {
                _record.Points.Add(PoseJumpDetector.Points[i].Name);
                _record.Jumps.Add(_detector.Jumps[i]);
            }
        }

        private void Finish()
        {
            _record?.Append();
            _record = null;
        }

        /// <summary>Keeps this frame among the last few, reusing the one that drops out.</summary>
        private void Remember(float seconds)
        {
            while (_recent.Count >= FramesBefore)
            {
                _spare.Enqueue(_recent.Dequeue().Jumps);
            }

            float[] jumps = _spare.Count > 0 ? _spare.Dequeue() : new float[PoseJumpDetector.Points.Length];
            Array.Copy(_detector.Jumps, jumps, jumps.Length);
            _recent.Enqueue(new PoseJumpRecord.Frame { Seconds = seconds, Jumps = jumps });
        }

        private PoseJumpRecord.Frame CopyOf(float seconds) => new() { Seconds = seconds, Jumps = (float[])_detector.Jumps.Clone() };

        private PoseJumpRecord.Doing ReadDoing()
        {
            ProceduralBodyState state = _body.BodyState;
            ProceduralCombatState combat = _body.Combat;
            return new PoseJumpRecord.Doing
            {
                Stance = _body.StanceName,
                Mode = NameOf(combat.Mode),
                Action = _body.ActionName != null && PoseJumpDetector.Shoves(_body.ActionKind, combat) ? InteractionAnimation.ShoveActionName : _body.ActionName,
                ActionTime = _body.ActionTime,
                ActionWeight = _body.ActionWeight,
                Loop = _body.LoopName,
                Floor = NameOf(_body.FloorPhase),
                Seated = state.Seated,
                Floating = state.Floating,
                Dragged = state.Dragged,
                HasAim = combat.HasAimPoint,
                HasGun = combat.Muzzle != null,
                Limp = _body.Limp,
                Speed = state.IntendedVelocity.magnitude,
                Interval = _body.UpdateInterval,
            };
        }

        /// <summary>An enum value's name, without the garbage of asking for it each frame.</summary>
        private static string NameOf<T>(T value)
            where T : struct, Enum => Names<T>.Of(value);

        private static class Names<T>
            where T : struct, Enum
        {
            private static readonly Dictionary<T, string> Known = Build();

            public static string Of(T value) => Known.TryGetValue(value, out string known) ? known : string.Empty;

            private static Dictionary<T, string> Build()
            {
                Dictionary<T, string> names = new();
                foreach (T value in (T[])Enum.GetValues(typeof(T)))
                {
                    names[value] = value.ToString();
                }

                return names;
            }
        }
    }
}
#endif
