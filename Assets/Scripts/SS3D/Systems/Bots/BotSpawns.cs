using SS3D.Core;
using SS3D.Systems.Assembly;
using SS3D.Systems.Npc;
using UnityEngine;

namespace SS3D.Systems.Bots
{
    /// <summary>Tells hand assembly how to bring a bot to life (bots.md §4).</summary>
    public static class BotSpawns
    {
        /// <summary>The Cleanbot's id in <see cref="NpcCatalog"/>.</summary>
        public const string CleanbotId = "cleanbot";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        public static void Register() => AssemblySpawns.Register(AssemblyNames.Cleanbot, SpawnCleanbot, HasRoomForCleanbot);

        private static bool HasRoomForCleanbot()
        {
            NpcCatalog catalog = NpcCatalog.Instance;
            return catalog == null || !catalog.TryGet(CleanbotId, out NpcActor prefab) || NpcSubSystem.HasRoomFor(prefab.Profile);
        }

        private static bool SpawnCleanbot(Vector3 position, float yawDegrees)
        {
            NpcCatalog catalog = NpcCatalog.Instance;
            return catalog != null && catalog.TryGet(CleanbotId, out NpcActor prefab)
                && SubSystems.TryGet(out NpcSubSystem npcs)
                && npcs.ServerSpawn(prefab, position, Quaternion.Euler(0f, yawDegrees, 0f)) != null;
        }
    }
}
