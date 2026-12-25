using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The held loops (kneel, wall work): whole-body, held while the state asks for one.
    /// <see cref="ActionPlayer.ApplyWholeBody"/> writes the loop over the body.
    /// </summary>
    internal sealed class LoopPlayer
    {
        private PreparedAction _loop;
        private ActionClip _clip;
        private float _loopTime;
        /// <summary>The blend, running evenly; <see cref="Weight"/> is it eased.</summary>
        private float _loopWeight;

        /// <summary>The held loop playing, or null.</summary>
        public PreparedAction Current => _loop;

        /// <summary>The playing loop's edited clip, or null: its arms go over the take's.</summary>
        public ActionClip Clip => _loop == null ? null : _clip;

        /// <summary>Seconds into the loop's cycle.</summary>
        public float Clock => _loopTime;

        /// <summary>How much of the body the held loop holds now (0 to 1).</summary>
        public float Weight => _loop == null ? 0f : ProceduralMath.SmoothStep(0f, 1f, _loopWeight);

        /// <summary>
        /// The held loop the state asks for (kneel, wall work): blends in over its blend time from whatever the body is doing,
        /// plays round and round, and blends back out when the state lets go, as the controller's loop transitions do.
        /// <paramref name="heldTime"/> (the viewer's timeline, else NaN) holds it at that moment of its cycle.
        /// </summary>
        public void Update(ProceduralFrame frame, float dt, float heldTime)
        {
            ProceduralCombatState state = frame.Combat;
            // The game holds a loop only while the body is on its feet in Locomotion, so a stagger lets go of it.
            string wanted = state.Staggered ? null
                : state.Kneeling ? LoopStateName(InteractionAnimation.Kneel)
                : state.WorkingAtWall ? LoopStateName(InteractionAnimation.WallWork)
                : null;
            HumanoidAction source = null;
            if (wanted != null && frame.ActionLibrary != null && frame.ActionLibrary.TryGet(wanted, out HumanoidAction found)
                && found.Keys.Count > 1 && found.Part == ActionBodyPart.Loop)
            {
                source = found;
            }

            if (source != null)
            {
                // As an action's: a clip with its own timing plays the take on it, and its arms go over the take's.
                _clip = frame.ActionLibrary.TryGetClip(wanted, out ActionClip clip) ? clip : null;
                source = _clip != null ? _clip.Timed(source) : source;
                if (_loop == null || _loop.Source != source)
                {
                    frame.Bones.Ensure(frame.Rig);
                    if (_loop == null || _loopWeight <= 0f)
                    {
                        _loopTime = 0f;
                    }

                    // The loops are not mirrored (the controller mirrors only the one-shots).
                    _loop = frame.Prepared.Prepare(frame, source, false);
                }

                _loopWeight = Mathf.MoveTowards(_loopWeight, 1f, dt / Mathf.Max(0.001f, source.BlendInSeconds));
            }
            else if (_loop != null)
            {
                _loopWeight = Mathf.MoveTowards(_loopWeight, 0f, dt / Mathf.Max(0.001f, _loop.Source.BlendOutSeconds));
                if (_loopWeight <= 0f)
                {
                    _loop = null;
                }
            }

            if (_loop == null)
            {
                return;
            }

            float length = Mathf.Max(0.001f, _loop.Source.Length);
            if (source != null && !float.IsNaN(heldTime))
            {
                _loopTime = Mathf.Clamp(heldTime, 0f, length);
                _loopWeight = 1f;
                return;
            }

            // The curve wraps its time into the cycle; keep the clock there so it never loses precision.
            float speed = _clip != null ? _clip.SpeedAt(_loopTime) : 1f;
            _loopTime = Mathf.Repeat(_loopTime + (dt * speed), length);
        }

        /// <summary>Drops the loop at once, without blending out: the next one the state asks for starts over.</summary>
        public void Drop()
        {
            _loop = null;
            _loopWeight = 0f;
        }

        private static string LoopStateName(int clip)
        {
            return InteractionAnimation.TryGetClip(clip, out InteractionAnimation.Clip entry) ? entry.StateName : null;
        }
    }
}
