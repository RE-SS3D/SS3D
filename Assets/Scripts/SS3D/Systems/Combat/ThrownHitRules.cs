using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// What a thrown item does to the body it hits (combat.md §3): a little brute, a jolt, a push and a thud, all by its
    /// weight. Pure, so EditMode tests can check it.
    /// </summary>
    public static class ThrownHitRules
    {
        /// <summary>A flinch event's windup for a thrown item: the first code past a blow's and the touches'.</summary>
        public const byte FlinchCode = TouchCode.End;

        /// <summary>The lightest items there are (a pen): the smallest jolt and no push.</summary>
        public const float LightestWeight = 0.1f;

        /// <summary>
        /// The brute of the heaviest throw: a punch's, and short of a bruise (combat.md §3, "a nuisance and a distraction"). /tg/
        /// gives each item its own <c>throwforce</c>, 0 for a pen and 13 for a toolbox; here the weight says it.
        /// </summary>
        public const float MostBrute = 8f;

        /// <summary>The heaviest throw pushes by this share of a shove: between a shot's tenth and a melee blow's third.</summary>
        public const float MostShoveShare = 0.2f;

        /// <summary>What the steps of a push may add to its length, and the ticks before its first one, seconds.</summary>
        private const float PushSlack = 1.2f;
        private const float PushDelay = 0.1f;

        private const float QuietestVolume = 0.35f;
        private const float LoudestVolume = 0.8f;

        /// <summary>How much of its speed an item keeps when it bounces off someone: it drops at their feet.</summary>
        private const float Bounce = 0.2f;

        /// <summary>Blunt brute before armor, in whole points: none for a pen, 5 for a toolbox.</summary>
        public static float Brute(float weight) => Mathf.Round(MostBrute * Heft(weight));

        /// <summary>The flinch, 0 to 3: a pen is a twitch, a toolbox makes them stumble.</summary>
        public static byte FlinchStrength(float weight) => (byte)Mathf.RoundToInt(3f * Heft(weight));

        /// <summary>The push away from the throw, as a share of a shove's.</summary>
        public static float ShoveShare(float weight) => MostShoveShare * Heft(weight);

        /// <summary>How far a push of <paramref name="speed"/> m/s, dying away by <paramref name="decay"/> a second, can move a body at the most.</summary>
        public static float PushMetres(float speed, float decay) => Mathf.Max(0f, speed - BodyPushStep.ShoveRestSpeed) / decay * PushSlack;

        /// <summary>How long that push goes on.</summary>
        public static float PushSeconds(float speed, float decay) =>
            PushDelay + (Mathf.Log(Mathf.Max(1f, speed / BodyPushStep.ShoveRestSpeed)) / decay);

        /// <summary>
        /// How much of <paramref name="moved"/> the push did: what went <paramref name="way"/>, its direction, up to the metres it
        /// has <paramref name="left"/>. The rest is the body's own.
        /// </summary>
        public static float AlongPush(Vector3 moved, Vector3 way, float left) => Mathf.Clamp(Vector3.Dot(moved, way), 0f, left);

        public static float Volume(float weight) => Mathf.Lerp(QuietestVolume, LoudestVolume, Heft(weight));

        /// <summary>
        /// An item's velocity after it hits someone: back off the surface it met, slowly, and never upward, so that it falls
        /// where they stand. <paramref name="normal"/> points out of the body.
        /// </summary>
        public static Vector3 Rebound(Vector3 velocity, Vector3 normal)
        {
            normal.y = 0f;
            Vector3 flat = new(velocity.x, 0f, velocity.z);
            // A hit from straight above, or one that started inside them, has no side to bounce off: back the way it came.
            normal = normal.sqrMagnitude > 1e-4f ? normal.normalized : -flat.normalized;
            Vector3 back = Vector3.Dot(flat, normal) < 0f ? Vector3.Reflect(flat, normal) : flat;
            return (back * Bounce) + (Vector3.up * Mathf.Min(0f, velocity.y * Bounce));
        }

        /// <summary>
        /// 0 for the lightest items, 1 from <see cref="ThrowRules.HeavyWeight"/> up. Most tools weigh a kilogram or two, so it
        /// rises fast at first: a toolbox is well past the middle.
        /// </summary>
        private static float Heft(float weight) => Mathf.Sqrt(Mathf.InverseLerp(LightestWeight, ThrowRules.HeavyWeight, weight));
    }
}
