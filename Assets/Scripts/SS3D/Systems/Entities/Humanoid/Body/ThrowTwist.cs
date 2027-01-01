using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// The Animator body's throw twist: while its Upper Body plays a throw or a reach, the spine and chest turn toward the target by
    /// whatever the body's facing leaves. The game's body (<see cref="HumanoidIkController"/>) and the animation viewer's twin both
    /// run this one.
    /// </summary>
    internal sealed class ThrowTwist
    {
        /// <summary>The Upper Body states that turn the torso: both throws, and the reaches with their returns.</summary>
        internal static readonly int[] StateHashes = BuildStateHashes();

        private float _blend;

        /// <summary>The twist this frame, degrees.</summary>
        internal float Applied { get; private set; }

        /// <summary>Turns <paramref name="spine"/> and <paramref name="chest"/> on top of what the Animator posed; without them the twist lets go.</summary>
        internal void Apply(in Tuning tuning, Transform spine, Transform chest, float bodyYaw, float targetYaw, bool twisting, float dt)
        {
            _blend = Mathf.MoveTowards(_blend, twisting ? 1f : 0f, dt * tuning.BlendRate);
            if (_blend <= 0.001f || spine == null || chest == null)
            {
                Applied = 0f;
                return;
            }

            float target = Mathf.Clamp(Mathf.DeltaAngle(bodyYaw, targetYaw), -tuning.MaxTwist, tuning.MaxTwist) * _blend;
            Applied = Mathf.Lerp(Applied, target, 1f - Mathf.Exp(-tuning.Smoothing * dt));
            spine.rotation = Quaternion.AngleAxis(Applied * tuning.SpineShare, Vector3.up) * spine.rotation;
            chest.rotation = Quaternion.AngleAxis(Applied * (1f - tuning.SpineShare), Vector3.up) * chest.rotation;
        }

        private static int[] BuildStateHashes()
        {
            List<int> hashes = new();
            foreach (ThrowAnimation.Clip clip in ThrowAnimation.Variants)
            {
                hashes.Add(Animator.StringToHash(clip.StateName));
            }

            foreach (InteractionAnimation.Clip clip in InteractionAnimation.All)
            {
                if (!clip.FullBody)
                {
                    hashes.Add(Animator.StringToHash(clip.StateName));
                    if (clip.HasReturn)
                    {
                        hashes.Add(Animator.StringToHash(clip.ReturnStateName));
                    }
                }
            }

            return hashes.ToArray();
        }

        /// <summary>How far and how fast it twists, from the Human prefab.</summary>
        internal readonly struct Tuning
        {
            internal Tuning(float maxTwist, float spineShare, float blendRate, float smoothing)
            {
                MaxTwist = maxTwist;
                SpineShare = spineShare;
                BlendRate = blendRate;
                Smoothing = smoothing;
            }

            /// <summary>Largest twist, degrees.</summary>
            internal float MaxTwist { get; }

            /// <summary>The spine's share; the chest takes the rest.</summary>
            internal float SpineShare { get; }

            internal float BlendRate { get; }

            internal float Smoothing { get; }
        }
    }
}
