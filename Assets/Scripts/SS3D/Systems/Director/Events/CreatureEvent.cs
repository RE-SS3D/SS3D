using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Navigation;
using SS3D.Systems.Npc;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Director.Events
{
    /// <summary>Lets in creatures of one kind from the <see cref="NpcCatalog"/>.</summary>
    public abstract class CreatureEvent : StationEvent
    {
        /// <summary>Their id in the catalog.</summary>
        protected abstract string Creature { get; }

        /// <summary>The most that come, with this many crew alive.</summary>
        protected abstract int Most(int livingCrew);

        public override string WhyNot(in StationReading reading)
        {
            if (NpcCatalog.Instance == null || !NpcCatalog.Instance.TryGet(Creature, out NpcActor prefab))
            {
                return $"there is no {Creature}";
            }

            return NpcSubSystem.CountsTowardCap(prefab.Profile) && NpcSubSystem.CountLiving() + Most(reading.LivingCrew) > NpcSubSystem.MaxLiving
                ? "there are too many creatures already" : null;
        }

        // Dead, gone, or taken away.
        public override bool IsOver(EventPlan plan)
        {
            foreach (NpcActor creature in ((CreaturePlan)plan).Creatures)
            {
                if (creature != null && creature.IsSpawned && !creature.IsDead)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Server: one more of them, noted in <paramref name="plan"/>; null when there is no room for it.</summary>
        protected NpcActor LetIn(CreaturePlan plan, Vector3 position, Quaternion facing)
        {
            if (!SubSystems.TryGet(out NpcSubSystem npcs) || NpcCatalog.Instance == null
                || !NpcCatalog.Instance.TryGet(Creature, out NpcActor prefab))
            {
                return null;
            }

            position.y = prefab.Profile.NavMode == NavMode.Flyer ? prefab.Profile.HoverHeight : 0f;
            NpcActor creature = npcs.ServerSpawn(prefab, position, facing);
            if (creature != null)
            {
                plan.Creatures.Add(creature);
            }

            return creature;
        }

        protected class CreaturePlan : EventPlan
        {
            public CreaturePlan(TileCoord tile, string where, string what, int count)
                : base(tile, where, what) => Count = count;

            /// <summary>How many are to come.</summary>
            public int Count { get; }

            /// <summary>Those that came.</summary>
            public List<NpcActor> Creatures { get; } = new();
        }
    }
}
