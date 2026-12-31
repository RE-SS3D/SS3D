using System.Collections.Generic;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;
using SS3D.Systems.Npc;
using UnityEngine;

namespace SS3D.Systems.Bots
{
    /// <summary>
    /// Server: a moving MULEbot and the people in its way (/tg/ <c>mulebot_movement.dm</c>). It waits for someone standing there
    /// (<see cref="NpcMover"/>) and slows down for someone lying there. With its obstacle detection wire cut it knocks the
    /// first over and drives over the second.
    /// </summary>
    [RequireComponent(typeof(NpcMover), typeof(MuleControls))]
    public sealed class MuleTraffic : NetworkActor
    {
        public const float KnockdownSeconds = 8f;

        /// <summary>It is this careful (/tg/ <c>careful_driving</c>) for this long after it met someone lying down.</summary>
        private const float CarefulPace = 0.6f;
        private const float CarefulSeconds = 5f;

        private const float BumpDistance = 0.8f;
        private const float OverDistance = 0.55f;
        private const float MovingSpeed = 0.2f;

        private const float MinCrush = 5f;
        private const float MaxCrush = 15f;

        private readonly HashSet<HumanoidLivingController> _met = new();
        private NpcMover _mover;
        private MuleControls _controls;
        private float _carefulUntil;

        /// <summary>What driving over someone does to a part of them, of what it rolls: twice for the head and chest, half for a limb.</summary>
        public static float CrushShare(BodyZone zone) => zone switch
        {
            BodyZone.Head or BodyZone.Chest => 2f,
            BodyZone.Groin => 0f,
            _ => 0.5f,
        };

        protected override void OnAwake()
        {
            base.OnAwake();
            _mover = GetComponent<NpcMover>();
            _controls = GetComponent<MuleControls>();
        }

        private void FixedUpdate()
        {
            if (!IsServerInitialized || !_controls.IsWhole)
            {
                return;
            }

            bool avoids = _controls.ServerAvoidsPeople();
            _mover.IgnoresPeople = !avoids;
            _mover.SpeedScale = _controls.ServerPace() * (Time.time < _carefulUntil ? CarefulPace : 1f);
            Vector3 velocity = _mover.Velocity;
            velocity.y = 0f;
            if (velocity.magnitude < MovingSpeed)
            {
                return;
            }

            Vector3 way = velocity.normalized;
            foreach (HumanoidLivingController person in BodySoftContact.Bodies)
            {
                if (person == null)
                {
                    continue;
                }

                Vector3 off = person.transform.position - transform.position;
                float height = Mathf.Abs(off.y);
                off.y = 0f;
                float distance = off.magnitude;
                if (height > 1f || distance > BumpDistance * 1.5f)
                {
                    _met.Remove(person);
                }
                else if (person.StandsForContact)
                {
                    if (!avoids && distance < BumpDistance && Vector3.Dot(off, way) > 0f)
                    {
                        KnockOver(person);
                    }
                }
                else if (!_met.Contains(person) && (avoids ? distance < BumpDistance && Vector3.Dot(off, way) > 0f : distance < OverDistance))
                {
                    _met.Add(person);
                    if (avoids)
                    {
                        _carefulUntil = Time.time + CarefulSeconds;
                        Say(ActionMessageKeys.MuleSlows, null, person);
                    }
                    else
                    {
                        DriveOver(person);
                    }
                }
            }
        }

        private void KnockOver(HumanoidLivingController person)
        {
            Ragdoll ragdoll = person.GetComponentInChildren<Ragdoll>();
            if (ragdoll == null || ragdoll.Presentation == BodyPresentationState.Dead)
            {
                return;
            }

            // It lands in front of the wheels: down now, driven over when it gets there.
            ragdoll.ServerKnockdownAtLeast(KnockdownSeconds, transform.position);
            Say(ActionMessageKeys.MuleKnocks, ActionMessageKeys.MuleKnocksFelt, person);
        }

        private void DriveOver(HumanoidLivingController person)
        {
            HumanHealthController health = person.GetComponentInChildren<HumanHealthController>();
            if (health == null)
            {
                return;
            }

            float crush = Random.Range(MinCrush, MaxCrush);
            foreach (BodyZone zone in (BodyZone[])System.Enum.GetValues(typeof(BodyZone)))
            {
                float share = CrushShare(zone);
                if (share > 0f)
                {
                    health.ApplyDamage(zone, crush * share, 0f, HitSide.Center, BruteType.Blunt);
                }
            }

            CleaningSounds.ServerPlay(CleaningSounds.Splat, person.transform.position, NetworkObject, 0.8f);
            Say(ActionMessageKeys.MuleDrivesOver, ActionMessageKeys.MuleDrivesOverFelt, person);
        }

        private void Say(string seen, string felt, HumanoidLivingController person)
        {
            if (!SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                return;
            }

            messages.Narrate(seen, person.NetworkObject, NetworkObject, null, ActionVisibility.Public);
            if (felt != null)
            {
                messages.Narrate(felt, null, person.NetworkObject, NetworkObject, ActionVisibility.TargetOnly);
            }
        }
    }
}
