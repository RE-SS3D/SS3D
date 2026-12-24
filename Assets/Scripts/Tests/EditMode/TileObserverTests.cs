using System.Collections.Generic;
using System.Linq;
using FishNet.Component.Observing;
using NUnit.Framework;
using SS3D.Systems.Networking;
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
