using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    /// <summary>A real C4 set off in the middle of the test room, where its walls take too little force to break.</summary>
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Explosives)]
    public class ExplosivesScenarios : ScenarioFixture
    {
        private const string C4 = "d5222e435d7aa2d45b959a73ebc874c9";
        private const string HealthScanner = "e9f99df80a74fd242aa46e53c7ec0376";
        private const string PlasmaTank = "e3fb39f0a84acf541b6ee828550a1708";
        private const string Toolbox = "264ea51d92067c14ebc6633999afac78";
        private const string Medkit = "1e64a1c37be1f7c44a5d242d6ec6da10";
        private const float C4Yield = 180f;
        private const float C4Falloff = 45f;

        private static readonly Vector3 Epicenter = new(0f, 0f, -1f);

        /// <summary>
        /// One tile east of here a body has two metres to fly. With <see cref="OpenRunYield"/> and
        /// <see cref="OpenRunFalloff"/> it takes force 90, and the west window two tiles away takes 30, under glass's
        /// 32: a breach's wind would hold the body down.
        /// </summary>
        private static readonly Vector3 OpenRunEpicenter = new(-1f, 0f, -1f);
        private const float OpenRunYield = 150f;
        private const float OpenRunFalloff = 60f;

        /// <summary>The west window three tiles from <see cref="Epicenter"/>, where a C4 still carries force 45.</summary>
        private static readonly Vector3 WestWindow = new(-3f, 0f, -1f);

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        // Guards: one C4 strips floors without venting an undamaged room, a second breaches the cracked hull, and plenums beside bare cells draw so space does not show under the neighbouring floor (explosives-destruction §3, TileUnderfloorVisibility) · Not cheaper because: needs the real charge, atmos, FishNet observers and renderer state on a live host together
        [UnityTest]
        public IEnumerator C4_CracksFreshHullWithoutVenting_ThenASecondBlastBreachesIt()
        {
            ChangesRoom = true;
            Teleport(Body, new Vector3(5f, Body.transform.position.y, 1f));
            var diagonalOnly = new Vector3(2f, 0f, 1f);
            var sideRoom = new Vector3(5f, 0f, -1f);
            TileCoord epicenter = Coord(Epicenter);

            // Glass breaks at 32, so the charge would shatter the west window and vent the room. This scenario is
            // about floors: the window holds.
            Assert.IsTrue(Tiles.QueryService.TryGetOccupant(Coord(WestWindow), TileLayer.Turf, Direction.North, out ITileOccupant window),
                "The room has its west window");
            ((PlacedTileObject)window).ServerSetIntegrity(1000f, StructuralIntegrityStage.Intact);

            Item charge = SubSystems.Get<ItemSubSystem>().SpawnItem(C4, Epicenter + Vector3.up * 0.2f, Quaternion.identity);
            yield return Hold(0.5f);
            Assert.IsFalse(IsDrawn(Plenum(diagonalOnly)), "A plenum under an intact room stays hidden");

            typeof(TimedCharge).GetMethod("Detonate", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(charge.GetComponent<TimedCharge>(), null);
            SubSystems.Get<StructuralDamageSubSystem>().FlushBlastDemolition();
            Assert.IsTrue(IsDrawn(Plenum(diagonalOnly)), "The surrounding plenum shows at once: remote clients have no timed observer pass to fall back on");
            yield return Hold(3f);

            Assert.IsFalse(Tiles.QueryService.TryGetOccupant(epicenter, TileLayer.Turf, Direction.North, out _), "The floor at the charge is gone");
            Assert.AreEqual(StructuralIntegrityStage.Cracked, Plenum(Epicenter).IntegrityStage, "One charge cracks the plating");
            Assert.LessOrEqual(ScenarioAtmos.Read().MaxPressureDeviationKpa, 0.5f, "Cracked plating holds the room's air");
            Assert.IsTrue(Tiles.QueryService.TryGetOccupant(Coord(diagonalOnly), TileLayer.Turf, Direction.North, out _), "The corner keeps its floor");
            Assert.IsTrue(IsDrawn(Plenum(diagonalOnly)), "A diagonal bare cell keeps the plenum under this floor drawn");
            Assert.IsFalse(IsDrawn(Plenum(sideRoom)), "The side room stays fully covered");

            SubSystems.Get<StructuralDamageSubSystem>().ResolveBlast(epicenter, C4Yield, C4Falloff);
            SubSystems.Get<StructuralDamageSubSystem>().FlushBlastDemolition();

            Assert.IsTrue(Tiles.QueryService.TryGetOccupancy(epicenter, out TileOccupancy occupancy) && !occupancy.HasPlenum, "The second blast opens the hull");
            AtmosSimulation simulation = SubSystems.Get<AtmosSubSystem>().Simulation;
            yield return WaitFor(() => AtmosAreaSampler.TrySampleTile(Coord(diagonalOnly), simulation, out AtmosAreaSample corner)
                && corner.AveragePressureKpa < AtmosConstants.StandardPressure - 5f, "the room vents through the hole", 10f);
        }

        // Guards: a close blast destroys loose items with what they hold, leaves those further off (BlastLooseItems, explosives-destruction §3) · Not cheaper because: needs the real prefabs' containers, the tank's burst and item despawns on a live host
        [UnityTest]
        public IEnumerator CloseBlast_DestroysLooseItems_WithWhatTheyHold()
        {
            ChangesRoom = true;
            Teleport(Body, new Vector3(5f, Body.transform.position.y, 1f));
            Assert.IsTrue(Tiles.QueryService.TryGetOccupant(Coord(WestWindow), TileLayer.Turf, Direction.North, out ITileOccupant window));
            ((PlacedTileObject)window).ServerSetIntegrity(1000f, StructuralIntegrityStage.Intact);

            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            Vector3 beside = Epicenter + Vector3.right + (Vector3.up * 0.2f);
            var close = new List<Item>();
            foreach (string id in new[] { HealthScanner, PlasmaTank, Toolbox, Medkit })
            {
                close.Add(items.SpawnItem(id, beside + (Vector3.forward * (0.2f * (close.Count - 1.5f))), Quaternion.identity));
            }

            Item spare = items.SpawnItem(C4, Epicenter + Vector3.up * 0.2f, Quaternion.identity);
            Item far = items.SpawnItem(Toolbox, Epicenter + (Vector3.left * 2f) + (Vector3.up * 0.2f), Quaternion.identity);
            yield return Hold(0.5f);
            Item[] held = close.SelectMany(item => item.GetComponentsInChildren<AttachedContainer>(true))
                .SelectMany(container => container.Items).ToArray();

            SubSystems.Get<StructuralDamageSubSystem>().ResolveBlast(Coord(Epicenter), C4Yield, C4Falloff);

            yield return WaitFor(() => close.Concat(held).All(item => item == null), "everything beside the charge is destroyed", 2f);
            Assert.IsTrue(far != null, "A toolbox two tiles off, in the same open room, survives");
            Assert.IsTrue(spare == null, "A charge nobody armed goes like any item");
        }

        // Guards: force 100 destroys a loose item and 99 doesn't, and the nuke disk and an armed charge outlast both (BlastLooseItems, explosives-destruction §3) · Not cheaper because: only spawned items are gathered and destroyed
        [UnityTest]
        public IEnumerator LooseItems_GoFromForce100_ExceptTheDiskAndALiveCharge()
        {
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            Vector3 at = Epicenter + (Vector3.up * 0.2f);
            Item toolbox = items.SpawnItem(Toolbox, at, Quaternion.identity);
            Item disk = items.SpawnItem(Items.NuclearAuthenticationDisk, at + (Vector3.right * 0.2f), Quaternion.identity);
            Item charge = items.SpawnItem(C4, at + (Vector3.left * 0.2f), Quaternion.identity);
            try
            {
                yield return Hold(0.3f);
                typeof(TimedCharge).GetMethod("Arm", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(charge.GetComponent<TimedCharge>(), new object[] { "test" });
                Vector3 diskAt = disk.transform.position;

                Blast(99f);
                yield return Hold(0.1f);
                Assert.IsTrue(toolbox != null, "Force 99 leaves it");

                Blast(100f);
                yield return Hold(0.1f);
                Assert.IsTrue(toolbox == null, "Force 100 destroys it");
                Assert.IsTrue(charge != null, "An armed charge goes off by itself");
                Assert.IsTrue(disk != null, "The disk never leaves the station");
                Assert.Less(Vector3.Distance(diskAt, disk.transform.position), 0.5f, "and stays where it lay");
            }
            finally
            {
                foreach (Item item in new[] { toolbox, disk, charge })
                {
                    if (item != null) ItemLifecycle.ServerDelete(item);
                }
            }

            void Blast(float force)
            {
                var loose = new BlastLooseItems();
                // As part of a stronger blast: one under 100 gathers nothing.
                loose.Gather(Tiles.QueryService, Tiles.CurrentMap.MapId, C4Yield);
                var forces = new Dictionary<TileCoord, float>();
                for (int x = -1; x <= 1; x++)
                {
                    for (int z = -1; z <= 1; z++)
                    {
                        forces[Coord(Epicenter + new Vector3(x, 0f, z))] = force;
                    }
                }

                loose.Destroy(forces);
            }
        }

        // Guards: a blast throws a floored owner straight away from the epicenter through the physics authority · Not cheaper because: FishNet TargetRpc delivery and bone physics need a live body
        [UnityTest]
        public IEnumerator CloseBlast_KnocksDownAndThrowsOwnerAway()
        {
            ChangesRoom = true;
            EntityInvincibility.SetServer(Body.Owner.ClientId, true);
            try
            {
                Ragdoll ragdoll = Body.GetComponent<Ragdoll>();
                Vector3 start = OpenRunEpicenter + Vector3.right;
                Teleport(Body, new Vector3(start.x, Body.transform.position.y, start.z));
                yield return Hold(0.5f);

                SubSystems.Get<StructuralDamageSubSystem>().ResolveBlast(Coord(OpenRunEpicenter), OpenRunYield, OpenRunFalloff);
                Assert.AreEqual(BodyPresentationState.Collapsed, ragdoll.Presentation, "Force 90 floors the body");
                yield return Hold(0.6f);

                Assert.That(ragdoll.WindSamplePosition.x, Is.GreaterThan(start.x + 0.5f), "The body flies away from the charge");
                Assert.That(Mathf.Abs(ragdoll.WindSamplePosition.z - start.z), Is.LessThan(0.5f), "In a straight line");
                yield return WaitFor(() => ragdoll.Presentation == BodyPresentationState.Locomotion, "the body gets up afterwards", 8f);
            }
            finally
            {
                EntityInvincibility.ClearServer(Body.Owner.ClientId);
            }
        }

        // Guards: bones collide discretely, so BlastPush.MaxSpeed must not step them through a wall · Not cheaper because: needs real wall colliders and ragdoll physics
        [UnityTest]
        public IEnumerator FullSpeedLaunch_StopsAtAWall()
        {
            int x = (int)Epicenter.x;
            while (!(Tiles.QueryService.TryGetOccupancy(Coord(new Vector3(x, 0f, Epicenter.z)), out TileOccupancy tile) && tile.BlockedEdges != 0))
                Assert.Less(++x, 20, "The room has a wall to the east");

            Ragdoll ragdoll = Body.GetComponent<Ragdoll>();
            Teleport(Body, new Vector3(x - 2f, Body.transform.position.y, Epicenter.z));
            yield return Hold(0.5f);

            ragdoll.ServerApplyBlast(Vector3.right * BlastPush.MaxSpeed, knockdown: true);

            // A body collapses away from the wall after it hits, so where it ends up proves nothing.
            float furthest = float.MinValue;
            float start = Time.time;
            while (Time.time - start < 1f)
            {
                furthest = Mathf.Max(furthest, ragdoll.WindSamplePosition.x);
                yield return null;
            }

            Assert.That(furthest, Is.InRange(x - 0.75f, x + 0.5f), "The body reaches the wall and never passes it");
        }

        // Guards: force too low to floor anyone still shoves an upright owner, which is CharacterController motion and not bone physics · Not cheaper because: the controller path needs a live owned body
        [UnityTest]
        public IEnumerator DistantBlast_ShovesUprightOwner_WithoutKnockdown()
        {
            ChangesRoom = true;
            EntityInvincibility.SetServer(Body.Owner.ClientId, true);
            try
            {
                Ragdoll ragdoll = Body.GetComponent<Ragdoll>();
                Vector3 start = Epicenter + Vector3.right;
                Teleport(Body, new Vector3(start.x, Body.transform.position.y, start.z));
                yield return Hold(0.5f);
                start = ragdoll.WindSamplePosition;

                SubSystems.Get<StructuralDamageSubSystem>().ResolveBlast(Coord(Epicenter), 80f, 20f);
                yield return Hold(0.5f);

                Assert.AreEqual(BodyPresentationState.Locomotion, ragdoll.Presentation, "Force 60 leaves the body standing");
                Assert.That(ragdoll.WindSamplePosition.x, Is.GreaterThan(start.x + 0.3f), "The shove moves it away from the charge");
            }
            finally
            {
                EntityInvincibility.ClearServer(Body.Owner.ClientId);
            }
        }

        // Guards: a shove too weak to floor a body nobody owns still carries it as far as one with an owner, on its feet and with its controller off once it rests · Not cheaper because: the server's step of an unowned body needs the spawned dummy, FishNet's ticks and its CharacterController
        [UnityTest]
        public IEnumerator WeakBlast_ShovesUprightUnownedBody_OnItsFeet()
        {
            ChangesRoom = true;
            Teleport(Body, new Vector3(5f, Body.transform.position.y, 1f));
            Entity dummy = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(new Vector3(-1f, 0f, -1f), Quaternion.identity);
            yield return Hold(0.5f);
            Ragdoll ragdoll = dummy.GetComponent<Ragdoll>();
            Vector3 start = dummy.transform.position;
            const float Speed = 4f;

            ragdoll.ServerApplyBlast(Vector3.right * Speed, knockdown: false);
            yield return Hold(1.2f);

            Assert.AreEqual(BodyPresentationState.Locomotion, ragdoll.Presentation, "The shove leaves the dummy standing");
            float expected = Speed / BodyPushStep.ShoveDecayRate;
            Assert.That(dummy.transform.position.x - start.x, Is.EqualTo(expected).Within(0.2f), "The shove eases off over its distance");
            Assert.That(dummy.transform.position.z, Is.EqualTo(start.z).Within(0.05f), "It goes straight");
            Assert.IsFalse(dummy.GetComponent<CharacterController>().enabled, "An unowned body keeps its controller off between moves");
        }

        // Guards: nobody owns a combat dummy, so the server must run its knockdown and launch itself · Not cheaper because: the unowned authority fallback needs live bones
        [UnityTest]
        public IEnumerator CloseBlast_ThrowsUnownedBody()
        {
            ChangesRoom = true;
            Teleport(Body, new Vector3(5f, Body.transform.position.y, 1f));
            Vector3 start = OpenRunEpicenter + Vector3.right;
            Entity dummy = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(start, Quaternion.identity);
            yield return Hold(0.5f);
            Ragdoll ragdoll = dummy.GetComponent<Ragdoll>();
            start = ragdoll.WindSamplePosition;

            SubSystems.Get<StructuralDamageSubSystem>().ResolveBlast(Coord(OpenRunEpicenter), OpenRunYield, OpenRunFalloff);
            yield return Hold(0.6f);

            Assert.IsTrue(ragdoll.IsKnockedDown, "The dummy goes down");
            Assert.That(ragdoll.WindSamplePosition.x, Is.GreaterThan(start.x + 0.5f), "The server launched its bones");
        }

        // Guards: a charge stuck to a wall falls once that wall is destroyed, instead of hanging in the air (#213: a pile of C4 blew the wall from under a survivor) · Not cheaper because: needs the real attach interaction, tile removal and server physics on a live host
        [UnityTest]
        public IEnumerator AttachedCharge_FallsWhenItsWallIsDestroyed()
        {
            ChangesRoom = true;
            var wallPosition = new Vector3(0f, 0f, 2f);
            Assert.IsTrue(Tiles.QueryService.TryGetOccupant(Coord(wallPosition), TileLayer.Turf, Direction.North, out ITileOccupant occupant),
                "The room's north wall is there");
            var wall = (PlacedTileObject)occupant;
            Teleport(Body, new Vector3(0f, Body.transform.position.y, 0.6f));
            yield return Console.Expect("spawn C4 hand", "spawned in hand");
            yield return Hold(0.2f);
            TimedCharge charge = Object.FindObjectsByType<TimedCharge>(FindObjectsSortMode.None).Single();

            var narrations = new System.Collections.Generic.List<SS3D.Interactions.Interfaces.InteractionNarration>();
            void Narrated(SS3D.Interactions.Interfaces.InteractionNarration narration) => narrations.Add(narration);
            SS3D.Interactions.Interfaces.InteractionNarration.ServerNarrated += Narrated;
            try
            {
                string refusal = Body.GetComponent<InteractionController>().RunInteractionForTesting(
                    wall.gameObject, new Vector3(0f, 1.1f, 1.5f), "AttachInteraction", IntentType.Help);
                Assert.IsNull(refusal, refusal);
                yield return WaitFor(() => charge.Armed && charge.GetComponent<Item>().Container == null, "the charge is on the wall and armed");
            }
            finally
            {
                SS3D.Interactions.Interfaces.InteractionNarration.ServerNarrated -= Narrated;
            }

            // Those beside the operative notice the plant (action-messages.md §4: Close).
            Assert.AreEqual(1, narrations.Count(n => n.Key == SS3D.Systems.ActionMessages.ActionMessageKeys.PlantCharge
                && n.Actor == Body.NetworkObject && n.Level == (byte)SS3D.Systems.ActionMessages.ActionVisibility.Close),
                "Planting narrates one Close line with the planter as actor");
            yield return Hold(0.5f);
            float stuckHeight = charge.transform.position.y;
            Assert.Greater(stuckHeight, 0.5f, "The charge sits on the wall, above the floor");

            Tiles.Construction.TryClearTile(Tiles.QueryService.TileToWorld(Coord(wallPosition)), TileLayer.Turf, Direction.North);
            yield return WaitFor(() => charge.transform.position.y < stuckHeight - 0.4f, "the charge falls once its wall is gone", 3f);
        }

        // Guards: a charge sticks to an airlock's door, as ops breach doors as well as walls. The airlock's own interaction target (AirLockOpener) must name the airlock, or held tools can't find it (#1580) · Not cheaper because: needs the real attach interaction against the test room's airlock on a live host
        [UnityTest]
        public IEnumerator Charge_AttachesToAnAirlock()
        {
            ChangesRoom = true;
            SS3D.Systems.Furniture.AirLockOpener door = Object.FindObjectsByType<SS3D.Systems.Furniture.AirLockOpener>(FindObjectsSortMode.None).SingleOrDefault();
            Assert.IsNotNull(door, "The test room has one airlock");
            Vector3 doorPosition = door.transform.position;
            float towardMainRoom = Mathf.Sign(ScenarioAtmos.MainRoom.center.x - doorPosition.x);
            Teleport(Body, new Vector3(doorPosition.x + (0.8f * towardMainRoom), Body.transform.position.y, doorPosition.z));
            yield return Console.Expect("spawn C4 hand", "spawned in hand");
            yield return Hold(0.2f);
            TimedCharge charge = Object.FindObjectsByType<TimedCharge>(FindObjectsSortMode.None).Single();

            string refusal = Body.GetComponent<InteractionController>().RunInteractionForTesting(
                door.gameObject, doorPosition + new Vector3(0.4f * towardMainRoom, 1.1f, 0f), "AttachInteraction", IntentType.Help); // on the door's face: its slabs are 0.8 m deep
            Assert.IsNull(refusal, refusal);
            yield return WaitFor(() => charge.Armed && charge.GetComponent<Item>().Container == null, "the charge is on the door and armed");
            Assert.Greater(charge.transform.position.y, 0.5f, "The charge sits on the door, above the floor");
        }

        // Guards: the map editor's item delete removes the item clicked, not another of the same kind within a metre (#213: a C4 in a pile "could not be deleted") · Not cheaper because: TileMap item tracking only exists on a loaded map
        [UnityTest]
        public IEnumerator ItemDelete_InAPile_RemovesTheClickedItem()
        {
            Item[] pile = Enumerable.Range(0, 3).Select(i =>
            {
                var position = new Vector3(-1f + (0.3f * i), 0.1f, 0f);
                Item item = SubSystems.Get<ItemSubSystem>().SpawnItem(C4, position, Quaternion.identity);
                Tiles.Construction.TryPlaceItem((ItemObjectSo)Tiles.GetAsset(item.Asset), position, Quaternion.identity, item.gameObject);
                return item;
            }).ToArray();
            yield return Hold(0.5f);

            Tiles.Construction.TryClearItem(pile[1].transform.position, (ItemObjectSo)Tiles.GetAsset(pile[1].Asset));
            yield return WaitFor(() => pile[1] == null, "the clicked charge is deleted");
            Assert.IsTrue(pile[0] != null && pile[2] != null, "Its neighbours stay");
        }

        // Guards: a plain click on a C4 picks it up, never arms it, as far out as Arm itself reaches (every hand verb shares one reach) · Not cheaper because: needs the real C4 prefab's verbs and a body's hand reach
        [UnityTest]
        public IEnumerator C4_AtAnyReach_AClickPicksItUpRatherThanArmIt()
        {
            Teleport(Body, new Vector3(Epicenter.x, Body.transform.position.y, Epicenter.z));
            EmptyHands(Body);
            yield return null;
            Hand hand = Body.GetComponent<HumanInventory>().Hands.SelectedHand;
            Vector3 forward = Vector3.ProjectOnPlane(Body.transform.forward, Vector3.up).normalized;

            // Distances from the hand's reach origin; it reaches 1.5 m.
            Vector3 OnFloor(float metres)
            {
                Vector3 position = hand.ReachOrigin + (forward * metres);
                position.y = Body.transform.position.y + 0.1f;
                return position;
            }

            Item far = SubSystems.Get<ItemSubSystem>().SpawnItem(C4, OnFloor(1.3f), Quaternion.identity);
            Item near = SubSystems.Get<ItemSubSystem>().SpawnItem(C4, OnFloor(0.45f), Quaternion.identity);
            yield return Hold(0.3f);

            foreach (Item charge in new[] { far, near })
            {
                List<InteractionEntry> viable = ViableEntries(charge.gameObject);
                CollectionAssert.Contains(viable.Select(e => e.Interaction.Id.Name).ToList(), "ArmInteraction", "Arm is in the radial menu");
                int click = InteractionPipeline.DefaultIndex(viable);
                Assert.GreaterOrEqual(click, 0, "A click on a charge in reach does something");
                Assert.AreEqual("PickupInteraction", viable[click].Interaction.Id.Name, "it picks the charge up");
            }
        }

        private List<InteractionEntry> ViableEntries(GameObject target) =>
            InteractionDiscovery.GetViableInteractionsFromTarget(
                Body.GetComponent<HumanInventory>().Hands.GetActiveInteractionSource(), target,
                target.transform.position, IntentType.Help, out _);

        private static TileCoord Coord(Vector3 position) => Tiles.QueryService.WorldToTile(position, Tiles.CurrentMap.MapId);

        private static PlacedTileObject Plenum(Vector3 position)
        {
            Assert.IsTrue(Tiles.QueryService.TryGetOccupant(Coord(position), TileLayer.Plenum, Direction.North, out ITileOccupant occupant),
                $"A plenum exists at {position}");
            return (PlacedTileObject)occupant;
        }

        private static bool IsDrawn(PlacedTileObject tile) => tile.GetComponentsInChildren<Renderer>(true)
            .Any(renderer => renderer.enabled && !renderer.forceRenderingOff);
    }
}
