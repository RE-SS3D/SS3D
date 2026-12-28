using SS3D.Systems.Health;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// Fighting from the floor (health.md §4 Downed): nothing is swung (the owner, 2026-12-25); a one-handed weapon still works with a very wide cone; a weapon that
    /// needs both hands does not fire at all.
    /// </summary>
    public static class DownedFireRules
    {
        public static bool MayFire(HealthSnapshot shooter, bool requiresBothHands) => !shooter.IsDowned || !requiresBothHands;

        /// <summary>Whether a body in this state can hit or shove anything: not Downed.</summary>
        public static bool MayStrike(HealthSnapshot attacker) => !attacker.IsDowned;

        public static float SpreadMultiplier(HealthSnapshot shooter) =>
            shooter.IsDowned ? HealthConstants.DownedSpreadMultiplier : 1f;

        /// <summary>The cone of a shooter in this state, from the gun's own: wider from the floor, and wider still drunk.</summary>
        public static float Spread(float weaponDegrees, HealthSnapshot shooter) =>
            (weaponDegrees * SpreadMultiplier(shooter)) + Drunkenness.SpreadDegrees(shooter.Drunk);
    }
}
