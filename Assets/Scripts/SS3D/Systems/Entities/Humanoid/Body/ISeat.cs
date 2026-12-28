using FishNet.Object;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// A place to sit, as the body sees it (catalog U23). The seat itself is furniture (<c>SeatAnchor</c>) and replicates who
    /// sits and the <see cref="SeatPhase"/>; the body runs the sitting (<see cref="BodySeating"/>) through this, so the body's
    /// code doesn't depend on the furniture folder.
    /// </summary>
    public interface ISeat
    {
        /// <summary>False once the seat has been destroyed (a broken chair).</summary>
        bool Exists { get; }

        SeatPhase Phase { get; }

        /// <summary>The body that sits here, or is getting in or out; null when empty.</summary>
        GameObject Sitter { get; }

        /// <summary>The seat's spot: on its surface under the hips, facing the way the sitter faces.</summary>
        Transform SitTransform { get; }

        /// <summary>Where the sitter's root goes, on the floor: the spot itself, but a vehicle's centre, which its rider stands behind.</summary>
        Vector3 RootPosition { get; }

        /// <summary>The object that follows the sitter round and along (the chair).</summary>
        Transform Turns { get; }

        /// <summary>The seat rolls (an office chair): the move keys move it with the sitter; a fixed one spins in place.</summary>
        bool Rolls { get; }

        /// <summary>The seat turns under its sitter (a chair, its top on a swivel); a booth or a bench holds still, and so does the sitter.</summary>
        bool Spins { get; }

        /// <summary>It is pulled along when its sitter is (a chair); from any other they are pulled out.</summary>
        bool ComesAlong { get; }

        /// <summary>Which whole-body pose the sitter takes (an entry of the seat pose library); the procedural pose when it has none.</summary>
        string PoseId { get; }

        /// <summary>Where the hips go, world.</summary>
        Vector3 HipsPosition { get; }

        /// <summary>
        /// What the sitter's hands hold, when it moves under them (a vehicle's bars): the point it turns about and how far it has
        /// turned from rest, world. The hands go with it from where the authored pose has them. False when it has none.
        /// </summary>
        bool TryGetHandles(out Vector3 pivot, out Quaternion turned);

        /// <summary>
        /// How far round the sitter aims a gun, when the seat doesn't turn with their aim. False leaves the aim free, for a seat
        /// that turns.
        /// </summary>
        bool TryGetAimArc(out AimArc arc);

        /// <summary>The way the sitter faces, about up.</summary>
        Quaternion Facing { get; }

        /// <summary>Where the sitter steps off to from <paramref name="spot"/>, the seat's spot on the floor, best first.</summary>
        Vector3[] ExitSpots(Vector3 spot);

        /// <summary>Server: <paramref name="body"/> starts sitting down here.</summary>
        void ServerOccupy(NetworkObject body);

        void ServerSetPhase(SeatPhase phase);

        /// <summary>Server: the sitter has gone.</summary>
        void ServerRelease();
    }
}
