using System.Collections.Generic;
using System.Linq;
using FishNet.Component.Observing;
using FishNet.Connection;
using FishNet.Object;
using NUnit.Framework;
using SS3D.Systems.Networking;
using SS3D.Systems.Shuttles;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    public class TileObserverTests
    {
        [Test]
        public void HashGridHalfAccuracy_MatchesChunkSize()
        {
            int halfAccuracy = Mathf.CeilToInt(TileObserverConstants.HashGridAccuracy / 2f);
            Assert.AreEqual(TileChunk.ChunkSize, halfAccuracy);
        }

        [Test]
        public void HysteresisGrid_ShowsInTheThreeByThreeWindow_KeepsOneCellFurther()
        {
            Vector2Int viewer = new(4, 4);

            Assert.IsTrue(HysteresisGridCondition.IsObserved(viewer, new Vector2Int(5, 3), currentlyObserved: false));
            Assert.IsFalse(HysteresisGridCondition.IsObserved(viewer, new Vector2Int(6, 4), currentlyObserved: false),
                "two cells away is not shown to a client that doesn't already have it");
            Assert.IsTrue(HysteresisGridCondition.IsObserved(viewer, new Vector2Int(6, 2), currentlyObserved: true),
                "two cells away stays for a client that already has it");
            Assert.IsFalse(HysteresisGridCondition.IsObserved(viewer, new Vector2Int(7, 4), currentlyObserved: true),
                "three cells away is dropped");
        }

        [Test]
        public void ACrossing_IsSentAFewATick_ButWhatIsCloseAtOnce()
        {
            List<(float SqrDistance, int Object)> far = Enumerable.Range(0, 60).Select(i => (400f + i, i)).ToList();
            Assert.AreEqual(ObserverPacer.ObjectsPerTick, ObserverPacer.SliceEnd(far, 0));
            Assert.AreEqual(60, ObserverPacer.SliceEnd(far, 50), "the last slice is what is left");

            // After a teleport: forty around the body, then the rest.
            List<(float SqrDistance, int Object)> landed = Enumerable.Range(0, 40).Select(i => (i * 0.5f, i)).Concat(far).ToList();
            Assert.AreEqual(40, ObserverPacer.SliceEnd(landed, 0));

            List<(float SqrDistance, int Object)> window = Enumerable.Range(0, 2000).Select(i => (400f + i, i)).ToList();
            int sent = 0;
            for (int tick = 0; tick < ObserverPacer.MostTicks; tick++)
                sent = ObserverPacer.SliceEnd(window, sent);
            Assert.AreEqual(window.Count, sent, "a whole window is there within MostTicks");
        }

        // Guards: nothing is sent while a crossing is looked through, so a look that never ends, or that a second crossing leaves half done, empties the client's rooms.
        [Test]
        public void ALookThroughTheStation_EndsInItsTicks_AlsoWhenAnotherCrossingBreaksIn([Values(1, 3, 4, 10, 13001)] int spawned)
        {
            ObserverPacer pacer = new();
            NetworkObject[] objects = new NetworkObject[spawned];
            pacer.StartLook(objects);
            Assert.IsTrue(pacer.Holds(400f), "other new objects wait meanwhile");
            Assert.IsFalse(pacer.TakeDrop(), "and none go");
            if (spawned >= ObserverPacer.LookTicks)
            {
                pacer.LookOneTick(null, Vector3.zero, Vector2Int.zero);
                Assert.IsTrue(pacer.IsLooking, "not all in one tick");
            }

            pacer.StartLook(objects);
            for (int tick = 0; tick < ObserverPacer.LookTicks; tick++)
                pacer.LookOneTick(null, Vector3.zero, Vector2Int.zero);
            Assert.IsFalse(pacer.IsLooking, "through in its ticks, from the start again");
            Assert.IsFalse(pacer.Holds(400f), "and nothing waits any more");
        }

        [Test]
        public void OnlyAStepIntoTheNextCell_MayTakeAFewTicksToLook()
        {
            Vector2Int here = new(4, 4);
            Assert.IsTrue(ObserverPacer.IsNextTo(here, new Vector2Int(5, 3)), "walked, round a corner too");
            Assert.IsFalse(ObserverPacer.IsNextTo(here, new Vector2Int(6, 4)), "teleported");
            Assert.IsFalse(ObserverPacer.IsNextTo(null, here), "just came to this body");
        }

        [Test]
        public void ABodyThatJustAppeared_IsNotSentMoreATickThanAClientKeepsUpWith()
        {
            // Firststation: ~1,300 objects within 12 m and ~6,000 beyond.
            List<(float SqrDistance, int Object)> station = Enumerable.Range(0, 1300).Select(i => (i * 0.1f, i))
                .Concat(Enumerable.Range(0, 6000).Select(i => (400f + i, i))).ToList();

            int sent = ObserverPacer.SliceEnd(station, 0, ObserverPacer.LandingPerTick);
            Assert.AreEqual(1300, sent, "what is close by never waits");
            Assert.AreEqual(sent + ObserverPacer.LandingPerTick, ObserverPacer.SliceEnd(station, sent, ObserverPacer.LandingPerTick));
        }

        [Test]
        public void AShuttleAboutToArrive_IsSentRightAfterWhatIsCloseBy()
        {
            GameObject made = new("tiles");
            try
            {
                NetworkObject Part(string name)
                {
                    GameObject part = new(name);
                    part.transform.SetParent(made.transform);
                    return part.AddComponent<NetworkObject>();
                }

                NetworkObject closeBy = Part("close by");
                NetworkObject station = Part("station");
                NetworkObject hull = Part("hull");
                NetworkObject hullCloseBy = Part("hull close by");
                ObserverPacer pacer = new();

                // The hull is still in hyperspace, 270 m off, while the station's nearest beyond the close ones is 13 m away.
                pacer.Queue(station, 13f * 13f, observed: false, inReach: true);
                pacer.Queue(hull, 270f * 270f, observed: false, inReach: true, isHull: true);
                pacer.Queue(closeBy, 11f * 11f, observed: false, inReach: true);
                pacer.Queue(hullCloseBy, 25f, observed: false, inReach: true, isHull: true);
                pacer.SortQueues();

                CollectionAssert.AreEqual(new[] { hullCloseBy, closeBy, hull, station }, pacer.Waiting.ToArray());
            }
            finally
            {
                Object.DestroyImmediate(made);
            }
        }

        [Test]
        public void ALanding_SendsNoMoreATickThanItsCap()
        {
            GameObject tile = new("tile");
            try
            {
                const int beyond = 3000;
                NetworkObject far = tile.AddComponent<NetworkObject>();
                ObserverPacer pacer = new();
                pacer.StartLanding();
                for (int i = 0; i < beyond; i++)
                    pacer.Queue(far, 400f + i, observed: false, inReach: true);

                int ticks = 0;
                for (; pacer.IsLanding; ticks++)
                    pacer.TakeSlices();

                Assert.AreEqual(beyond / ObserverPacer.LandingPerTick, ticks, "without the cap it is through in MostTicks");
            }
            finally
            {
                Object.DestroyImmediate(tile);
            }
        }

        [Test]
        public void TheLandingsPace_LastsUntilItsQueueIsEmpty()
        {
            GameObject tile = new("tile");
            try
            {
                NetworkObject far = tile.AddComponent<NetworkObject>();
                ObserverPacer pacer = new();
                Assert.IsFalse(pacer.IsLanding, "a body that only walks");
                pacer.StartLanding();
                for (int i = 0; i <= ObserverPacer.ObjectsPerTick; i++)
                    pacer.Queue(far, 400f, observed: false, inReach: true);

                pacer.TakeSlices();
                Assert.IsTrue(pacer.IsLanding, "one is left");
                pacer.TakeSlices();
                Assert.IsFalse(pacer.IsLanding, "all of it is there");
            }
            finally
            {
                Object.DestroyImmediate(tile);
            }
        }

        [Test]
        public void ALongQueue_IsThroughBeforeTheNextCrossing()
        {
            // Metastation: a walker leaves up to ~3,500 objects at a cell edge, and is at the next one 3.5 s later.
            List<(float SqrDistance, int Object)> leaving = Enumerable.Range(0, 3500).Select(i => (9000f - i, i)).ToList();
            const float walkSpeed = 4.5f;
            int ticks = 0;
            for (int gone = 0; gone < leaving.Count; ticks++)
                gone = ObserverPacer.SliceEnd(leaving, gone);

            Assert.Less(ticks / 30f, TileChunk.ChunkSize / walkSpeed);
        }

        [Test]
        public void WhatACrossingLeavesBehind_GoesBeforeFishNetsOwnRound()
        {
            GameObject tile = new("tile");
            try
            {
                NetworkObject far = tile.AddComponent<NetworkObject>();
                Vector2Int body = new(0, 0);
                bool Reaches(int cells) => HysteresisGridCondition.IsObserved(body, new Vector2Int(cells, 0), currentlyObserved: true);

                ObserverPacer pacer = new();
                pacer.Queue(far, 400f, observed: true, inReach: Reaches(2));
                pacer.TakeSlices();
                Assert.IsTrue(pacer.TakeDrop(), "two cells away stays, so nothing holds FishNet's round");

                int leaving = (ObserverPacer.ObjectsPerTick * 2) + 1;
                for (int i = 0; i < leaving; i++)
                    pacer.Queue(far, 9000f - i, observed: true, inReach: Reaches(3));

                pacer.TakeSlices();
                Assert.IsFalse(pacer.TakeDrop(), "three cells away is queued, and goes first");
                pacer.TakeSlices();
                Assert.IsFalse(pacer.TakeDrop(), "one is left");
                pacer.TakeSlices();
                Assert.IsTrue(pacer.TakeDrop(), "the queue is empty");
            }
            finally
            {
                Object.DestroyImmediate(tile);
            }
        }

        [Test]
        public void MovingGrid_ComesNearWhole_AndStaysALittleFurther()
        {
            Assert.IsTrue(NearGrids.IsNear(NearGrids.ShowMetres, already: false));
            Assert.IsFalse(NearGrids.IsNear(NearGrids.ShowMetres + 1f, already: false));
            Assert.IsTrue(NearGrids.IsNear(NearGrids.KeepMetres, already: true));
            Assert.IsFalse(NearGrids.IsNear(NearGrids.KeepMetres + 1f, already: true));

            // All of it must be there by the time it is as near as the furthest station tile a client has.
            const float approach = 10f;
            const float sending = ObserverPacer.MostTicks / 30f;
            Assert.GreaterOrEqual(NearGrids.ShowMetres, (3 * TileChunk.ChunkSize) + (approach * sending));

            ShuttleGrid grid = new GameObject("Grid").AddComponent<ShuttleGrid>();
            try
            {
                NearGrids near = new();
                ShuttleGrid[] grids = { grid };
                Assert.IsTrue(near.Update(grids, new Vector3(NearGrids.ShowMetres - 1f, 0f, 0f)), "it came near");
                Assert.IsFalse(near.Update(grids, new Vector3(NearGrids.KeepMetres - 1f, 0f, 0f)), "it was near already");
                Assert.IsTrue(near.Contains(grid));
                near.Update(grids, new Vector3(NearGrids.KeepMetres + 1f, 0f, 0f));
                Assert.IsFalse(near.Contains(grid));

                // One about to jump there is sent beforehand.
                Vector3 far = new(1000f, 0f, 0f);
                grid.ServerBoundFor = new GridFrame(far, 0f);
                Assert.IsTrue(near.Update(grids, far));
                Assert.IsTrue(near.Contains(grid));
            }
            finally
            {
                Object.DestroyImmediate(grid.gameObject);
            }
        }

        [Test]
        public void APlayerInTheLobby_IsSentNothingOfTheStation()
        {
            GameObject lobbyPlayer = new("Player");
            GameObject tile = new("tile");
            HysteresisGridCondition condition = ScriptableObject.CreateInstance<HysteresisGridCondition>();
            try
            {
                // Both at the origin: only that the first object is no body keeps the tile away.
                NetworkConnection connection = new();
                typeof(NetworkConnection).GetProperty(nameof(NetworkConnection.FirstObject))!
                    .SetValue(connection, lobbyPlayer.AddComponent<NetworkObject>());
                condition.Initialize(tile.AddComponent<NetworkObject>());

                Assert.IsNotNull(connection.FirstObject);
                Assert.IsFalse(condition.ConditionMet(connection, currentlyAdded: false, out _));
            }
            finally
            {
                Object.DestroyImmediate(condition);
                Object.DestroyImmediate(tile);
                Object.DestroyImmediate(lobbyPlayer);
            }
        }

        [Test]
        public void GridConditionAsset_UsesHysteresis()
        {
            GridCondition asset = AssetDatabase.LoadAssetAtPath<GridCondition>(
                "Assets/FishNet/Runtime/Observing/Conditions/GridCondition/GridCondition.asset");

            Assert.IsInstanceOf<HysteresisGridCondition>(asset,
                "tile, door and machine prefabs reference this asset; without hysteresis every cell crossing respawns them");
        }
    }
}
