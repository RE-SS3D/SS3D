using FishNet.Object;

namespace SS3D.Interactions.Interfaces
{
    /// <summary>A source that can hold what it has to somebody's mouth: a hand.</summary>
    public interface IFeedingSource
    {
        /// <summary>Server: it stays at <paramref name="body"/>'s mouth, on every peer, until it is told null.</summary>
        void ServerFeed(NetworkObject body);
    }
}
