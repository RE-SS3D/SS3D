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
        private float _loopTime;
        private float _loopWeight;

        /// <summary>The held loop playing, or null.</summary>
        public PreparedAction Current => _loop;

        /// <summary>Seconds into the loop's cycle.</summary>
        public float Clock => _loopTime;

        /// <summary>How much of the body the held loop holds now (0 to 1).</summary>
        public float Weight => _loop == null ? 0f : _loopWeight;

        /// <summary>
        /// The held loop the state asks for (kneel, wall work): blends in over its blend time from whatever the body is doing,
        /// plays round and round, and blends back out when the state lets go, as the controller's loop transitions do.
        /// </summary>
        public void Update(ProceduralFrame frame, float dt)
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

            if (_loop != null)
            {
                // The curve wraps its time into the cycle; keep the clock there so it never loses precision.
                _loopTime = Mathf.Repeat(_loopTime + dt, Mathf.Max(0.001f, _loop.Source.Length));
            }
        }

        private static string LoopStateName(int clip)
        {
            return InteractionAnimation.TryGetClip(clip, out InteractionAnimation.Clip entry) ? entry.StateName : null;
        }
    }
}
