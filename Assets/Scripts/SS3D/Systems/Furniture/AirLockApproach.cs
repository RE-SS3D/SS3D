using SS3D.Systems.Entities.Humanoid.Driving;
using SS3D.Systems.Entities;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Server: one person as the airlocks see them this physics step: where they are, and where a remote client's running
    /// body is heading (<see cref="AirlockApproachLead"/>). Worked out once per person by <see cref="AirLockProximityService"/>,
    /// not again by each door.
    /// </summary>
    internal readonly struct AirLockApproach
    {
        /// <summary>Sample slightly above the feet so the point sits near the door volume centerline.</summary>
        public const float SampleHeight = 0.5f;

        public AirLockApproach(Entity person)
            : this(person, person.transform.position + (Vector3.up * SampleHeight), AirlockApproachLead.ServerLeadFor(person), VehicleStep.ExtraRadius(person.gameObject))
        {
        }

        internal AirLockApproach(Entity person, Vector3 here, Vector3 lead, float extra = 0f)
        {
            Extra = extra;
            Person = person;
            Here = here;
            Ahead = here + lead;
        }

        public Entity Person { get; }

        public Vector3 Here { get; }

        /// <summary>The same as <see cref="Here"/> for someone standing still.</summary>
        public Vector3 Ahead { get; }

        /// <summary>How much wider than a walker they are, metres: a door opens that much sooner for a janicart.</summary>
        public float Extra { get; }

        /// <summary>
        /// Whether either point may be within <paramref name="reach"/> of a door's volume, from its box alone: never false for one
        /// that is, and cheap enough to ask of every door around.
        /// </summary>
        public bool MayReach(Bounds volume, float reach) =>
            Mathf.Min(volume.SqrDistance(Here), volume.SqrDistance(Ahead)) <= (reach + Extra) * (reach + Extra);
    }
}
