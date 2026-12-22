using System;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Electricity;
using SS3D.Systems.Furniture;
using SS3D.Systems.Health;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Navigation;
using SS3D.Systems.Npc;
using UnityEngine;
using Random = UnityEngine.Random;

namespace SS3D.Systems.Bots
{
    /// <summary>
    /// Server: an engineering borg's shell, a machine body a player drives (<see cref="CreatureBody"/>). With nobody in it, it
    /// stands switched off, as a /tg/ cyborg with no brain in it does. It opens every door, as /tg/'s silicons do, sparks when
    /// something hurts it, and breaks into its two arms when destroyed. Its modules, laws and cell wait for ai-cyborgs.md.
    /// </summary>
    [RequireComponent(typeof(NpcActor), typeof(CreatureBody))]
    public sealed class BorgMind : Actor, INpcMind, IAirLockPasser
    {
        public const int ArmsDropped = 2;

        private const float SparkHeight = 0.8f;

        // As /tg/'s silicons, every door: they are kept out only by a cut AI-control wire, which SS3D's doors don't have.
        private static readonly AccessMask EveryDoor = new(ulong.MaxValue);

        [SerializeField]
        private ObjectAssetReference _arm;

        private CreatureBody _body;
        private NpcActor _actor;

        public bool StaysAwake => false;

        public Func<Vector2Int, bool> OpensDoor => null;

        public bool CanMove => true;

        Vector3 IAirLockPasser.Position => transform.position;

        AccessMask IAirLockPasser.Access => EveryDoor;

        bool IAirLockPasser.Passing => _body.IsDriven;

        protected override void OnAwake()
        {
            base.OnAwake();
            _body = GetComponent<CreatureBody>();
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            SceneRegistry<IAirLockPasser>.Unregister(this);
        }

        public void ServerStart(NpcActor actor)
        {
            _actor = actor;
            SceneRegistry<IAirLockPasser>.Register(this);
        }

        public void ServerPause()
        {
        }

        /// <summary>Nobody is in it: it stands where it is.</summary>
        public NpcIntent ServerThink(in NpcSenses senses, NpcNavigator navigator) =>
            new() { State = NpcBrainState.Idle, TargetId = -1 };

        public void ServerHit(in CreatureHit hit)
        {
            if (hit.Brute + hit.Burn > 0f && !_actor.IsDead)
            {
                Spark();
            }
        }

        public void ServerDestroyed()
        {
            Spark();
            if (_arm == null || string.IsNullOrEmpty(_arm.Id) || !SubSystems.TryGet(out ItemSubSystem items))
            {
                return;
            }

            for (int arm = 0; arm < ArmsDropped; arm++)
            {
                items.SpawnItemAtRest(_arm.Id, transform.position, Random.Range(0f, 360f));
            }
        }

        private void Spark() => Sparks.ServerEmit(transform.position + (Vector3.up * SparkHeight), this);
    }
}
