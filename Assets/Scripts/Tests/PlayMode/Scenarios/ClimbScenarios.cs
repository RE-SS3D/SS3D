using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Assembly;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Shoving;
using SS3D.Systems.Furniture;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Restraints;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Testing;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: climbing tables (catalog U45): the menu's climb puts a body on top, stuck a moment, free to walk on to the next table
    // and off the edge; a disposal bin is no step up from there; a step away stops it; cuffs double it; a shove floors the
    // climber; glass breaks under them, or under a corpse; a table that goes drops them; a dropped item stops it, a lost one
    // doesn't leave it stuck; no way through a glass pane; no shot over a window or a pane, from another table
    // or from the floor; an idle table runs nothing · Not cheaper because: the interaction's clock, the predicted movement step,
    // real tile colliders and the owner's keys only meet on spawned, networked objects
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Climb)]
    public sealed class ClimbScenarios : ScenarioFixture
    {
        private const float TableTop = 0.75f;
        private static readonly Vector3 TableCell = Vector3.zero;
        private static readonly Vector3 NextCell = Vector3.left; // An air vent takes the other side.
        private static readonly Vector3 Beside = new(0f, 0f, -1.1f);

        private Keyboard _keyboard;

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        private float Feet => Body.transform.position.y;

        [UnityTest]
        public IEnumerator Climbs_StandsStuck_CrossesToTheNextTable_AndStepsOff()
        {
            ChangesRoom = true;
            Climbable table = PlaceTable(AssemblyNames.TableSteel, TableCell);
            PlaceTable(AssemblyNames.TableSteel, NextCell);
            yield return StandBeside();

            Walk(Vector3.forward);
            yield return Hold(0.8f);
            Walk(Vector3.zero);
            Assert.Less(Feet, 0.1f, "nobody walks up onto a table");
            yield return Hold(0.3f);

            float began = Time.time;
            Assert.IsNull(Climb(table));
            yield return WaitFor(() => table.Phase == ClimbPhase.Climbing, "the climb begins");
            yield return Hold(1f);
            Assert.Less(Feet, 0.1f, "their feet are still on the floor");
            yield return WaitFor(() => Feet > TableTop - 0.05f, "they are on top", 4f);
            Assert.That(Time.time - began, Is.InRange(1.8f, 3f), "it takes two seconds");
            Assert.AreEqual(ClimbPhase.Recovering, table.Phase);
            Assert.IsTrue(table.HasBodyOnTop);

            Vector3 landed = Body.transform.position;
            Walk(Vector3.left);
            yield return Hold(1.2f);
            Assert.Less(Vector3.Distance(Body.transform.position, landed), 0.06f, "they can't walk yet");
            yield return WaitFor(() => Body.transform.position.x < -0.9f, "then they cross to the next table", 4f);
            Assert.AreEqual(TableTop, Feet, 0.05f, "without coming down");
            Assert.AreEqual(ClimbPhase.None, table.Phase);
            Assert.IsFalse(table.GetComponent<SleepingUpdate>().enabled, "the table runs nothing between climbs");

            Walk(Vector3.back);
            yield return WaitFor(() => Feet < 0.05f, "they step off the edge", 3f);
            Walk(Vector3.zero);
            yield return Hold(0.3f);
            Assert.AreEqual(0f, Feet, 0.05f);
            Assert.IsFalse(Body.GetComponent<Ragdoll>().IsKnockedDown, "stepping off doesn't hurt");
        }

        [UnityTest]
        public IEnumerator OnATable_ADisposalBinIsNoStepUp()
        {
            ChangesRoom = true;
            PlaceTable(AssemblyNames.TableSteel, TableCell);
            Place("DisposalBin", NextCell);
            yield return StandBeside();
            BodyMover.ServerTeleport(Body.gameObject, TableCell + (Vector3.up * TableTop), Quaternion.LookRotation(Vector3.left));
            yield return Hold(0.3f);
            Assert.AreEqual(TableTop, Feet, 0.05f);

            Walk(Vector3.left);
            for (float until = Time.time + 1.2f; Time.time < until;)
            {
                yield return null;
                Assert.Less(Feet, ClimbRules.HighestStand, "they stay under the bin's top");
            }

            Assert.Greater(Body.transform.position.x, -0.75f, "the bin stops them");
        }

        [UnityTest]
        public IEnumerator AStepAway_StopsTheClimb()
        {
            ChangesRoom = true;
            Climbable table = PlaceTable(AssemblyNames.TableWood, TableCell);
            yield return StandBeside();
            Assert.IsNull(Climb(table));
            yield return WaitFor(() => table.Phase == ClimbPhase.Climbing, "the climb begins");
            yield return Hold(0.5f);

            Walk(Vector3.back);
            yield return WaitFor(() => table.Phase == ClimbPhase.None, "walking off stops it", 1f);
            Walk(Vector3.zero);
            yield return Hold(2f);
            Assert.Less(Feet, 0.05f, "and it doesn't finish later");
        }

        [UnityTest]
        public IEnumerator DroppingWhatTheyHold_StopsTheClimb_AndFreesTheTable()
        {
            ChangesRoom = true;
            Climbable table = PlaceTable(AssemblyNames.TableSteel, TableCell);
            yield return StandBeside();
            Hand hand = Take(Items.Crowbar);
            yield return Hold(0.3f);
            Assert.IsNull(Climb(table));
            yield return WaitFor(() => table.Phase == ClimbPhase.Climbing, "the climb begins with an item in hand");
            yield return Hold(0.6f);
            hand.CmdDropHeldItem();
            yield return WaitFor(() => hand.ItemInHand == null, "the item is dropped", 1f);
            yield return WaitFor(() => table.Phase == ClimbPhase.None, "which stops the climb", 0.5f);
            yield return Hold(2f);
            Assert.Less(Feet, 0.05f, "and it doesn't finish later");
            Assert.IsFalse(ClimbRegistry.TryGetTopOf(Body.gameObject, out _), "nor keep them in its pose");

            Assert.IsNull(Climb(table));
            yield return WaitFor(() => Feet > TableTop - 0.05f, "the table can be climbed again", 4f);
        }

        [UnityTest]
        public IEnumerator AClimbWhoseItemIsGone_EndsByItself()
        {
            ChangesRoom = true;
            Climbable table = PlaceTable(AssemblyNames.TableSteel, TableCell);
            yield return StandBeside();
            Hand hand = Take(Items.Crowbar);
            yield return Hold(0.3f);
            Assert.IsNull(Climb(table));
            yield return WaitFor(() => table.Phase == ClimbPhase.Climbing, "the climb begins with an item in hand");
            yield return Hold(0.6f);
            hand.ItemInHand.Delete();
            yield return WaitFor(() => table.Phase == ClimbPhase.None, "it ends", 3.5f);
            Assert.Less(Feet, 0.05f, "on the floor");
            Assert.IsNull(Climb(table));
            yield return WaitFor(() => Feet > TableTop - 0.05f, "and the table can be climbed again", 4f);
        }

        [UnityTest]
        public IEnumerator AGlassPane_IsClimbedRoundAndNotThrough()
        {
            ChangesRoom = true;
            Climbable table = PlaceTable(AssemblyNames.TableSteel, TableCell);
            Place(GlassPaneRules.AssetName, TableCell, Direction.West);
            yield return StandBeside();
            Teleport(Body, new Vector3(-1.1f, Body.transform.position.y, 0f));
            yield return Hold(0.4f);
            HumanoidBodyStateMachine body = Body.GetComponent<HumanoidBodyStateMachine>();
            Assert.IsTrue(table.CanStart(body), "they are near enough to climb");
            Assert.IsFalse(table.ServerBegin(body), "but not through the glass");
            Assert.AreEqual(ClimbPhase.None, table.Phase);

            // Off the south-west corner, further past the glazed side than the open one, clicking the open one's edge.
            Teleport(Body, new Vector3(-1f, Body.transform.position.y, -0.85f));
            yield return Hold(0.4f);
            Assert.IsNull(Climb(table, new Vector3(0f, TableTop, -0.45f)));
            yield return WaitFor(() => table.Phase == ClimbPhase.Climbing, "they climb by the open side");
            yield return Hold(0.4f);
            Assert.Less(Body.transform.position.z, -0.5f, "and stand there");
            Assert.Greater(Body.transform.position.x, -0.5f, "not at the glass");
            yield return WaitFor(() => Feet > TableTop - 0.05f, "they are on top", 4f);
        }

        [UnityTest]
        public IEnumerator ACorpseOnATable_IsSomeoneOnIt()
        {
            ChangesRoom = true;
            Climbable table = PlaceTable(AssemblyNames.TableSteel, TableCell);
            yield return StandBeside();
            FurnitureAssembly assembly = table.GetComponent<FurnitureAssembly>();
            Assert.IsTrue(assembly.IsSurfaceClear, "nobody is on it yet");
            Entity dummy = SpawnDummy(TableCell + (Vector3.up * TableTop));
            yield return Hold(2f); // killing a body the frame it spawns throws (entities Pitfalls)
            Assert.IsTrue(table.HasBodyOnTop, "they stand on it");
            yield return Kill(dummy);
            Assert.IsTrue(table.HasBodyOnTop, "they lie on it");
            Assert.IsFalse(assembly.IsSurfaceClear, "so it isn't taken apart under them");
        }

        [UnityTest]
        public IEnumerator ACorpsePutOnAGlassTable_BreaksIt()
        {
            ChangesRoom = true;
            Climbable table = PlaceTable(AssemblyNames.TableGlass, TableCell);
            yield return StandBeside();
            Entity dummy = SpawnDummy(new Vector3(-1.5f, Body.transform.position.y, 0f));
            yield return Hold(2f);
            yield return Kill(dummy);
            Assert.IsTrue(table.Exists, "beside it, it does nothing");
            Vector3 way = TableCell + (Vector3.up * (TableTop + 0.35f)) - dummy.GetComponent<BodyDraggable>().Hips.position;
            Rigidbody[] bones = dummy.GetComponentsInChildren<RagdollPart>().Select(part => part.GetComponent<Rigidbody>()).ToArray();
            Vector3[] to = bones.Select(bone => bone.transform.position + way).ToArray();
            for (int i = 0; i < bones.Length; i++)
            {
                bones[i].transform.position = to[i];
                bones[i].linearVelocity = Vector3.zero;
                bones[i].WakeUp();
            }

            yield return WaitFor(() => table == null || !table.Exists, "the glass breaks", 4f);
        }

        [UnityTest]
        public IEnumerator FromATable_AShotGoesOverNoWindow()
        {
            ChangesRoom = true;
            Vector3 far = TableCell + (Vector3.back * 2f);
            PlaceTable(AssemblyNames.TableSteel, TableCell);
            PlaceTable(AssemblyNames.TableSteel, far);
            yield return StandBeside();
            BodyMover.ServerTeleport(Body.gameObject, TableCell + (Vector3.up * TableTop), Quaternion.LookRotation(Vector3.back));
            Entity dummy = SpawnDummy(far + (Vector3.up * TableTop));
            yield return Hold(1f);
            Assert.AreEqual(TableTop, Feet, 0.05f);
            Vector3 eye = Body.GetComponent<CombatInteractionNetwork>().ServerEyePosition();
            Assert.Greater(eye.y, StationBounds.LowWallTop, "their eyes are above the wall tops");
            Vector3 from = ClimbRules.ShotOrigin(eye, CombatAimRay.FallbackEyeHeight);
            Vector3 head = dummy.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Head).position;
            Assert.Greater(head.y, StationBounds.LowWallTop, "and so is the head they aim at");
            Assert.IsTrue(Shoot(from, head), "with nothing between, the shot lands");

            // In the floor's place, as a window built from its frame ends up.
            Assert.IsTrue(Tiles.Construction.TryPlaceTile((TileObjectSo)Tiles.GetAsset("DualGridSteelWindow"), TableCell + Vector3.back,
                Direction.North, replaceExisting: true, skipBuildCheck: true).Success, "the window is placed");
            yield return Hold(0.5f);
            Assert.IsFalse(Shoot(from, head), "a window between stops it");
            Assert.IsFalse(Shoot(from, dummy.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Spine).position), "at the chest too");
        }

        [UnityTest]
        public IEnumerator FromTheFloor_AShotGoesOverNoPaneBesideThem()
        {
            ChangesRoom = true;
            Vector3 cell = TableCell + Vector3.forward;
            PlaceTable(AssemblyNames.TableSteel, cell);
            yield return StandBeside();
            Teleport(Body, new Vector3(0f, Body.transform.position.y, cell.z - 4f));
            Entity dummy = SpawnDummy(cell + (Vector3.up * TableTop));
            yield return Hold(1f);
            Vector3 from = ClimbRules.ShotOrigin(Body.GetComponent<CombatInteractionNetwork>().ServerEyePosition(), CombatAimRay.FallbackEyeHeight);
            Vector3 forehead = dummy.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Head).position + (Vector3.up * 0.15f);
            Assert.Greater(forehead.z - from.z, 3.5f, "they shoot from four tiles away");
            Assert.IsTrue(Shoot(from, forehead), "with nothing between, the shot lands");

            GameObject pane = Place(GlassPaneRules.AssetName, cell, Direction.South);
            yield return Hold(0.5f);
            Collider[] glass = pane.GetComponentsInChildren<Collider>();
            Assert.IsTrue(glass.Any(part => part.Raycast(new Ray(from, Vector3.forward), out _, 5f)), "the pane stands between them");
            Assert.IsFalse(glass.Any(part => part.Raycast(new Ray(from, forehead - from), out _, 5f)), "and the straight line passes above it");
            Assert.IsFalse(Shoot(from, forehead), "yet it stops the shot");
        }

        [UnityTest]
        public IEnumerator InHandcuffs_ItTakesTwiceAsLong()
        {
            ChangesRoom = true;
            Climbable table = PlaceTable(AssemblyNames.TablePoker, TableCell);
            yield return StandBeside();
            Assert.IsTrue(Body.GetComponent<BodyRestraint>().ServerCuff());
            yield return Hold(0.3f);
            Assert.IsNull(Climb(table));
            float began = Time.time;
            yield return WaitFor(() => Feet > TableTop - 0.05f, "they get up in cuffs", 6f);
            Assert.That(Time.time - began, Is.InRange(3.8f, 5f));
        }

        [UnityTest]
        public IEnumerator AShove_FloorsAClimber()
        {
            ChangesRoom = true;
            Climbable table = PlaceTable(AssemblyNames.TableSteel, TableCell);
            yield return StandBeside();
            Entity shover = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(Beside + (Vector3.right * 1.1f), Quaternion.LookRotation(Vector3.left));
            yield return Hold(0.3f);
            Assert.IsNull(Climb(table));
            yield return WaitFor(() => table.Phase == ClimbPhase.Climbing, "the climb begins");
            yield return Hold(0.8f);

            new BodyShove(Body.GetComponent<BodyDraggable>()).ServerShove(shover.transform, Vector3.left);
            yield return WaitFor(() => Body.GetComponent<Ragdoll>().IsKnockedDown, "they are floored", 1f);
            Assert.AreEqual(ClimbPhase.None, table.Phase);
            yield return Hold(0.5f);
            yield return GetsUpWithoutAJump();
            Assert.Less(Feet, 0.3f, "they never got up there");
        }

        [UnityTest]
        public IEnumerator AGlassTable_BreaksUnderThem()
        {
            ChangesRoom = true;
            Climbable table = PlaceTable(AssemblyNames.TableGlass, TableCell);
            yield return StandBeside();
            HumanHealthController health = Body.GetComponent<HumanHealthController>();
            float legs = health.GetZoneBruteFraction(BodyZone.LeftLeg) + health.GetZoneBruteFraction(BodyZone.RightLeg);
            Assert.IsNull(Climb(table));
            yield return WaitFor(() => table == null || !table.Exists, "the glass breaks", 5f);
            yield return WaitFor(() => Body.GetComponent<Ragdoll>().IsKnockedDown, "they fall through", 1f);
            Assert.Greater(health.GetZoneBruteFraction(BodyZone.LeftLeg) + health.GetZoneBruteFraction(BodyZone.RightLeg), legs, "cut");
            yield return WaitFor(() => Feet < 0.2f, "to the floor", 2f);
            yield return Hold(0.5f);
            yield return GetsUpWithoutAJump();
            Assert.Less(Feet, 0.2f);
        }

        [UnityTest]
        public IEnumerator ATableThatGoes_DropsWhoStandsOnIt()
        {
            ChangesRoom = true;
            Climbable table = PlaceTable(AssemblyNames.TableSteel, TableCell);
            yield return StandBeside();
            Assert.IsNull(Climb(table));
            yield return WaitFor(() => table.Phase == ClimbPhase.Recovering, "they are up and still stuck", 4f);
            yield return Hold(0.3f);
            TileCoord at = Tiles.QueryService.WorldToTile(TableCell, Tiles.CurrentMap.MapId);
            Assert.IsTrue(SubSystems.Get<StructuralDamageSubSystem>().TryApplyStructuralDamage(at, 100000f, StructuralDamageSource.Console));
            yield return WaitFor(() => Feet < 0.35f, "they drop, though they can't walk", 1.5f);
        }

        [UnityTest]
        public IEnumerator KnockedDownOnATable_TheyGetUpOnItOrBesideIt()
        {
            ChangesRoom = true;
            Climbable table = PlaceTable(AssemblyNames.TableSteel, TableCell);
            PlaceTable(AssemblyNames.TableSteel, NextCell);
            yield return StandBeside();
            Assert.IsNull(Climb(table));
            yield return WaitFor(() => Feet > TableTop - 0.05f, "they are on top", 4f);
            yield return Hold(0.5f);
            Assert.AreEqual(ClimbPhase.Recovering, table.Phase, "they are still getting their balance");

            Body.GetComponent<Ragdoll>().ServerKnockdown(2f);
            yield return WaitFor(() => Body.GetComponent<Ragdoll>().IsKnockedDown, "they are floored", 1f);
            yield return WaitFor(() => table.Phase == ClimbPhase.None, "and the table is free for the next one", 1f);
            yield return GetsUpWithoutAJump();
            yield return Hold(1f);
            Vector3 stood = Body.transform.position;
            Debug.Log($"[Climb] got up at {stood}");
            Assert.IsTrue(Mathf.Abs(stood.y - TableTop) < 0.06f || Mathf.Abs(stood.y) < 0.06f, $"on the table or the floor, not at {stood}");

            Walk(Vector3.back);
            yield return WaitFor(() => Vector3.Distance(Body.transform.position, stood) > 1f, "and they are not caught in the table", 3f);
            Walk(Vector3.zero);
            yield return WaitFor(() => Feet < 0.05f, "down on the floor", 1f);
        }

        /// <summary>From lying on the floor to standing, the hips as drawn never jump: they did, back into the climb's last pose.</summary>
        private IEnumerator GetsUpWithoutAJump()
        {
            Ragdoll ragdoll = Body.GetComponent<Ragdoll>();
            Transform hips = Body.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Hips);
            yield return null;
            float start = Time.time, stoodAt = 0f;
            Vector3 last = hips.position;
            while (stoodAt == 0f || Time.time - stoodAt < 0.6f)
            {
                // Read before this frame's animation, so it is the pose last drawn. (The end of a frame never comes in batchmode.)
                yield return null;
                float speed = Vector3.Distance(hips.position, last) / Mathf.Max(Time.deltaTime, 0.02f);
                Assert.Less(speed, 8f, $"the hips move smoothly, {Time.time - start:F2} s in");
                last = hips.position;
                stoodAt = stoodAt == 0f && !ragdoll.IsKnockedDown ? Time.time : stoodAt;
                Assert.Less(Time.time - start, 12f, "they get up");
            }
        }

        private static Entity SpawnDummy(Vector3 at) => SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(at, Quaternion.identity);

        private static IEnumerator Kill(Entity dummy)
        {
            dummy.GetComponent<Human>().Kill();
            yield return WaitFor(() => dummy.GetComponent<Ragdoll>().Presentation == BodyPresentationState.Dead, "the dummy dies");
            yield return Hold(1.5f);
        }

        private bool Shoot(Vector3 from, Vector3 at) => RangedHitscanResolver.TryResolveShot(new Ray(from, at - from),
            RangedWeaponProfile.SecurityPistol, 0f, new System.Random(1), Body.GetComponent<HumanHealthController>(),
            out _, out _, out _, out _, out bool hitLiving, out _, out _, out _, out _, out _) && hitLiving;

        /// <summary>Puts a new item in the selected hand, so the climb is begun with it.</summary>
        private Hand Take(string itemId)
        {
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            Item item = SubSystems.Get<ItemSubSystem>().SpawnItem(itemId, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(hand.Container.AddItem(item), $"{itemId} fits in the hand");
            return hand;
        }

        private string Climb(Climbable table) => Climb(table, TableCell + (Vector3.up * TableTop));

        private string Climb(Climbable table, Vector3 point) => Body.GetComponent<InteractionController>()
            .RunInteractionForTesting(table.gameObject, point, "ClimbInteraction", IntentType.Help);

        /// <summary>Holds the one or two movement keys that go nearest <paramref name="way"/> as the camera stands now; zero lets go.</summary>
        private void Walk(Vector3 way)
        {
            KeyboardState keys = way == Vector3.zero ? new KeyboardState() : new KeyboardState(WalkLineFinder.KeysFor(way));
            InputSystem.QueueStateEvent(_keyboard, keys);
            _keyboard.MakeCurrent();
        }

        private IEnumerator StandBeside()
        {
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            _keyboard = InputSystem.AddDevice<Keyboard>("ClimbScenarioKeyboard");
            EmptyHands(Body);
            Teleport(Body, new Vector3(Beside.x, Body.transform.position.y, Beside.z));
            Body.transform.rotation = Quaternion.LookRotation(Vector3.forward);
            yield return Hold(0.4f);
        }

        private static Climbable PlaceTable(string asset, Vector3 cell)
        {
            Climbable table = Place(asset, cell).GetComponent<Climbable>();
            Assert.IsNotNull(table, $"{asset} can be climbed");
            return table;
        }

        private static GameObject Place(string asset, Vector3 cell, Direction facing = Direction.North)
        {
            PlaceResult placed = Tiles.Construction.TryPlaceTile((TileObjectSo)Tiles.GetAsset(asset), cell, facing, replaceExisting: false);
            Assert.IsTrue(placed.Success, $"{asset} is placed at {cell}");
            return placed.Instance;
        }
    }
}
