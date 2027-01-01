using System.Collections.Generic;
using SS3D.Systems.Entities;
using SS3D.Systems.Examine;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// What a speech chip shows about its speaker besides the words: the name they go by, and the department of the job on
    /// the ID they present (colours the chip's name and its edge). It comes from <see cref="PresentedIdentity"/>, the way examine and action lines name a character, so a disguise reads
    /// the same everywhere and a speaker with no card shows no job. Looked up again every
    /// <see cref="RefreshSeconds"/> rather than every frame: finding the card walks the inventory and allocates.
    /// </summary>
    internal sealed class LocalSpeechSpeakerLooks
    {
        private const float RefreshSeconds = 0.5f;
        private const int PruneAbove = 64;

        private struct Look
        {
            public string Name;
            public Department Department;
            public float ResolvedAt;
        }

        private readonly Dictionary<Entity, Look> _looks = new();

        /// <summary>The department of the job <paramref name="speaker"/> presents; <see cref="Department.None"/> for none.</summary>
        internal Department DepartmentOf(Entity speaker, float now) => Resolve(speaker, now).Department;

        /// <summary>The name <paramref name="speaker"/> goes by (<see cref="LocalSpeechChipText.ResolveSpeakerName"/>).</summary>
        internal string NameOf(Entity speaker, float now) => Resolve(speaker, now).Name;

        private Look Resolve(Entity speaker, float now)
        {
            if (speaker == null)
            {
                return default;
            }

            if (_looks.TryGetValue(speaker, out Look cached) && now - cached.ResolvedAt < RefreshSeconds && cached.ResolvedAt <= now)
            {
                return cached;
            }

            Look look = new() { Name = LocalSpeechChipText.ResolveSpeakerName(speaker), ResolvedAt = now };
            HumanInventory inventory = speaker.GetComponent<HumanInventory>();
            if (inventory != null)
            {
                look.Department = PresentedIdentity.TryResolve(inventory, out PresentedIdentity identity) ? identity.Department : Department.None;
            }

            if (_looks.Count > PruneAbove)
            {
                Prune();
            }

            _looks[speaker] = look;
            return look;
        }

        private void Prune()
        {
            List<Entity> gone = new();
            foreach (Entity entity in _looks.Keys)
            {
                if (entity == null)
                {
                    gone.Add(entity);
                }
            }

            foreach (Entity entity in gone)
            {
                _looks.Remove(entity);
            }
        }
    }
}
