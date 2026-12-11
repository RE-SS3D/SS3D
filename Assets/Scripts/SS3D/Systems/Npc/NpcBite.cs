using SS3D.Core;
using SS3D.Systems.ActionMessages;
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
    /// and bleeding apply.
    /// </summary>
    public sealed class NpcBite
    {
        /// <summary>Where on a person a bite is measured to, and aimed at for the line of sight.</summary>
        private const float TargetChestHeight = 1.1f;

        private readonly NpcProfile _profile;
        private readonly Transform _self;
        private readonly System.Random _random;

        private float _readyAt;
        private float _landsAt = float.PositiveInfinity;
        private int _targetId = -1;

        public NpcBite(NpcProfile profile, Transform self, int seed)
        {
            _profile = profile;
            _self = self;
            _random = new System.Random(seed);
        }

        public bool IsWindingUp => _targetId >= 0;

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

        public void Cancel()
        {
            _targetId = -1;
            _landsAt = float.PositiveInfinity;
        }

        /// <summary>Lands a bite whose wind-up is over. Returns whether it hit someone.</summary>
        public bool Step(float now, NpcActor self)
        {
            if (!IsWindingUp || now < _landsAt)
            {
                return false;
            }

            int id = _targetId;
            Cancel();
            if (!NpcPerception.TryFindValid(id, out HumanHealthController target) || !InReach(target))
            {
                return false;
            }

            target.ServerNoteHitFrom(_self.position);
            MeleeHitInteraction.ServerApplyLivingHit(MeleeWeaponProfile.CarpBite, target, NpcBiteZones.Pick(_random.NextDouble()));
            if (SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Narrate(ActionMessageKeys.CarpBiteFelt, null, target.NetworkObject, null, ActionVisibility.TargetOnly);
            }

            self.LogBite(target);
            return true;
        }

        private bool InReach(HumanHealthController target)
        {
            // The server's copy of a running client trails it a little: BiteReach carries that slack (entities map).
            Vector3 from = _self.position;
            Vector3 root = target.transform.position;
            float dx = root.x - from.x;
            float dz = root.z - from.z;
            if ((dx * dx) + (dz * dz) > _profile.BiteReach * _profile.BiteReach)
            {
                return false;
            }

            Vector3 chest = root + (Vector3.up * Mathf.Min(TargetChestHeight, from.y));
            return LineOfSight.HasLineOfSightInto(from, chest, LayerMask.GetMask("Default", "Walls"));
        }
    }
}
