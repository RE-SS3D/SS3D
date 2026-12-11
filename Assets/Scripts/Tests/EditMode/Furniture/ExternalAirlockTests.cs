using NUnit.Framework;
using SS3D.Systems.Furniture;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The external airlock (<c>ExternalAirlockSetup</c>, the secure airlock's model): it seals like any door, opens only by
    /// hand, and its solid colliders ride its leaves, blocking the doorway shut and leaving it walkable open.
    /// </summary>
    public sealed class ExternalAirlockTests
    {
        private const string Doors = "Assets/Content/WorldObjects/Structures/Doors/";
        private const string PrefabPath = Doors + "ExternalAirlock.prefab";
        private const string TilePath = "Assets/Content/Data/TileMap/Resources/Structures/Doors/AirlockExternal.asset";

        [Test]
        public void Tile_IsAnAirtightDoorThatBlocksSight()
        {
            TileObjectSo tile = AssetDatabase.LoadAssetAtPath<TileObjectSo>(TilePath);
            Assert.That(tile, Is.Not.Null);
            Assert.That(tile.NameString, Is.EqualTo("ExternalAirlock"));
            Assert.That(tile.genericType, Is.EqualTo(TileObjectGenericType.Door));
            Assert.That(tile.airtight, Is.True);
            Assert.That(tile.blocksVision, Is.True);
            Assert.That(AssetDatabase.GUIDToAssetPath(tile.PrefabAsset.Id), Is.EqualTo(PrefabPath));
        }

        [Test]
        public void Opener_OpensOnlyByHandAndClosesItself()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            SerializedObject opener = new(prefab.GetComponent<AirLockOpener>());
            Assert.That(opener.FindProperty("_opensOnApproach").boolValue, Is.False, "walking up must not open it");
            Assert.That(opener.FindProperty("_autoCloseDelay").floatValue, Is.GreaterThan(2f), "it outlasts its own opening");
            Assert.That(opener.FindProperty("_openSoundId").stringValue, Is.Empty, "opens with the normal airlock pair, as /tg/'s does");
            Assert.That(opener.FindProperty("_closeSoundId").stringValue, Is.Empty, "closes with the normal airlock pair");

            Animator animator = prefab.GetComponent<Animator>();
            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(Doors + "SecureAirlockOpening.anim");
            Assert.That(AirLockOpener.PanelMotionTimeFor(animator.runtimeAnimatorController), Is.GreaterThan(clip.length),
                "an off-camera door keeps animating until its leaves are folded");
        }

        [Test]
        public void Leaves_BlockTheDoorwayShutAndLeaveItOpen()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            AnimationClip opening = AssetDatabase.LoadAssetAtPath<AnimationClip>(Doors + "SecureAirlockOpening.anim");
            AnimationClip closing = AssetDatabase.LoadAssetAtPath<AnimationClip>(Doors + "SecureAirlockClosing.anim");
            GameObject door = Object.Instantiate(prefab);
            try
            {
                opening.SampleAnimation(door, 0f);
                Assert.That(Blocks(door, 0.4f), Is.True, "shut, the lower leaves fill the doorway");
                Assert.That(Blocks(door, 1.5f), Is.True, "shut, the upper leaves fill the doorway");

                opening.SampleAnimation(door, opening.length);
                Assert.That(Blocks(door, 0.4f), Is.False, "open, the legs pass");
                Assert.That(Blocks(door, 1.5f), Is.False, "open, the head passes");

                closing.SampleAnimation(door, closing.length);
                Assert.That(Blocks(door, 1f), Is.True, "closing ends shut");
            }
            finally
            {
                Object.DestroyImmediate(door);
            }
        }

        /// <summary>Whether a solid leaf box holds any point across the doorway's middle at this height.</summary>
        private static bool Blocks(GameObject door, float height)
        {
            foreach (BoxCollider box in door.GetComponentsInChildren<BoxCollider>())
            {
                if (box.isTrigger || box.name != "Blocker")
                    continue;

                for (float x = -0.2f; x <= 0.2f; x += 0.05f)
                {
                    Vector3 local = box.transform.InverseTransformPoint(door.transform.position + new Vector3(x, height, 0f)) - box.center;
                    if (Mathf.Abs(local.x) <= box.size.x * 0.5f && Mathf.Abs(local.y) <= box.size.y * 0.5f && Mathf.Abs(local.z) <= box.size.z * 0.5f)
                        return true;
                }
            }

            return false;
        }
    }
}
