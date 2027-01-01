using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The seven emote gestures as curves over time (comms.md §5a), which <see cref="HumanoidEmoteGesture"/> lays over whatever
    /// the body is doing. Each starts and ends at nothing. Pure, so tests can hold them to what a body can do.
    /// </summary>
    public static class EmoteGestureCurves
    {
        /// <summary>The upper arm's and the forearm's share of the arm, about, for a place reckoned by way of the elbow.</summary>
        private const float UpperArm = 0.455f;
        private const float Forearm = 0.545f;

        private const float WaveSwingDegrees = 20f;
        private const float WaveLeanDegrees = 19f;
        private const float WaveHz = 2f;
        private const float WaveHandLag = 0.7f;
        private const float ClapHz = 3f;
        private const float ClapTouching = 0.06f;
        private const float ClapApart = 0.3f;
        private const float BowDegrees = 40f;
        private const float NodDegrees = 22f;
        private const float ShakeDegrees = 26f;
        private const float ShrugLiftDegrees = 20f;

        /// <summary>How long the gesture lasts, in and out included, seconds.</summary>
        public static float Seconds(EmoteGesture gesture) => gesture switch
        {
            EmoteGesture.Wave => 2.2f,
            EmoteGesture.Salute => 1.8f,
            EmoteGesture.Clap => 2f,
            EmoteGesture.Bow => 1.8f,
            EmoteGesture.Nod => 1f,
            EmoteGesture.Shake => 1.2f,
            EmoteGesture.Shrug => 1.3f,
            _ => 0f,
        };

        public static EmotePose At(EmoteGesture gesture, float time)
        {
            float length = Seconds(gesture);
            if (time <= 0f || time >= length)
            {
                return default;
            }

            return gesture switch
            {
                EmoteGesture.Wave => new EmotePose
                {
                    Weight = Envelope(time, length, 0.3f, 0.4f), Arms = EmoteArmUse.One, Arm = Wave(time - 0.2f),
                },
                EmoteGesture.Salute => new EmotePose { Weight = Envelope(time, length, 0.3f, 0.4f), Arms = EmoteArmUse.One, Arm = Salute() },
                EmoteGesture.Clap => new EmotePose
                {
                    Weight = Envelope(time, length, 0.25f, 0.35f), Arms = EmoteArmUse.Both, Arm = Clap(time),
                },
                EmoteGesture.Bow => new EmotePose { Weight = Envelope(time, length, 0.55f, 0.55f), Bow = BowDegrees, HeadPitch = 8f },
                // Down and back up, twice.
                EmoteGesture.Nod => new EmotePose
                {
                    Weight = 1f, HeadPitch = NodDegrees * 0.5f * (1f - Mathf.Cos(2f * Turns(time, length))),
                },
                EmoteGesture.Shake => new EmotePose
                {
                    Weight = Envelope(time, length, 0.15f, 0.25f), HeadYaw = ShakeDegrees * Mathf.Sin(2f * Turns(time, length)),
                },
                EmoteGesture.Shrug => new EmotePose
                {
                    Weight = Envelope(time, length, 0.25f, 0.35f), ShoulderLift = ShrugLiftDegrees, HeadRoll = 7f,
                    Arms = EmoteArmUse.Both, Arm = Shrug(),
                },
                _ => default,
            };
        }

        /// <summary>The upper arm out and a little forward, the forearm up beside the head and swinging, the hand a beat behind it.</summary>
        private static EmoteArmPose Wave(float time)
        {
            Vector3 elbow = new Vector3(0.8f, -0.2f, 0.45f).normalized;
            float swing = 2f * Mathf.PI * WaveHz * time;
            Vector3 forearm = Raised(WaveLeanDegrees + (WaveSwingDegrees * Mathf.Sin(swing)));
            Vector3 fingers = Raised(WaveLeanDegrees + (WaveSwingDegrees * 1.4f * Mathf.Sin(swing - WaveHandLag)));
            return new EmoteArmPose(EmoteAnchor.Shoulder, (elbow * UpperArm) + (forearm * Forearm), elbow, fingers, Vector3.forward);
        }

        /// <summary>Straight up, tipped <paramref name="outward"/> degrees to the arm's side and a touch forward.</summary>
        private static Vector3 Raised(float outward)
        {
            float radians = outward * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(radians), Mathf.Cos(radians), 0.12f).normalized;
        }

        /// <summary>The flat hand to the brow, palm down, the elbow out at the shoulder's height.</summary>
        private static EmoteArmPose Salute() => new(EmoteAnchor.Brow, new Vector3(0.075f, 0.115f, 0.1f), new Vector3(1f, -0.2f, 0.1f),
            new Vector3(-0.72f, 0.6f, 0.3f), new Vector3(-0.5f, -0.75f, 0.3f));

        /// <summary>Palms meeting in front of the chest, quick together and slower apart.</summary>
        private static EmoteArmPose Clap(float time)
        {
            float apart = Mathf.Pow(Mathf.Abs(Mathf.Sin(Mathf.PI * ClapHz * time)), 0.7f);
            return new EmoteArmPose(EmoteAnchor.Chest, new Vector3(Mathf.Lerp(ClapTouching, ClapApart, apart), -0.2f, 0.62f),
                new Vector3(0.7f, -1f, -0.2f), new Vector3(-0.1f, 0.6f, 0.8f), Vector3.left);
        }

        /// <summary>The forearms out in front, palms up: nothing in them, nothing to say.</summary>
        private static EmoteArmPose Shrug()
        {
            Vector3 elbow = new Vector3(0.25f, -1f, -0.05f).normalized * UpperArm;
            Vector3 forearm = new Vector3(0.75f, 0.1f, 0.65f).normalized;
            return new EmoteArmPose(EmoteAnchor.Shoulder, elbow + (forearm * Forearm), new Vector3(0.1f, -1f, -0.5f),
                new Vector3(0.85f, -0.05f, 0.5f), new Vector3(0.1f, 1f, 0.1f));
        }

        /// <summary>Eases in over the first <paramref name="rise"/> seconds and out over the last <paramref name="fall"/>.</summary>
        private static float Envelope(float time, float length, float rise, float fall) =>
            Mathf.SmoothStep(0f, 1f, Mathf.Min(time / rise, (length - time) / fall));

        /// <summary>One full turn over the gesture, radians.</summary>
        private static float Turns(float time, float length) => 2f * Mathf.PI * time / length;
    }
}
