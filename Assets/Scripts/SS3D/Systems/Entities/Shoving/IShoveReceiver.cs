using UnityEngine;

namespace SS3D.Systems.Entities.Shoving
{
    /// <summary>
    /// Something a shoved body can end up in (a disposal unit, /tg/ <c>trash_living</c>): offered the body a shove would
    /// have knocked down against it.
    /// </summary>
    public interface IShoveReceiver
    {
        /// <summary>Server: takes <paramref name="body"/>, shoved by <paramref name="shover"/>. False leaves it to fall.</summary>
        bool ServerTryReceive(GameObject body, GameObject shover);
    }
}
