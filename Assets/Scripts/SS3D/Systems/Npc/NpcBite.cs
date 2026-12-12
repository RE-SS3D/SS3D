using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Health;
using SS3D.Utils;
using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// Server: a creature's bite (npcs.md §5). A short wind-up clients see as a lunge, then the hit, if the target is still
    /// within reach and nothing solid is between: a window stops it. Through the same path as a knife, so armour, shock
    /// and bleeding apply. The same lunge bites a door or window in the way (<see cref="NpcObstacles"/>).
    /// </summary>
    public sealed class NpcBite
    {
        /// <summary>Where on a person a bite is measured to, and aimed at for the line of sight.</summary>
        private const float TargetChestHeight = 1.1f;

        /// <summary>A walker on the floor looks from this high (m), so its line of sight doesn't skim the floor.</summary>
        private const float MinEyeHeight = 0.2f;

        /// <summary>From the middle of the tile beside it to the middle of the door's, with slack for the server's trail.</summary>
        private const float ObstacleReach = 1.5f;

        private readonly NpcProfile _profile;
        private readonly Transform _self;
        private readonly System.Random _random;

        private float _readyAt;
        private float _landsAt = float.PositiveInfinity;
        private int _targetId = -1;
        private bool _onObstacle;
        private Vector2Int _obstacle;

        public NpcBite(NpcProfile profile, Transform self, int seed)
        {
            _profile = profile;
            _self = self;
            _random = new System.Random(seed);
        }

        public bool IsWindingUp => _targetId >= 0 || _onObstacle;

        /// <summary>Starts a bite when the brain wants one and the cooldown allows. Returns whether it started (clients lunge).</summary>
        public bool TryStart(in NpcIntent intent, float now)
        {
            if (!intent.WantsBite || IsWindingUp || now < _readyAt)
            {
                return false;
            }

            _targetId = intent.TargetId;
            _landsAt = now + _profile.BiteWindup;
            _readyAt = now + _profile.BiteCooldown;
            return true;
        }

        /// <summary>Starts a bite at the door or window in <paramref name="cell"/>, every <see cref="NpcObstacles.BiteSeconds"/>.</summary>
        public bool TryStartOnObstacle(Vector2Int cell, float now)
        {
            if (IsWindingUp || now < _readyAt)
            {
                return false;
            }

            _onObstacle = true;
            _obstacle = cell;
            _landsAt = now + _profile.BiteWindup;
            _readyAt = now + NpcObstacles.BiteSeconds;
            return true;
        }

        public void Cancel()
        {
            _targetId = -1;
            _onObstacle = false;
            _landsAt = float.PositiveInfinity;
        }

        /// <summary>Lands a bite whose wind-up is over.</summary>
        public NpcBiteResult Step(float now, NpcActor self, NpcNavigator navigator)
        {
            if (!IsWindingUp || now < _landsAt)
            {
                return NpcBiteResult.None;
            }

            int id = _targetId;
            bool onObstacle = _onObstacle;
            Vector2Int obstacle = _obstacle;
            Cancel();
            if (onObstacle)
            {
                if (!InReach(navigator.ToWorld(obstacle), ObstacleReach))
                {
                    return NpcBiteResult.None;
                }

                return NpcObstacles.TryBite(navigator, obstacle) ? NpcBiteResult.Obstacle : NpcBiteResult.Refused;
            }

            if (!NpcPerception.TryFindValid(id, out HumanHealthController target) || !InReach(target))
            {
                return NpcBiteResult.None;
            }

            target.ServerNoteHitFrom(_self.position);
            bool downed = target.Snapshot.State == HealthState.Downed;
            MeleeHitInteraction.ServerApplyLivingHit(WeaponFor(_profile.Bite), target,
                NpcBiteZones.Pick(_profile.BiteZones, _random.NextDouble(), downed));
            self.ServerNoteBite(target);
            return NpcBiteResult.Person;
        }

        private static MeleeWeaponProfile WeaponFor(NpcBiteKind kind) => kind switch
        {
            NpcBiteKind.Rat => MeleeWeaponProfile.RatBite,
            _ => MeleeWeaponProfile.CarpBite,
        };

        private bool InReach(Vector3 point, float reach)
        {
            float dx = point.x - _self.position.x;
            float dz = point.z - _self.position.z;
            return (dx * dx) + (dz * dz) <= reach * reach;
        }

        private bool InReach(HumanHealthController target)
        {
            // The server's copy of a running client trails it a little: BiteReach carries that slack (entities map).
            Vector3 from = _self.position;
            from.y = Mathf.Max(from.y, MinEyeHeight);
            Vector3 root = target.transform.position;
            if (!InReach(root, _profile.BiteReach))
            {
                return false;
            }

            Vector3 chest = root + (Vector3.up * Mathf.Min(TargetChestHeight, from.y));
            return LineOfSight.HasLineOfSightInto(from, chest, LayerMask.GetMask("Default", "Walls"));
        }
    }

    public enum NpcBiteResult : byte
    {
        /// <summary>No bite landed this step.</summary>
        None = 0,
        Person = 1,
        Obstacle = 2,

        /// <summary>It bit at something it can't hurt (indestructible, or gone): stop trying.</summary>
        Refused = 3,
    }
}
