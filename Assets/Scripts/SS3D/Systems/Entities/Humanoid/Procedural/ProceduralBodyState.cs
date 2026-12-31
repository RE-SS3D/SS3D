using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>How the body is presented, as the game's <c>Ragdoll.Presentation</c> (<c>BodyPresentationState</c>) says.</summary>
    public enum ProceduralPresentation
    {
        /// <summary>On its feet (the game's Locomotion).</summary>
        Standing = 0,
        /// <summary>On the floor, conscious, crawling (health.md §4).</summary>
        Downed = 1,
        /// <summary>A ragdoll that gets up again (a knockdown, Critical, unconscious).</summary>
        Collapsed = 2,
        /// <summary>A ragdoll for good.</summary>
        Dead = 3,
    }

    /// <summary>
    /// What health and the ragdoll make of the body, the procedural counterpart of the body fields of
    /// <see cref="BodyAnimationSnapshot"/> plus the ragdoll's presentation (Phase 4, decision 30 of
    /// Documents/architecture/2026-11_procedural-humanoid-animation.md): the limp, the injuries and the wave.
    /// </summary>
    public struct ProceduralBodyState
    {
        public ProceduralPresentation Presentation;
        /// <summary>The leg the body limps on (the game's <c>LimpSide</c>, from leg damage past 30% of its limit).</summary>
        public LimpSide LimpSide;
        /// <summary>
        /// How hurt the legs are, 0 to 1 (the game's <c>InjuredLeg</c>: the worse leg's damage fraction, or the shock stumble
        /// when that is higher). It picks the injured idle and scales the limp.
        /// </summary>
        public float InjuredLeg;
        /// <summary>Each arm's damage fraction, 0 to 1 (the game's <c>InjuredArmLeft</c> and <c>InjuredArmRight</c>).</summary>
        public float InjuredArmLeft;
        public float InjuredArmRight;
        /// <summary>Changes for every injured wave (the game's Emote trigger while limping): each change plays it once.</summary>
        public int WaveSequence;
        /// <summary>
        /// Where the body means to go, planar world m/s (the owner's input; <c>HumanoidController.IntendedVelocity</c>), when
        /// <see cref="HasIntent"/>: the feet plan their landings toward it. Other peers get it replicated; with none (a body
        /// no one drives) the feet follow the curve the body is on.
        /// </summary>
        public Vector3 IntendedVelocity;
        public bool HasIntent;
        /// <summary>Someone drags this body: lying, it does not crawl, however it is moved, and its loop holds.</summary>
        public bool Dragged;
        /// <summary>
        /// Nothing holds the body to a deck (open space, or gravity off): no steps, and the legs hang (<see cref="FloatPose"/>) while
        /// the rest poses as on the deck.
        /// </summary>
        public bool Floating;
        /// <summary>
        /// A floating body flies on a jetpack (the game's <c>LocomotionMode.Hovering</c>): it is lifted higher off the deck.
        /// </summary>
        public bool Hovering;

        /// <summary>The body has a seat: sitting, or getting in or out of it (<see cref="SeatLayer"/>).</summary>
        public bool HasSeat;
        /// <summary>The body sits, or is sitting down: the seated pose shows.</summary>
        public bool Seated;
        /// <summary>Where the hips go on the seat, world.</summary>
        public Vector3 SeatHips;
        /// <summary>The way the seat faces, about up.</summary>
        public Quaternion SeatFacing;
        /// <summary>The seat's spot (its surface under the hips), world: what an authored seat pose's hips are relative to.</summary>
        public Vector3 SeatSpot;
        /// <summary>The seat's authored whole-body pose (<see cref="SeatPoseLibrary"/>); null sits in the procedural pose.</summary>
        public HumanoidKeyPose SeatPose;
        /// <summary>The sitter holds on to handles that move (<see cref="Body.ISeat.TryGetHandles"/>), so the seat's motion doesn't swing them.</summary>
        public bool HasSeatHandles;
        /// <summary>The point the handles turn about, and how far they have turned from where the seat's pose holds them, world.</summary>
        public Vector3 SeatHandlesPivot;
        public Quaternion SeatHandlesTurn;

        /// <summary>The body climbs onto furniture, or gets its balance back on top (<see cref="ClimbLayer"/>).</summary>
        public ClimbPhase Climb;
        /// <summary>Seconds into that phase, and how long it lasts.</summary>
        public float ClimbElapsed;
        public float ClimbSeconds;
        /// <summary>The top it climbs onto, as it stands in the world.</summary>
        public ClimbSurface ClimbTop;
        /// <summary>This hand is empty and free, so it takes hold of the edge.</summary>
        public bool ClimbsWithLeft;
        public bool ClimbsWithRight;

        /// <summary>The worse arm's damage fraction.</summary>
        public readonly float InjuredArm => Mathf.Max(InjuredArmLeft, InjuredArmRight);
    }
}
