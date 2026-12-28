using SS3D.Systems.Npc;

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
    }
}
