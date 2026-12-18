using UnityEngine;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// Pure helpers for blast presentation intensity (EditMode-tested).
    /// </summary>
    public static class BlastVfxFalloff
    {
        public const float ReferenceYield = 120f;

        /// <summary>
        /// 1 at distance ≤ <paramref name="fullRange"/>, 0 at ≥ <paramref name="maxRange"/>, linear between.
        /// </summary>
        public static float DistanceAttenuation(float distance, float fullRange, float maxRange)
        {
            if (maxRange <= fullRange)
                return distance <= fullRange ? 1f : 0f;

            if (distance <= fullRange)
                return 1f;

            if (distance >= maxRange)
                return 0f;

            return 1f - (distance - fullRange) / (maxRange - fullRange);
        }

        /// <summary>Yield at and below which <see cref="Violence"/> is 1: X4's single detonation event.</summary>
        public const float ViolentYield = 300f;

        /// <summary>Cap on <see cref="Violence"/>; the Syndicate bomb (600) sits at it.</summary>
        public const float MaxViolence = 2f;

        /// <summary>
        /// Extra punch for blasts bigger than any charge, past where <see cref="YieldScale"/> stops growing: 1 up to
        /// <see cref="ViolentYield"/>, then in proportion, capped at <see cref="MaxViolence"/>. It stretches the shake,
        /// the flash and their reach, and swells the fireball.
        /// </summary>
        public static float Violence(float yield) => Mathf.Clamp(yield / ViolentYield, 1f, MaxViolence);

        /// <summary>
        /// A blast reaching this many tiles is devastating (/tg/ <c>devastation_range</c> &gt; 0): the delamination and
        /// the Syndicate bomb, not the charges. It is felt across the station.
        /// </summary>
        public const float DevastatingReach = 8f;

        /// <summary>Tiles a far shake reaches per tile of the blast's reach (/tg/ <c>far_dist</c> = heavy × 15 + devastation × 20).</summary>
        public const float FarReachPerTile = 20f;

        /// <summary>The far shake's share of the near shake (/tg/ <c>FAR_SHAKE_CAP</c> 1.5 of <c>NEAR_SHAKE_CAP</c> 5).</summary>
        public const float FarShakeShare = 0.3f;

        /// <summary>
        /// A devastating blast's shake within its far reach: the near shake in full. /tg/ caps its far shake at 30%, but a
        /// camera shaking in 3D reads smaller than /tg/'s screen shake, and a delamination must rock the station (owner,
        /// 2026-12-14).
        /// </summary>
        public const float DevastatingShakeShare = 1f;

        /// <summary>A devastating blast's shake past its far reach, anywhere on the station (/tg/ <c>quake_factor / 4</c>).</summary>
        public const float QuakeShakeShare = 0.5f;

        /// <summary>The least a devastating blast's shake lasts, near or far: it fades out over this long.</summary>
        public const float DevastatingShakeSeconds = 2.5f;

        public static bool IsDevastating(float reach) => reach >= DevastatingReach;

        /// <summary>
        /// /tg/ <c>shake_the_room</c> past the near shake: the share of a near shake felt <paramref name="distance"/> tiles
        /// from a blast reaching <paramref name="reach"/> tiles. Within the far reach it falls off as /tg/'s
        /// <c>sqrt(near / (distance + 1))</c>, or holds at <see cref="DevastatingShakeShare"/> for a devastating blast;
        /// past it only a devastating blast is felt, as the station quaking.
        /// </summary>
        public static float FarShake(float distance, float reach)
        {
            if (reach <= 0f)
                return 0f;

            bool devastating = IsDevastating(reach);
            if (distance < reach * FarReachPerTile)
                return devastating ? DevastatingShakeShare : FarShakeShare * Mathf.Min(1f, Mathf.Sqrt(reach / (distance + 1f)));

            return devastating ? QuakeShakeShare : 0f;
        }

        /// <summary>Scales presentation from yield relative to a reference grenade-sized blast.</summary>
        public static float YieldScale(float yield, float referenceYield = ReferenceYield)
        {
            if (referenceYield <= 0f)
                return 1f;

            return Mathf.Clamp(yield / referenceYield, 0.35f, 2.5f);
        }
    }
}
