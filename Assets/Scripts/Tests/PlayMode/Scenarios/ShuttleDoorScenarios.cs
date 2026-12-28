using System.Collections;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Furniture;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    /// <summary>An airlock aboard a shuttle opens for whoever comes to it, wherever the shuttle has flown.</summary>
    [Category(TestCategories.Scenarios)]
    public sealed class ShuttleDoorScenarios : ShuttleFixture
    {
        [UnityTest]
        public IEnumerator AnAirlockAboard_OpensForABot_BeforeAndAfterTheFlight()
        {
            ChangesRoom = true;
            BuildShuttle(new Vector3(40.3f, 0f, 30.6f), 33f);
            Assert.IsTrue(Hull.PlaceTileObject((TileObjectSo)Tiles.GetAsset("ShuttleAirlock"), new Vector3(0f, 0f, -Wall), Direction.North, true, true, false, out GameObject placed),
                "the airlock places in the hull");
            AirLockOpener door = placed.GetComponent<AirLockOpener>();
            // Nothing powers this hull; a door without a consumer runs.
            PrivateFields.Set(door, "_powerConsumer", null);
            yield return Hold(0.5f);
            Assert.IsTrue(door.IsPowered, "the door runs");

            var bot = new Bot(Hull.Frame);
            SceneRegistry<IAirLockPasser>.Register(bot);
            try
            {
                yield return OpensFor(bot, door, "where it was built");
                yield return Fly(new Vector3(25f, 0f, -14f), 71f, 2f);
                yield return OpensFor(bot, door, "where it flew to");
            }
            finally
            {
                SceneRegistry<IAirLockPasser>.Unregister(bot);
            }
        }

        private IEnumerator OpensFor(Bot bot, AirLockOpener door, string where)
        {
            bot.Aboard = new Vector3(0f, 0f, 1f);
            yield return WaitFor(() => !door.IsOpen, $"it is shut with nobody by it, {where}", 10f);
            bot.Aboard = new Vector3(0f, 0f, 1f - Wall);
            yield return WaitFor(() => door.IsOpen, $"it opens for the bot beside it, {where}", 2f);
        }

        private sealed class Bot : IAirLockPasser
        {
            private readonly MapFrame _frame;

            public Bot(MapFrame frame) => _frame = frame;

            public Vector3 Aboard { get; set; } = new(0f, 0f, 1f);

            public Vector3 Position => _frame.ToWorld(Aboard);

            public AccessMask Access => default;

            public bool Passing => true;
        }
    }
}
