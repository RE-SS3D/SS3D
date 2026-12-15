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

        /// <summary>The object that turns with the sitter (the chair).</summary>
        Transform Turns { get; }

        /// <summary>Which whole-body pose the sitter takes (an entry of the seat pose library); the procedural pose when it has none.</summary>
        string PoseId { get; }

        /// <summary>Where the hips go, world.</summary>
        Vector3 HipsPosition { get; }

        /// <summary>The way the sitter faces, about up.</summary>
        Quaternion Facing { get; }

        /// <summary>Where the spot will be once <see cref="Turns"/> has turned to <paramref name="yaw"/> degrees.</summary>
        Vector3 SpotAtYaw(float yaw);

        /// <summary>Server: <paramref name="body"/> starts sitting down here.</summary>
        void ServerOccupy(NetworkObject body);

        void ServerSetPhase(SeatPhase phase);

        /// <summary>Server: the sitter has gone.</summary>
        void ServerRelease();

        /// <summary>Server: a move key turns the seat to <paramref name="yaw"/> degrees.</summary>
        void ServerTurnTo(float yaw);
    }
}
