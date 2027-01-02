using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Data.Generated;
using SS3D.Systems.Cargo.Mail;
using SS3D.Systems.IdAccess;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>The mail's rules as /tg/'s economy.dm and mail.dm have them (cargo.md §6a).</summary>
    public sealed class MailTests
    {
        private const string Prefabs = "Assets/Content/WorldObjects/Items/Functional/Generic/";

        // Guards: tg parity, one to six pieces every ten minutes, none on a Sunday, and the shuttle leaves nothing waiting.
        [Test]
        public void Mail_ComesInEveryTenMinutes_ForTheLivingCrew()
        {
            MailRoom room = new();
            room.Tick(599, DayOfWeek.Monday, () => 2);
            Assert.AreEqual(0, room.Waiting);
            room.Tick(600, DayOfWeek.Monday, () => 2);
            room.Tick(601, DayOfWeek.Monday, () => 2);
            Assert.AreEqual(4, room.Waiting, "two each, once");
            room.Tick(1200, DayOfWeek.Monday, () => 40);
            Assert.AreEqual(10, room.Waiting, "six at most");
            room.Tick(1800, DayOfWeek.Sunday, () => 40);
            Assert.AreEqual(10, room.Waiting, "no post on a Sunday");
            room.Tick(2400, DayOfWeek.Monday, () => 0);
            Assert.AreEqual(11, room.Waiting, "one at least");
            Assert.AreEqual(8, room.Take(8));
            Assert.AreEqual(0, room.Waiting);
        }

        [Test]
        public void Hurried_ItComesASecondLater_EvenOnASunday()
        {
            MailRoom room = new();
            room.Tick(100, DayOfWeek.Sunday, () => 1);
            room.Hurry();
            room.Tick(100, DayOfWeek.Sunday, () => 1);
            Assert.AreEqual(0, room.Waiting);
            room.Tick(101, DayOfWeek.Sunday, () => 1);
            Assert.AreEqual(2, room.Waiting);
            Assert.AreEqual(MailRoom.IntervalSeconds, room.SecondsLeft);
            room.Tick(701, DayOfWeek.Sunday, () => 1);
            Assert.AreEqual(2, room.Waiting, "only the once");
        }

        [Test]
        public void EveryJob_GetsThingsThatExist_AndItsOwnOnesToo()
        {
            foreach (string job in new[] { "Assistant", "Bartender", "Captain", "Cargo Technician", "Doctor", "Engineer", "Janitor", "Quartermaster", "Security" })
            {
                System.Random dice = new(7);
                HashSet<string> drawn = Enumerable.Range(0, 2000).Select(_ => MailGoodies.Draw(job, dice.Next)).ToHashSet();
                Assert.Contains(Items.SpaceCash, drawn.ToList(), job);
                Assert.AreEqual(job == "Janitor", drawn.Contains(Items.CleanerGrenade), job);
                Assert.IsTrue(drawn.All(id => !string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(id))), job);
            }
        }

        // Guards: letters that couldn't be spawned, since the game's item list didn't have them.
        [Test]
        public void TheItemList_HasAllTheMail()
        {
            SS3D.Data.AssetDatabases.AssetDatabase items =
                AssetDatabase.LoadAssetAtPath<SS3D.Data.AssetDatabases.AssetDatabase>("Assets/Content/Data/Databases/Items.asset");
            foreach (string id in new[] { Items.MailLetter, Items.MailEnvelope, Items.SpaceCash })
            {
                Assert.IsTrue(items.TryGet(id, out SS3D.Systems.Inventory.Items.Item _), AssetDatabase.GUIDToAssetPath(id));
            }
        }

        [TestCase("MailLetter")]
        [TestCase("MailEnvelope")]
        public void Letters_HaveAColourForEveryDepartment(string prefab)
        {
            SerializedObject piece = new(AssetDatabase.LoadAssetAtPath<GameObject>(Prefabs + prefab + ".prefab").GetComponent<MailPiece>());
            SerializedProperty colours = piece.FindProperty("_colours");
            Assert.AreEqual(Enum.GetValues(typeof(Department)).Length, colours.arraySize);
            for (int i = 0; i < colours.arraySize; i++)
            {
                Assert.IsNotNull(colours.GetArrayElementAtIndex(i).objectReferenceValue, ((Department)i).ToString());
            }
        }
    }
}
