using System;

namespace SS3D.Core.WorldReadiness
{
    /// <summary>
    /// Per-domain readiness: registered ≠ ready. Consumers use <see cref="IsReady"/> /
    /// <see cref="WhenReady"/> — never <c>SubSystems.Get</c> in Update assuming the target is functional.
    /// </summary>
    public interface IWorldReady
    {
        bool IsReady { get; }

        /// <summary>
        /// The domain became ready. Subscribe once per wait: electricity lets a listener go as it calls it, the others call it
        /// again after every later load for as long as it stays subscribed.
        /// </summary>
        event Action WhenReady;
    }
}
