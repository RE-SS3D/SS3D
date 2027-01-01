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

        private static readonly string[] TabOrder =
        {
            "Syndicate", "Binary", "Public", "Command", "CentCom", "Engineering", "Medical", "Science", "Security", "Service", "Supply",
        };

        [TestCase("Headset", "Public")]
        [TestCase("HeadsetSecurity", "Public", "Security")]
        [TestCase("HeadsetEngineering", "Public", "Engineering")]
        [TestCase("HeadsetMedical", "Public", "Medical")]
        [TestCase("HeadsetScience", "Public", "Science")]
        [TestCase("HeadsetService", "Public", "Service")]
        [TestCase("HeadsetSupply", "Public", "Supply")]
        [TestCase("HeadsetSyndicate", "Syndicate")]
        [TestCase("HeadsetClown", "Public")]
        [TestCase("HeadsetMime", "Public")]
        [TestCase("HeadsetHeadOfSecurity", "Public", "Security", "Command")]
        [TestCase("HeadsetAtmospheric", "Public", "Engineering")]
        [TestCase("HeadsetChiefEngineer", "Public", "Engineering", "Command")]
        [TestCase("HeadsetChiefMedicalOfficer", "Public", "Medical", "Command")]
        [TestCase("HeadsetResearchDirector", "Public", "Science", "Command")]
        [TestCase("HeadsetQuartermaster", "Public", "Supply", "Command")]
        [TestCase("HeadsetHeadOfPersonnel", "Public", "Engineering", "Medical", "Science", "Security", "Service", "Supply", "Command")]
        [TestCase("HeadsetCaptain", "Public", "Engineering", "Medical", "Science", "Security", "Service", "Supply", "Command")]
        [TestCase("HeadsetCentCom", "Public", "Engineering", "Medical", "Science", "Security", "Service", "Supply", "Command", "CentCom")]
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
            Assert.AreEqual(headset != "HeadsetSyndicate",
                owned.Contains(Load<CommsChannel>(Channels + "StationAlerts.asset").RequiredTraitInHeadset),
                "every headset but the Syndicate's hears announcements");
            foreach (string channel in TabOrder)
            {
                CommsChannel asset = Load<CommsChannel>(Channels + channel + ".asset");
                if (channel == "Binary")
                {
                    Assert.IsNull(asset.RequiredTraitInHeadset, "no headset carries Binary");
                    continue;
                }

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
        public void TabList_KeepsItsOrder_WithNewChannelsAmongTheDepartments()
        {
            List<CommsChannel> channels = new();
            foreach (string channel in TabOrder)
            {
                channels.Insert(0, Load<CommsChannel>(Channels + channel + ".asset"));
            }

            // A channel nobody has placed goes in the middle.
            CommsChannel added = ScriptableObject.CreateInstance<CommsChannel>();
            added.name = "Added";
            channels.Add(added);
            channels.Sort(CommsChannel.CompareInCompose);

            List<string> expected = new(TabOrder);
            expected.Insert(expected.IndexOf("CentCom") + 1, "Added");
            CollectionAssert.AreEqual(expected, channels.ConvertAll(channel => channel.name));
            Object.DestroyImmediate(added);
        }

        [Test]
        public void EveryRadioChannel_IsRegistered_WithItsOwnSlashWord()
        {
            List<CommsChannel> registered = Load<CommsChannels>("Assets/Settings/CommsChannelsSettings.asset").AllChannels;
            HashSet<string> words = new();
            foreach (string channel in TabOrder)
            {
                CommsChannel asset = Load<CommsChannel>(Channels + channel + ".asset");
                CollectionAssert.Contains(registered, asset, channel);
                Assert.IsTrue(words.Add(asset.ResolveComposePrefix()), channel);
                Assert.AreEqual(channel == "Public" ? "General" : channel, asset.ResolveRadioHeader());
            }
        }

        // /tg/'s letters (code/__DEFINES/radio.dm and say.dm), which its players type out of habit.
        [TestCase("Public", CommsChannel.GeneralKey)]
        [TestCase("Command", CommsChannel.CommandKey)]
        [TestCase("Engineering", ":e")]
        [TestCase("Medical", ":m")]
        [TestCase("Science", ":n")]
        [TestCase("Security", ":s")]
        [TestCase("Service", ":v")]
        [TestCase("Supply", ":u")]
        [TestCase("Syndicate", ":t")]
        [TestCase("CentCom", ":y")]
        [TestCase("Binary", ":b")]
        public void RadioChannel_HasItsTgKey(string channel, string key)
        {
            CommsChannel asset = Load<CommsChannel>(Channels + channel + ".asset");
            Assert.AreEqual(key, asset.ComposeKey);
            Assert.IsTrue(asset.AnswersTo(key));
            Assert.AreEqual(channel is not ("Public" or "Command" or "Syndicate" or "CentCom" or "Binary"), asset.IsDepartment, "what :h may open");
        }

        // The chat window colours a radio line by class, the feed by the asset: one colour, in two places.
        [Test]
        public void EveryRadioChannel_HasItsFeedColour_InTheChatWindow()
        {
            string sheet = System.IO.File.ReadAllText("Assets/Content/Systems/UI/Tokens/ui-heard.uss");
            foreach (string channel in TabOrder)
            {
                Color32 colour = Load<CommsChannel>(Channels + channel + ".asset").Color;
                StringAssert.Contains($".heard--radio-{channel.ToLowerInvariant()} {{ --heard: rgb({colour.r}, {colour.g}, {colour.b});", sheet);
            }
        }

        [Test]
        public void Robot_HasBinaryAndTheStationsChannels_ButNotTheSyndicatesOrCentComs()
        {
            GameObject robot = Load<GameObject>("Assets/Content/WorldObjects/Entities/Silicon/EngineeringBorg/EngineeringBorg.prefab");
            foreach (string channel in TabOrder)
            {
                Assert.AreEqual(channel is not ("Syndicate" or "CentCom"),
                    CommsAudience.Hears(false, robot, Load<CommsChannel>(Channels + channel + ".asset")), channel);
            }

            Assert.IsTrue(CommsAudience.Hears(false, robot, Load<CommsChannel>(Channels + "StationAlerts.asset")), "announcements");
        }

        [TestCase("Operative", "HeadsetSyndicate")]
        [TestCase("Assistant", "Headset")]
        [TestCase("Doctor", "HeadsetMedical")]
        [TestCase("Security", "HeadsetSecurity")]
        [TestCase("Engineer", "HeadsetEngineering")]
        [TestCase("Captain", "HeadsetCaptain")]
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
