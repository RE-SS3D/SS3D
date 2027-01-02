#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Selection;
using SS3D.Systems.Tile;
using SS3D.Tests.Recording;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

namespace SS3D.Tests.Recordings
{
    /// <summary>
    /// Dusting a person (health.md §4): they turn to ash where they stand, clothes and all, and their skeleton is left in
    /// their pose, drops onto a pile of the ash, and lies there as a body to examine and drag.
    /// </summary>
    public sealed class HumanSkeletonRecording : Recording.Recording
    {
        private const string Crystal = "SupermatterCrystal";

        // RuntimeStation's Crew Quarters: open floor from x 5 to 15 and z -12 to -2.
        private static readonly Vector3 Cell = new(12f, 0f, -9f);
        private static readonly Vector3 CrystalCell = new(13f, 0f, -9f);
        private static readonly Vector3 Beside = new(11.2f, 0f, -9f);
        private static readonly Vector3 Away = new(9.8f, 0f, -9f);

        private static readonly Shot[] Dusting = { new("Front", 215f, 12f, 2.6f, 0f), new("Side", 90f, 10f, 2.8f, 0f), Shot.GameView };
        private static readonly Shot[] Lying = { new("Close", 60f, 32f, 2.6f, 0f), new("From above", 90f, 58f, 2.8f, 0f), Shot.GameView };

        private Transform _focus;
        private Entity _person;
        private HumanSkeleton _skeleton;
        private bool _warm;

        protected override Shot[] Shots => Dusting;

        protected override Transform Subject => _focus;

        protected override void Script()
        {
            Scene("Dusted where they stand", Away, SomeoneThere, Dusts);
            Scene("Dusted lying down", Away, SomeoneLyingThere, Dusts, Lying);
            Scene("Shoved into the supermatter", Beside, SomeoneByTheCrystal, ShovesThemIn);
            Scene("Examines the skeleton", Beside, ASkeleton, Examines, Lying);
            Scene("Drags the skeleton", Beside, ASkeleton, Drags, Lying);
            // Last: its blood stays on the floor, and dusting leaves none.
            Scene("Dusted without an arm", Away, SomeoneWithoutAnArm, Dusts);
        }

        private IEnumerator SomeoneThere()
        {
            Clear();
            if (_focus == null)
            {
                _focus = new GameObject("Skeleton focus").transform;
            }

            _focus.position = Cell + (Vector3.up * 0.1f);
            _skeleton = null;
            if (!_warm)
            {
                // The Editor draws a shader it hasn't compiled yet as a flat blue shape.
                _warm = true;
                _person = Person(Cell.x - Body.transform.position.x);
                yield return Hold(0.5f);
                Dust();
                yield return Hold(4f);
                Clear();
            }

            yield return SetIntent(IntentType.Help);
            UseRightHand();
            _person = Person(Cell.x - Body.transform.position.x);
            yield return Hold(0.5f);
        }

        private IEnumerator SomeoneLyingThere()
        {
            yield return SomeoneThere();
            _focus.position = Cell + (Vector3.down * 0.5f);
            _person.GetComponent<HumanHealthController>().ForceBrainDeath();
            yield return Hold(3f);
        }

        private IEnumerator SomeoneWithoutAnArm()
        {
            yield return SomeoneThere();
            _person.GetComponent<HumanHealthController>().TrySeverZone(BodyZone.LeftArm, force: true);
            yield return Hold(0.3f);
        }

        private IEnumerator SomeoneByTheCrystal()
        {
            yield return SomeoneThere();
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            if (!tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset(Crystal), CrystalCell, Direction.East, replaceExisting: false).Success)
            {
                throw new InvalidOperationException("The crystal does not fit");
            }
        }

        private IEnumerator ASkeleton()
        {
            yield return SomeoneThere();
            _focus.position = Cell + (Vector3.down * 0.5f);
            Dust();
            yield return WaitFor(() => !_skeleton.IsStanding, "it drops", 3f);
            yield return Hold(2f);
        }

        private IEnumerator Dusts()
        {
            yield return Hold(0.6f);
            Say("They turn to ash, and their skeleton drops onto it", replay: true);
            Dust();
            yield return Hold(3.6f);
        }

        private IEnumerator ShovesThemIn()
        {
            Player.Aim = () => _person != null ? _person.transform.position + Vector3.up : Cell + Vector3.up;
            Say("Someone stands by the supermatter");
            yield return Hold(0.8f);
            Say("F: shoves them into it", replay: true);
            yield return Player.Tap(Key.F);
            yield return WaitFor(() => _person == null, "the crystal dusts them", 4f);
            yield return Hold(3.4f);
        }

        private IEnumerator Examines()
        {
            yield return AimAtABone();
            yield return Hold(0.5f);
            Say("Holds Shift to examine it", replay: true);
            Player.HoldKeys(Key.LeftShift);
            yield return Hold(2.5f);
        }

        private IEnumerator Drags()
        {
            BodyDraggable drag = _skeleton.GetComponent<BodyDraggable>();
            yield return AimAtABone();
            yield return Hold(0.5f);
            Say("Ctrl + click: drags the skeleton, like a corpse", replay: true);
            Player.HoldKeys(Key.LeftCtrl);
            yield return null;
            yield return Player.Click();
            yield return WaitFor(() => drag.Dragged, "the drag starts", 2f);
            Player.HoldKeys();
            Player.Aim = null;
            Player.Move = -Forward;
            float from = Body.transform.position.x;
            float focus = _focus.position.x;
            while (Body.transform.position.x > from - 3.2f)
            {
                _focus.position = new Vector3(focus + Mathf.Min(drag.BodyPosition.x - focus, 0f), _focus.position.y, _focus.position.z);
                yield return null;
            }

            Player.Move = Vector3.zero;
            yield return Hold(1f);
        }

        /// <summary>The cursor picks what is drawn under it, so a point between two ribs is the floor: this finds one on a bone.</summary>
        private IEnumerator AimAtABone()
        {
            SelectionSubSystem selection = SubSystems.Get<SelectionSubSystem>();
            HumanoidRigReferences rig = _skeleton.GetComponent<HumanoidRigReferences>();
            foreach (Transform bone in new[] { rig.Hips, rig.Spine, rig.Chest, rig.Head })
            {
                foreach (float up in new[] { 0f, 0.06f, 0.12f })
                {
                    Player.Aim = () => bone.position + (bone.up * up);
                    yield return Hold(0.1f);
                    Selectable over = selection.GetCurrentSelectable();
                    if (over != null && over.transform.IsChildOf(_skeleton.transform))
                    {
                        yield break;
                    }
                }
            }

            throw new InvalidOperationException("The cursor finds no bone");
        }

        private void Dust()
        {
            if (!_person.TryServerDust(out string refusal))
            {
                throw new InvalidOperationException(refusal);
            }

            _skeleton = Object.FindObjectsByType<HumanSkeleton>(FindObjectsSortMode.None).Single();
        }

        /// <summary>What the take before left: its skeleton, its ash and the crystal.</summary>
        private static void Clear()
        {
            foreach (HumanSkeleton skeleton in Object.FindObjectsByType<HumanSkeleton>(FindObjectsSortMode.None))
            {
                skeleton.ServerManager.Despawn(skeleton.NetworkObject);
            }

            foreach (Item item in Object.FindObjectsByType<Item>(FindObjectsSortMode.None))
            {
                if (item.name.StartsWith("AshPile", StringComparison.Ordinal))
                {
                    item.Delete();
                }
            }

            SubSystems.Get<TileSubSystem>().CurrentMap.ClearTileObject(CrystalCell, TileLayer.FurnitureBase, Direction.North);
        }
    }
}
#endif
