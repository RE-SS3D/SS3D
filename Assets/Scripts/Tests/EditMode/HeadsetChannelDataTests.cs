using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Comms;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Roles;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace EditorTests
{
    /// <summary>
    /// The shipped headsets and channels agree on who has which radio channel (comms.md §6), and each job spawns with
    /// its own headset. Reads the assets, so a trait dropped from a prefab or a channel shows up here.
    /// </summary>
    public class HeadsetChannelDataTests
    {
        private const string Clothing = "Assets/Content/WorldObjects/Items/Clothing/";
        private const string Channels = "Assets/Content/Data/Comms/Channels/";
        private const string Loadouts = "Assets/Content/Data/Roles/Loadouts/";

        [TestCase("Headset", "Public")]
        [TestCase("HeadsetSecurity", "Public", "Security")]
        [TestCase("HeadsetEngineering", "Public", "Engineering")]
        [TestCase("HeadsetMedical", "Public", "Medical")]
        [TestCase("HeadsetCommand", "Public", "Engineering", "Medical", "Security", "Command")]
        public void Headset_HasExactlyItsChannels(string headset, params string[] expected)
        {
            SerializedProperty traits = new SerializedObject(Load<GameObject>(Clothing + headset + ".prefab").GetComponent<Item>())
                .FindProperty("_startingTraits");
            List<Object> owned = new();
            for (int i = 0; i < traits.arraySize; i++)
            {
                owned.Add(traits.GetArrayElementAtIndex(i).objectReferenceValue);
            }

            CollectionAssert.AllItemsAreNotNull(owned);

            List<string> carried = new();
            foreach (string channel in new[] { "Public", "Engineering", "Medical", "Security", "Command" })
            {
                CommsChannel asset = Load<CommsChannel>(Channels + channel + ".asset");
                Assert.IsNotNull(asset.RequiredTraitInHeadset, channel);
                Assert.IsTrue(asset.AvailableInCompose, channel);
                if (owned.Contains(asset.RequiredTraitInHeadset))
                {
                    carried.Add(channel);
                }
            }

            CollectionAssert.AreEquivalent(expected, carried);
        }

        [Test]
        public void TabList_OpensWithGeneral_AndEndsWithCommand()
        {
            List<CommsChannel> channels = new();
            foreach (string channel in new[] { "Command", "Security", "Medical", "Public", "Engineering" })
            {
                channels.Add(Load<CommsChannel>(Channels + channel + ".asset"));
            }

            // A channel nobody has placed goes in the middle.
            CommsChannel added = ScriptableObject.CreateInstance<CommsChannel>();
            added.name = "Added";
            channels.Add(added);
            channels.Sort(CommsChannel.CompareInCompose);

            CollectionAssert.AreEqual(new[] { "Public", "Added", "Engineering", "Medical", "Security", "Command" },
                channels.ConvertAll(channel => channel.name));
            Object.DestroyImmediate(added);
        }

        [TestCase("Assistant", "Headset")]
        [TestCase("Doctor", "HeadsetMedical")]
        [TestCase("Security", "HeadsetSecurity")]
        [TestCase("Engineer", "HeadsetEngineering")]
        [TestCase("Captain", "HeadsetCommand")]
        public void Job_SpawnsWithItsHeadset(string job, string headset)
        {
            RoleLoadout loadout = Load<RoleLoadout>(Loadouts + job + "Loadout.asset");
            string worn = null;
            foreach (KeyValuePair<ContainerType, ObjectAssetReference> equipment in loadout.EquipmentAssets)
            {
                if (equipment.Key == ContainerType.EarLeft)
                {
                    worn = DB.GUIDToAssetPath(equipment.Value.Id);
                }
            }

            Assert.AreEqual(Clothing + headset + ".prefab", worn);
        }

        private static T Load<T>(string path) where T : Object
        {
            T asset = DB.LoadAssetAtPath<T>(path);
            Assert.IsNotNull(asset, path);
            return asset;
        }
    }
}
