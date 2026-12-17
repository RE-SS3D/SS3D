using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Bots;
using SS3D.Systems.Furniture;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Liquids;
using SS3D.Systems.Navigation;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests.Bots
{
    /// <summary>What a bot takes for mess, who works it, which doors it opens and how damaged it reads (bots.md §2, §3).</summary>
    public class BotRulesTests
    {
        private const byte Blood = 1;
        private const byte Water = 2;
        private const byte Lube = 3;
        private const float FilmLitres = 1.2f;

        private static readonly FloorLiquidTraits[] Kinds =
        {
            new(),
            new(1f, 1f, FloorLiquidDrying.Stains, 300f),
            new(0.5f, 1.3f, FloorLiquidDrying.DriesUp, 120f),
            new(1f, 1f, FloorLiquidDrying.Stays, 120f, FloorLiquidSlip.Lube),
        };

        private readonly List<GameObject> _objects = new();

        [TearDown]
        public void Cleanup()
        {
            foreach (GameObject go in _objects)
            {
                if (go != null)
                {
                    Object.DestroyImmediate(go);
                }
            }

            _objects.Clear();
        }

        [Test]
        public void WhatStainsIsMess_WaterAndLubeAreNot()
        {
            Assert.IsTrue(FloorMess.Any(Kinds, new FloorLiquidMix(Blood, 0.2f)));
            Assert.IsFalse(FloorMess.Any(Kinds, new FloorLiquidMix(Water, 0.2f)));
            Assert.IsFalse(FloorMess.Any(Kinds, new FloorLiquidMix(Lube, 0.2f)));
        }

        [Test]
        public void StandingWaterFloodsATile_DeepBloodDoesNot()
        {
            Assert.IsTrue(FloorMess.Flooded(Kinds, new FloorLiquidMix(Water, 5f), FilmLitres));
            Assert.IsFalse(FloorMess.Flooded(Kinds, new FloorLiquidMix(Water, 1f), FilmLitres));
            Assert.IsFalse(FloorMess.Flooded(Kinds, new FloorLiquidMix(Blood, 5f), FilmLitres));
        }

        [Test]
        public void LockedControls_AnswerToServiceOrScience()
        {
            Assert.IsTrue(new AccessMask(AccessLevel.Service).HasAny(BotAccess.Controls));
            Assert.IsTrue(new AccessMask(AccessLevel.Science).HasAny(BotAccess.Controls));
            Assert.IsFalse(new AccessMask(AccessLevel.Security).HasAny(BotAccess.Controls));
        }

        [Test]
        public void ItsCardOpensAJanitorsDoors()
        {
            GameObject door = new("BotTestDoor");
            _objects.Add(door);
            AirLockAccessGate gate = door.AddComponent<AirLockAccessGate>();

            gate.ServerSetRequiredAccess(new AccessMask(AccessLevel.Service), needsAll: true);
            Assert.IsTrue(gate.Allows(BotAccess.Doors));
            gate.ServerSetRequiredAccess(new AccessMask(AccessLevel.Security), needsAll: true);
            Assert.IsFalse(gate.Allows(BotAccess.Doors));
            gate.ServerSetEmergencyAccess(true);
            Assert.IsTrue(gate.Allows(BotAccess.Doors));
        }

        [Test]
        public void APathGoesThroughAShutDoorOnlyIfTheWalkerCanOpenIt()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            Vector3 position = new(3, 0, 3);
            TileMapTestUtilities.PlacePlenum(context, position);
            GameObject prefab = new("BotTestAirlock");
            prefab.AddComponent<PlacedTileObject>();
            _objects.Add(prefab);
            TileObjectSo airlock = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, "BotTestAirlock", prefab, "bot-rules-airlock");
            airlock.genericType = TileObjectGenericType.Door;
            Assert.IsTrue(context.Construction.TryPlaceTile(airlock, position, Direction.North, false).Success);
            Vector2Int cell = context.Query.WorldToTile(position, context.Map.MapId).Grid;

            Assert.IsFalse(new TileNavGrid(context.Map, context.Query, NavMode.Walker).IsPassableNow(cell));
            Assert.IsFalse(new TileNavGrid(context.Map, context.Query, NavMode.Walker, opensDoor: _ => false).IsPassableNow(cell));
            Assert.IsTrue(new TileNavGrid(context.Map, context.Query, NavMode.Walker, opensDoor: _ => true).IsPassableNow(cell));
        }

        [TestCase(0f, BotDamage.Pristine)]
        [TestCase(0.1f, BotDamage.Loose)]
        [TestCase(0.69f, BotDamage.Loose)]
        [TestCase(0.71f, BotDamage.VeryLoose)]
        public void DamageReadsAsTgsThreeLines(float lost, BotDamage expected) =>
            Assert.AreEqual(expected, BotDamageRules.For(lost));
    }
}
