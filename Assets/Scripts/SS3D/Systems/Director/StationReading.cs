using System.Collections.Generic;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Director
{
    /// <summary>
    /// All the director knows of the round, read once a step (<see cref="StationSense"/>). It holds nothing that would give a
    /// secret away: "crew" is whoever the public crew manifest lists, with the job it lists (event-director.md §2). Don't add a
    /// field for who is an antagonist or what the mode is.
    /// </summary>
    public struct StationReading
    {
        public int LivingCrew;

        /// <summary>Critical or in cardiac arrest.</summary>
        public int Critical;

        public int Downed;

        /// <summary>Living crew standing in air that would hurt them.</summary>
        public int InDangerousAir;

        /// <summary>Seconds since each crew death that hasn't faded yet; null for none.</summary>
        public IReadOnlyList<float> DeathAges;

        /// <summary>Living hostile creatures near crew.</summary>
        public int HostilesNearCrew;

        /// <summary>Departments with a room its APC doesn't power.</summary>
        public int UnpoweredDepartments;

        public bool NukeArmed;
        public bool EngineFailing;

        /// <summary>Living crew by job; null for none.</summary>
        public IReadOnlyDictionary<string, int> Jobs;

        /// <summary>The pipes that came with the station: those that stood as the round's director began. Null for not known.</summary>
        public HashSet<PlacedTileObject> OldPipes;

        /// <summary>The emergency shuttle is on its way, or the round timer is nearly out.</summary>
        public bool ShuttleCalled;

        /// <summary>It has docked, or left.</summary>
        public bool ShuttleHere;

        public readonly bool IsStaffed(string job) => Jobs != null && Jobs.TryGetValue(job, out int count) && count > 0;

        public readonly bool AnyStaffed(IReadOnlyList<string> jobs)
        {
            foreach (string job in jobs)
            {
                if (IsStaffed(job))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
