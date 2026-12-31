#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Assembly;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Furniture;
using SS3D.Systems.Interactions;
using SS3D.Systems.Interactions.UI;
using SS3D.Systems.Inventory.Restraints;
using SS3D.Systems.Tile;
using SS3D.Tests.Recording;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Tests.Recordings
{
    /// <summary>
    /// Climbing onto tables (catalog U45): the climb from the right-click menu, walking on to the next table and off the edge, a
    /// shove halfway up, a glass table, a bin that is too high, and climbing with a hand full or in cuffs.
    /// </summary>
    public sealed class ClimbRecording : Recording.Recording
    {
        // RuntimeStation's Crew Quarters: open floor from x 5 to 15 and z -12 to -2.
        private static readonly Vector3 Mark = new(9f, 0f, -7f);
        private static readonly Vector3 TableCell = new(10f, 0f, -7f);
        private static readonly Vector3 NextCell = new(11f, 0f, -7f);
        private static readonly Vector3 SideCell = new(10f, 0f, -6f);
        private const float TableTop = 0.75f;

        /// <summary>Longest a fall and the getting up after it take.</summary>
        private const float OnFeetSeconds = 12f;

        // Further off and higher than a standing body needs: it ends with its head at 2.5 m. The camera stays put, as the climb moves
        // the root in two jumps that only the pose smooths over.
        private static readonly Shot[] ClimbShots = { new("Side", 90f, 6f, 3.1f, 0f), new("Behind", -135f, 16f, 3.1f, 0f), Shot.GameView };
        private static readonly Shot[] WalkShots = { new("Side", 90f, 8f, 3.5f, 0f), new("Front", 45f, 14f, 3.6f, 0f), Shot.GameView };

        private Transform _focus;
        private Climbable _table;
        private Entity _other;

        protected override Shot[] Shots => ClimbShots;

        protected override Transform Subject => _focus;

        protected override void Script()
        {
            Scene("Climbs a table", Mark, () => Set(AssemblyNames.TableSteel), () => Climbs("Pushes up with both hands"));
            Scene("Walks to the next table and steps off", Mark, OnTheFirstOfTwo, WalksAndStepsOff, WalkShots);
            Scene("Shoved while climbing", Mark, SomeoneClimbs, ShovesThem);
            Scene("Glass table breaks", Mark, () => Set(AssemblyNames.TableGlass), BreaksGlass);
            Scene("Disposal bin is too high", Mark, BesideABin, TriesTheBin, WalkShots);
            Scene("Climbs with a toolbox", Mark, WithAToolbox, () => Climbs("Pushes up with the free hand"));
            Scene("Climbs in handcuffs", Mark, InCuffs, () => Climbs("Gets up without its hands, in twice the time"));
        }

        private IEnumerator Set(string table, float focusX = 9.6f)
        {
            Ragdoll ragdoll = Body.GetComponent<Ragdoll>();
            yield return WaitFor(() => ragdoll.Presentation == BodyPresentationState.Locomotion && !ragdoll.IsGettingUp, "on its feet", OnFeetSeconds);
            Body.GetComponent<BodyRestraint>().ServerRelease();
            foreach (Vector3 cell in new[] { TableCell, NextCell, SideCell })
            {
                SubSystems.Get<TileSubSystem>().CurrentMap.ClearTileObject(cell, TileLayer.FurnitureBase, Direction.North);
            }

            if (_focus == null)
            {
                _focus = new GameObject("Climb focus").transform;
            }

            _focus.position = new Vector3(focusX, 0.4f, Mark.z);
            yield return SetIntent(IntentType.Help);
            UseRightHand();
            _table = Place(table, TableCell).GetComponent<Climbable>();
            BackToMark();
            yield return Hold(0.4f);
        }

        private IEnumerator OnTheFirstOfTwo()
        {
            yield return Set(AssemblyNames.TableWood, 10.6f);
            Place(AssemblyNames.TableWood, NextCell);
            yield return OnTop();
        }

        private IEnumerator BesideABin()
        {
            yield return Set(AssemblyNames.TableSteel, 10.4f);
            Place("DisposalBin", NextCell);
            yield return OnTop();
        }

        private IEnumerator WithAToolbox()
        {
            yield return Set(AssemblyNames.TableWood);
            Give(Items.ToolboxBlue);
        }

        private IEnumerator InCuffs()
        {
            yield return Set(AssemblyNames.TablePoker);
            Body.GetComponent<BodyRestraint>().ServerCuff();
        }

        /// <summary>The other person climbs a table beside the player, who comes at them from the side.</summary>
        private IEnumerator SomeoneClimbs()
        {
            yield return Set(AssemblyNames.TableSteel, 10f);
            SubSystems.Get<TileSubSystem>().CurrentMap.ClearTileObject(TableCell, TileLayer.FurnitureBase, Direction.North);
            _table = Place(AssemblyNames.TableSteel, SideCell).GetComponent<Climbable>();
            _other = Person(1f);
            yield return Hold(0.5f);
        }

        private IEnumerator Climbs(string push)
        {
            yield return PickClimb();
            yield return WaitFor(() => _table.Phase == ClimbPhase.Climbing, "the climb begins", 2f);
            Say(push, replay: true);
            yield return WaitFor(() => _table.Phase != ClimbPhase.Climbing, "the climb ends", 6f);
            Say("Gets its balance, and can't walk or use its hands yet");
            yield return WaitFor(() => _table.Phase == ClimbPhase.None, "it has its balance", 4f);
            Say("Stands on the table");
            yield return Hold(0.8f);
        }

        private IEnumerator WalksAndStepsOff()
        {
            Say("Walks on to the next table", replay: true);
            Player.Move = Forward;
            yield return WaitFor(() => Body.transform.position.x > 11.35f, "over the second table", 5f);
            Say("Steps off the edge");
            yield return WaitFor(() => Body.transform.position.x > 12.1f, "on the floor", 3f);
            Player.Move = Vector3.zero;
            yield return Hold(1f);
        }

        private IEnumerator ShovesThem()
        {
            Say("Someone climbs a table");
            _table.ServerBegin(_other.GetComponent<HumanoidBodyStateMachine>());
            Player.Aim = () => _other.transform.position + (Vector3.up * 1f);
            yield return Hold(1f);
            Say("F: shoves them off it", replay: true);
            yield return Player.Tap(Key.F);
            yield return Hold(4f); // Long enough to see them get up.
        }

        private IEnumerator BreaksGlass()
        {
            yield return PickClimb();
            yield return WaitFor(() => _table.Phase == ClimbPhase.Climbing, "the climb begins", 2f);
            Say("Climbs a glass table", replay: true);
            yield return WaitFor(() => _table == null || !_table.Exists, "the glass breaks", 6f);
            Say("It breaks: cut and on the floor");
            yield return Hold(4f); // Long enough to see them get up.
        }

        private IEnumerator TriesTheBin()
        {
            Say("Walks at a disposal bin: too high to step onto", replay: true);
            Player.Move = Forward;
            yield return Hold(1.8f);
            Player.Move = Vector3.zero;
            yield return Hold(0.6f);
        }

        /// <summary>
        /// As a player does it: hold the right button on the table and let it go on Climb onto. (The wheel's other way, a click on
        /// it, needs the window's focus, which a recording doesn't have.)
        /// </summary>
        private IEnumerator PickClimb()
        {
            Player.Aim = () => TableCell + (Vector3.up * TableTop);
            yield return Hold(0.4f);
            Say("Holds right-click on the table");
            Player.HoldRightButton(true);
            RadialInteractionSubSystem menu = SubSystems.Get<RadialInteractionSubSystem>();
            yield return WaitFor(() => menu.IsOpen, "the menu opens", 2f);
            string[] verbs = menu.CurrentNodes.Select(node => node.Label).ToArray();
            int index = Array.IndexOf(verbs, ClimbInteraction.GenericName);
            if (index < 0)
            {
                throw new InvalidOperationException($"No {ClimbInteraction.GenericName} in the menu: {string.Join(", ", verbs)}");
            }

            Vector2 opened = Mouse.current.position.ReadValue();
            Vector2 petal = RadialWheelRules.PetalOffset(index, verbs.Length);
            yield return Hold(0.4f);
            Player.Aim = () => Camera.main.ScreenToWorldPoint(new Vector3(opened.x + petal.x, opened.y - petal.y, 3f));
            yield return Hold(0.4f);
            Say("Lets go on Climb onto");
            Player.HoldRightButton(false);
            yield return null;
            yield return null;
            Player.Aim = null;
        }

        private IEnumerator OnTop()
        {
            BodyMover.ServerTeleport(Body.gameObject, TableCell + (Vector3.up * TableTop), Quaternion.LookRotation(Forward));
            yield return Hold(0.5f);
        }

        private void BackToMark() => BodyMover.ServerTeleport(Body.gameObject, Mark, Quaternion.LookRotation(Forward));

        private static GameObject Place(string asset, Vector3 cell)
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            PlaceResult placed = tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset(asset), cell, Direction.North, replaceExisting: false);
            return placed.Success ? placed.Instance : throw new InvalidOperationException($"{asset} does not fit at {cell}");
        }
    }
}
#endif
