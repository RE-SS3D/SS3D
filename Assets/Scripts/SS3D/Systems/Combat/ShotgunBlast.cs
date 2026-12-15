using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// What the debug double-barrel shotgun's shot does on top of a gun's hit (design combat.md §3): the head, arm or leg it hits
    /// comes off whatever its wounds, any hit on a body gibs it one time in ten (<see cref="GibChance"/>), and every shot pushes
    /// the shooter back. Server only: <see cref="RangedShotResolver"/> calls it for the gun that carries it. The tuning is on the
    /// prefab.
    /// </summary>
    [RequireComponent(typeof(RangedWeaponItemExtension))]
    public sealed class ShotgunBlast : MonoBehaviour
    {
        [Tooltip("Share of hits on a body that gib it, from 0 (never) to 1 (always). Rolled on the server for every hit.")]
        [Range(0f, 1f)] [SerializeField] private float _gibChance = 0.1f;
        [Tooltip("A hit on a head, arm or leg takes it off, however hurt it was. The chest and groin only take the damage.")]
        [SerializeField] private bool _severs = true;
        [Tooltip("How fast each shot pushes the shooter back, in m/s; it dies away as a blast's shove does. 0 is none.")]
        [Range(0f, 6f)] [SerializeField] private float _shooterPush = 1.2f;

        public float GibChance => _gibChance;

        /// <summary>Server: the shot's push on its shooter, straight back from <paramref name="shot"/> along the deck.</summary>
        public void ServerPushShooter(HumanHealthController shooter, Vector3 shot)
        {
            shot.y = 0f;
            if (_shooterPush <= 0f || shooter == null || shot.sqrMagnitude < 0.0001f)
            {
                return;
            }

            HumanoidLivingController living = shooter.GetComponentInParent<HumanoidLivingController>();
            if (living != null)
            {
                living.ServerShove(-shot.normalized * _shooterPush);
            }
        }

        /// <summary>
        /// Server: after the hit's damage on <paramref name="target"/> at <paramref name="zone"/>, the gib roll, and failing that the
        /// zone coming off.
        /// </summary>
        public void ServerApplyHit(HumanHealthController target, BodyZone zone)
        {
            if (target == null)
            {
                return;
            }

            if (ShotgunBlastRules.RollsGib(Random.value, _gibChance) && HumanGibbing.TryServerGib(target, out _))
            {
                return;
            }

            if (_severs && ShotgunBlastRules.SeversZone(zone))
            {
                target.TrySeverZone(zone, force: true);
            }
        }
    }
}
