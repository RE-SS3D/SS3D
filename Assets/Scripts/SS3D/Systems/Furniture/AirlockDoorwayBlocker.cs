using SS3D.Core;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Something that isn't a person or furniture but still keeps an airlock from closing on it while it's in the
    /// doorway, the way a locker does: a space carp (npcs.md §4). Put it on the root; <see cref="AirlockDoorway"/> reads it.
    /// </summary>
    public sealed class AirlockDoorwayBlocker : MonoBehaviour
    {
        private void OnEnable() => SceneRegistry<AirlockDoorwayBlocker>.Register(this);

        private void OnDisable() => SceneRegistry<AirlockDoorwayBlocker>.Unregister(this);
    }
}
