using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// What a swing or shot reaches first: a person (with a zone) or a creature. Exactly one of
    /// <see cref="Human"/> and <see cref="Creature"/> is set.
    /// </summary>
    public readonly struct LivingTarget
    {
        public readonly HumanHealthController Human;
        public readonly ICreatureHealth Creature;
        public readonly BodyZone Zone;
        public readonly Vector3 HitPoint;

        /// <summary>The collider the ray hit: a person's zone collider, or the creature's body.</summary>
        public readonly Collider Collider;

        private LivingTarget(HumanHealthController human, ICreatureHealth creature, BodyZone zone, Vector3 hitPoint, Collider collider)
        {
            Human = human;
            Creature = creature;
            Zone = zone;
            HitPoint = hitPoint;
            Collider = collider;
        }

        public static LivingTarget ForHuman(HumanHealthController human, BodyZone zone, Vector3 hitPoint, Collider collider) =>
            new(human, null, zone, hitPoint, collider);

        public static LivingTarget ForCreature(ICreatureHealth creature, Vector3 hitPoint, Collider collider) =>
            new(null, creature, BodyZone.Chest, hitPoint, collider);
    }
}
