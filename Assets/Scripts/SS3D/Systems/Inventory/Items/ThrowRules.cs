using SS3D.Core;
using UnityEngine;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// How far a held item can be thrown and the launch that lands it on a point
    /// (Documents/architecture/2026-11_humanoid-animation-pass.md, Decision 8). Weights are the
    /// <c>ItemSizeWeightTable</c> scale (about kilograms): light items carry about 10 m, heavy ones
    /// about 3 m, the heaviest are heaved <see cref="HeaveRange"/>, and above <see cref="MaxThrowableWeight"/> an item cannot be thrown.
    /// </summary>
    public static class ThrowRules
    {
        /// <summary>At or below this weight an item flies the full <see cref="LightRange"/>.</summary>
        public const float LightWeight = 0.5f;
        public const float LightRange = 10f;

        /// <summary>At this weight an item flies <see cref="HeavyRange"/>; range falls linearly in between.</summary>
        public const float HeavyWeight = 5f;
        public const float HeavyRange = 3f;

        /// <summary>Up to this weight (a hardsuit) an item still flies <see cref="HeavyRange"/>; above it, it is heaved less and less far.</summary>
        public const float HeaveWeight = 6f;

        /// <summary>The weight limit (a water jug is 19), and how far something that heavy goes.</summary>
        public const float MaxThrowableWeight = 20f;
        public const float HeaveRange = 2f;

        /// <summary>Horizontal speed the flight time is sized from, and its bounds, in seconds.</summary>
        public const float FlightSpeed = 8f;
        public const float MinFlightSeconds = 0.3f;
        public const float MaxFlightSeconds = 1.2f;

        /// <summary>Release point: above the shoulder and in front of the body, as in the clips' release frames.</summary>
        public const float ReleaseHeight = 1.6f;
        public const float ReleaseForward = 0.45f;
        public const float ReleaseSide = 0.15f;
        /// <summary>An underhand throw lets go low and further ahead.</summary>
        public const float UnderhandReleaseHeight = 0.85f;
        public const float UnderhandReleaseForward = 0.55f;

        public static bool IsThrowableWeight(float weight) => weight <= MaxThrowableWeight;

        /// <summary>Planar distance an item of <paramref name="weight"/> carries; 0 when it is too heavy to throw.</summary>
        public static float MaxRange(float weight)
        {
            if (!IsThrowableWeight(weight))
            {
                return 0f;
            }

            if (weight > HeaveWeight)
            {
                return Mathf.Lerp(HeavyRange, HeaveRange, Mathf.InverseLerp(HeaveWeight, MaxThrowableWeight, weight));
            }

            float t = Mathf.InverseLerp(LightWeight, HeavyWeight, weight);
            return Mathf.Lerp(LightRange, HeavyRange, t);
        }

        /// <summary>Whether <paramref name="item"/> is a grenade or a charge: lobbed, and it does its own thing where it lands.</summary>
        public static bool IsGrenade(Component item)
        {
            foreach (IThrowReleaseHandler handler in item.GetComponents<IThrowReleaseHandler>())
            {
                if (handler.UsesGrenadeThrow)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The item's own weight (times its stack) plus everything stored inside it.</summary>
        public static float ThrownWeight(Item item) => ItemWeight.WithContents(item);

        /// <summary>
        /// Where a throw aimed at <paramref name="target"/> lands. Within range it is the target itself;
        /// beyond it, the point at <paramref name="maxRange"/> along the same heading, at the thrower's
        /// feet height so it falls short onto the floor instead of hanging in the air. The target's height is kept
        /// within <see cref="MaxTargetHeightOffset"/> of the feet, and a non-finite target (a modified client's NaN)
        /// lands at the feet.
        /// </summary>
        public static Vector3 ClampToRange(Vector3 throwerFeet, Vector3 target, float maxRange, out bool clamped)
        {
            if (!RpcInput.IsFinite(target))
            {
                clamped = true;
                return throwerFeet;
            }

            float height = Mathf.Clamp(target.y, throwerFeet.y - MaxTargetHeightOffset, throwerFeet.y + MaxTargetHeightOffset);
            bool heightClamped = !Mathf.Approximately(height, target.y);
            target.y = height;

            Vector3 planar = target - throwerFeet;
            planar.y = 0f;
            float distance = planar.magnitude;
            clamped = distance > maxRange;
            if (!clamped)
            {
                clamped = heightClamped;
                return target;
            }

            Vector3 heading = distance > 0.0001f ? planar / distance : Vector3.forward;
            return throwerFeet + heading * maxRange;
        }

        /// <summary>A throw can't aim higher or lower than this from the thrower's feet: the station is one deck tall.</summary>
        public const float MaxTargetHeightOffset = StationBounds.CeilingHeight;

        public static float FlightSeconds(Vector3 origin, Vector3 target)
        {
            Vector3 planar = target - origin;
            planar.y = 0f;
            return Mathf.Clamp(planar.magnitude / FlightSpeed, MinFlightSeconds, MaxFlightSeconds);
        }

        /// <summary>Velocity that carries a body from <paramref name="origin"/> to <paramref name="target"/> in <paramref name="flightSeconds"/>.</summary>
        public static Vector3 LaunchVelocity(Vector3 origin, Vector3 target, Vector3 gravity, float flightSeconds)
        {
            float flight = Mathf.Max(0.01f, flightSeconds);
            return (target - origin) / flight - gravity * (0.5f * flight);
        }

        /// <summary>Release point for a thrower at <paramref name="throwerFeet"/> facing <paramref name="heading"/>.</summary>
        public static Vector3 ReleasePoint(Vector3 throwerFeet, Vector3 heading, bool leftHand, bool underhand = false)
        {
            heading.y = 0f;
            heading = heading.sqrMagnitude > 0.0001f ? heading.normalized : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, heading);
            return throwerFeet + Vector3.up * (underhand ? UnderhandReleaseHeight : ReleaseHeight)
                + heading * (underhand ? UnderhandReleaseForward : ReleaseForward)
                + right * (leftHand ? -ReleaseSide : ReleaseSide);
        }
    }

    /// <summary>
    /// On an item's components: how the item flies when thrown, for things that don't fly like a rock (flat paper
    /// barely leaves the hand, a paper plane glides). Read by the throw's range and the server's launch. The item
    /// cancels the gravity the flight leaves out while it's airborne (see <see cref="GravityScale"/>).
    /// </summary>
    public interface IThrowFlightModifier
    {
        /// <summary>Multiplies <see cref="ThrowRules.MaxRange"/>.</summary>
        float RangeMultiplier { get; }

        /// <summary>Multiplies <see cref="ThrowRules.FlightSeconds"/>: above 1 is a slower, floatier flight.</summary>
        float FlightTimeMultiplier { get; }

        /// <summary>The share of gravity the flight is planned with (1 = a normal arc).</summary>
        float GravityScale { get; }
    }

    /// <summary>The flight an item's <see cref="IThrowFlightModifier"/> asks for, or the plain one.</summary>
    public readonly struct ThrowFlight
    {
        public readonly float Range;
        public readonly float Time;
        public readonly float Gravity;

        private ThrowFlight(float range, float time, float gravity)
        {
            Range = range;
            Time = time;
            Gravity = gravity;
        }

        public static ThrowFlight For(Component item)
        {
            if (item != null && item.TryGetComponent(out IThrowFlightModifier modifier))
            {
                return new ThrowFlight(Mathf.Max(0f, modifier.RangeMultiplier), Mathf.Max(0.1f, modifier.FlightTimeMultiplier), Mathf.Clamp01(modifier.GravityScale));
            }

            return new ThrowFlight(1f, 1f, 1f);
        }
    }

    /// <summary>
    /// On an item's components: told when it is thrown, and which clip throws it. The server calls
    /// <see cref="ServerOnThrown"/> right after the launch (the minibomb arms here), with the thrower's ckey (null if none).
    /// </summary>
    public interface IThrowReleaseHandler
    {
        /// <summary>True to throw with the grenade lob instead of the overhand throw.</summary>
        bool UsesGrenadeThrow { get; }

        void ServerOnThrown(string throwerCkey);
    }

    /// <summary>
    /// On an item's components: told on the server when it hits someone in flight. Loose items and bodies don't collide in
    /// physics, so there is no <c>OnCollisionEnter</c> for that hit. The item has bounced off already, and may delete itself.
    /// </summary>
    public interface IThrownHitHandler
    {
        /// <param name="body">The person or creature it hit: the object at the root of their body.</param>
        /// <param name="speed">How fast it was going, m/s.</param>
        void ServerOnHitBody(GameObject body, float speed);
    }
}
