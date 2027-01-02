using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Director;
using SS3D.Systems.Roles;
using SS3D.Systems.Rounds;
using UnityEditor;
using UnityEngine;
using Random = System.Random;

namespace EditorTests.Director
{
    /// <summary>The events as they are listed, and what the director may know (event-director.md §2, §5).</summary>
    public sealed class StationEventListTests
    {
        // Guards: ids are saved in server settings and typed by admins; a medium event waits for its main job forever if none has that name.
        [Test]
        public void EveryEvent_HasItsOwnId_AndJobsThatExist()
        {
            HashSet<string> jobs = AssetDatabase.FindAssets("t:RoleData", new[] { "Assets/Content/Data/Roles" })
                .Select(guid => AssetDatabase.LoadAssetAtPath<RoleData>(AssetDatabase.GUIDToAssetPath(guid)).Name).ToHashSet();
            CollectionAssert.AllItemsAreUnique(StationEvents.All.Select(stationEvent => stationEvent.Id));
            foreach (IStationEvent stationEvent in StationEvents.All)
            {
                CollectionAssert.IsSubsetOf(stationEvent.Jobs, jobs, stationEvent.Id);
                Assert.AreEqual(stationEvent.Jobs[0], stationEvent.MainJob, stationEvent.Id);
                Assert.LessOrEqual(stationEvent.Family.Length, EventDirectorSettings.MaxIdLength, stationEvent.Id);
                Assert.Greater(stationEvent.Weight, 0f, stationEvent.Id);
                Assert.AreSame(stationEvent, StationEvents.Find(stationEvent.Id.ToUpperInvariant()));
            }

            Assert.AreEqual(11, StationEvents.Families.Count, "the built events of event-director.md §5");
        }

        // Guards: a field like this would let the director's choices give an antagonist away.
        [Test]
        public void TheReading_NamesNoAntagonistOrMode()
        {
            foreach (string name in typeof(StationReading).GetFields().Select(field => field.Name))
            {
                foreach (string secret in new[] { "antag", "operative", "traitor", "syndicate", "mode", "objective" })
                {
                    Assert.That(name.IndexOf(secret, StringComparison.OrdinalIgnoreCase), Is.Negative, name);
                }
            }
        }

        // A map of one row: '.' space, '#' hull, 'r' room, 'o' anything else.
        [TestCase("...#r", true, 3)]
        [TestCase("...##", false, 0)]
        [TestCase("...#.", false, 0)]
        [TestCase("..o#r", false, 0)]
        [TestCase("..r#r", false, 0)]
        [TestCase(".....", false, 0)]
        public void ADustLine_HitsHullWithARoomRightBehind(string row, bool hits, int at)
        {
            HullTile TileAt(Vector2Int cell) => cell.y != 0 || cell.x < 0 || cell.x >= row.Length ? HullTile.Space : row[cell.x] switch
            {
                '#' => HullTile.Hull,
                'r' => HullTile.Room,
                'o' => HullTile.Other,
                _ => HullTile.Space,
            };

            Assert.AreEqual(hits, DustLine.TryTrace(Vector2Int.zero, Vector2Int.right, row.Length, TileAt, out Vector2Int hull));
            if (hits)
            {
                Assert.AreEqual(new Vector2Int(at, 0), hull);
            }
        }

        [Test]
        public void WithoutAStation_NoEventFindsATarget_AndEachSaysWhy()
        {
            StationReading reading = DirectorRulesTests.Crew(9, "Engineer", "Security", "Janitor", "Doctor");
            foreach (IStationEvent stationEvent in StationEvents.All)
            {
                Assert.IsFalse(stationEvent.TryPlan(reading, new Random(1), out EventPlan plan, out string whyNot), stationEvent.Id);
                Assert.IsNull(plan, stationEvent.Id);
                Assert.IsNotEmpty(whyNot, stationEvent.Id);
            }
        }
    }
}
