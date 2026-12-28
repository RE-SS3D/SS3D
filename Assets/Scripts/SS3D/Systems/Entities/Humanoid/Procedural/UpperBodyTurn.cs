using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// How the upper body turns ahead of the hips into a turn. The spine, the chest and the head each turn in the world
    /// toward the root's facing plus their share of the lead, each quicker than the one below it and never faster than its
    /// own turn rate: the head goes first, the chest follows, and nothing whips round when the input flips.
    /// </summary>
    public sealed class UpperBodyTurn
    {
        private Segment _spine;
        private Segment _chest;
        private Segment _head;
        private bool _started;

        /// <summary>How far the spine is turned from the root's facing, degrees (positive right).</summary>
        public float Spine { get; private set; }
        public float Chest { get; private set; }
        /// <summary>Between the chest and the head.</summary>
        public float Neck { get; private set; }
        public float Head { get; private set; }

        /// <summary>Every segment faces where the root does (the first frame, a teleport).</summary>
        public void Reset(float rootYaw)
        {
            _spine = _chest = _head = new Segment { World = rootYaw };
            Spine = Chest = Neck = Head = 0f;
            _started = true;
        }

        /// <summary>The moving grid under the body turned it by <paramref name="degrees"/>: every segment turns with it.</summary>
        public void Carry(float degrees)
        {
            _spine.World += degrees;
            _chest.World += degrees;
            _head.World += degrees;
        }

        /// <summary>
        /// Advances one frame toward <paramref name="lead"/> degrees ahead of <paramref name="rootYaw"/> (where the body
        /// means to face, from its facing).
        /// </summary>
        public void Step(float rootYaw, float lead, ProceduralBodySettings settings, float dt)
        {
            if (!_started)
            {
                Reset(rootYaw);
            }

            lead = Mathf.Clamp(lead, -settings.MaxTurnLead, settings.MaxTurnLead);
            Spine = _spine.Step(rootYaw, lead * settings.TurnLeadSpine, settings.SpineTurnSeconds, settings.SpineTurnRate, settings.MaxTurnLead, dt);
            Chest = _chest.Step(rootYaw, lead * settings.TurnLeadChest, settings.ChestTurnSeconds, settings.ChestTurnRate, settings.MaxTurnLead, dt);
            Head = _head.Step(rootYaw, lead * settings.TurnLeadHead, settings.HeadTurnSeconds, settings.HeadTurnRate, settings.MaxTurnLead, dt);
            Neck = Mathf.Lerp(Chest, Head, settings.TurnLeadNeckShare);
        }

        private struct Segment
        {
            public float World;
            private float _speed;

            public float Step(float rootYaw, float lead, float seconds, float maxRate, float limit, float dt)
            {
                World = Mathf.SmoothDampAngle(World, rootYaw + lead, ref _speed, Mathf.Max(0.01f, seconds), maxRate, dt);
                float relative = Mathf.DeltaAngle(rootYaw, World);
                float kept = Mathf.Clamp(relative, -limit, limit);
                if (!Mathf.Approximately(kept, relative))
                {
                    World = rootYaw + kept;
                }

                return kept;
            }
        }
    }
}
