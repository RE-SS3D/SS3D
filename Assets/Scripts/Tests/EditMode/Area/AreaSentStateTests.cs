using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Area;
using SS3D.Systems.Tile;
using UnityEngine;

namespace EditorTests
{
    /// <summary>A room snapshot goes to clients again only when something in it changed.</summary>
    public class AreaSentStateTests
    {
        [Test]
        public void Take_SaysOnlyWhatChanged()
        {
            AreaSentState sent = new();
            Assert.IsTrue(sent.TakeNames(new ushort[] { 1, 2 }, new[] { "Bar", "Brig" }), "first");
            Assert.IsFalse(sent.TakeNames(new ushort[] { 1, 2 }, new[] { "Bar", "Brig" }), "same again");
            Assert.IsTrue(sent.TakeNames(new ushort[] { 1, 2 }, new[] { "Bar", "Bridge" }), "renamed");
            Assert.IsTrue(sent.TakeNames(new ushort[] { 1 }, new[] { "Bar" }), "one gone");

            Assert.IsTrue(sent.TakeProfiles(new ushort[] { 1 }, new[] { "a" }, new[] { "" }));
            Assert.IsFalse(sent.TakeProfiles(new ushort[] { 1 }, new[] { "a" }, new[] { "" }));
            Assert.IsTrue(sent.TakeProfiles(new ushort[] { 1 }, new[] { "a" }, new[] { "warm" }), "light profile");

            Assert.IsTrue(sent.TakeFloors(Tints(Color.red), Chunks(1, 1)));
            Assert.IsFalse(sent.TakeFloors(Tints(Color.red), Chunks(1, 1)));
            Assert.IsTrue(sent.TakeFloors(Tints(Color.blue), Chunks(1, 1)), "tint");
            Assert.IsTrue(sent.TakeFloors(Tints(Color.blue), Chunks(1, 2)), "a tile's room");
        }

        [Test]
        public void Forget_SendsEverythingAgain()
        {
            AreaSentState sent = new();
            ushort[] ids = { 1 };
            string[] names = { "Bar" };
            sent.TakeNames(ids, names);
            sent.TakeProfiles(ids, names, names);
            sent.TakeFloors(Tints(Color.red), Chunks(1));
            sent.Forget();
            Assert.IsTrue(sent.TakeNames(ids, names));
            Assert.IsTrue(sent.TakeProfiles(ids, names, names));
            Assert.IsTrue(sent.TakeFloors(Tints(Color.red), Chunks(1)));
        }

        private static List<(ushort, bool, Color)> Tints(Color tint) => new() { (1, true, tint) };

        private static List<(TileCoord, ushort[])> Chunks(params ushort[] ids) => new() { (new TileCoord(0, 0, 0), ids) };
    }
}
