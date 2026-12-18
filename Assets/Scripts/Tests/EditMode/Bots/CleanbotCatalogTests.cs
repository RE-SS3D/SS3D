using NUnit.Framework;
using SS3D.Systems.Bots;
using SS3D.Systems.Npc;
using SS3D.Systems.Tile.MapEditor;
using System.Linq;
using UnityEditor;

namespace EditorTests
{
    /// <summary>The Cleanbot is one creature, not a copy per mode (bots.md §2): one catalog row, one palette row.</summary>
    public sealed class CleanbotCatalogTests
    {
        [Test]
        public void TheCatalogHasOneCleanbot_AndSoDoesTheMapEditorPalette()
        {
            NpcCatalog catalog = NpcCatalog.Instance;
            Assert.IsNotNull(catalog);
            Assert.AreEqual(1, catalog.Entries.Count(entry => entry.Prefab != null && entry.Prefab.GetComponent<BotControls>() != null));
            Assert.AreEqual(1, catalog.Entries.Count(entry => entry.Id.StartsWith("cleanbot", System.StringComparison.OrdinalIgnoreCase)));
            Assert.IsTrue(catalog.TryGet(BotSpawns.CleanbotId, out NpcActor _));

            Assert.AreEqual(1, MapEditorSpawnCatalog.Creatures.Count(creature =>
                creature.Id.StartsWith("cleanbot", System.StringComparison.OrdinalIgnoreCase)));
        }

        [Test]
        public void ThePatrolSwitch_StartsOn_OnTheOneCleanbotPrefab()
        {
            Assert.IsTrue(NpcCatalog.Instance.TryGet(BotSpawns.CleanbotId, out NpcActor prefab));
            SerializedObject controls = new(prefab.GetComponent<BotControls>());
            Assert.IsTrue(controls.FindProperty("_patrolsAtStart").boolValue, "a placed or built bot walks its round");
        }
    }
}
