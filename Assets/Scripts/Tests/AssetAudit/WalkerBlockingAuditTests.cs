using System.Collections.Generic;
using System.Linq;
using AssetAudit;
using NUnit.Framework;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.AssetAudit
{
    /// <summary>
    /// Every piece of furniture (FurnitureBase) either stops a walking creature (<see cref="TileObjectSo.blocksWalkers"/>)
    /// or is written down here as one it walks under or over (npcs.md §8). A new machine nobody thought about fails here
    /// rather than letting Ian walk through it. A Draggable one blocks where it stands (NpcFootprints), not by its tile.
    /// </summary>
    public sealed class WalkerBlockingAuditTests
    {
        /// <summary>What a corgi or a rat passes: under tables and seats (/tg/ PASSTABLE; a 3D table is open underneath), over
        /// what lies flat on the floor. Everything else on FurnitureBase blocks.</summary>
        private static readonly HashSet<string> WalkersPass = new()
        {
            // Tables and their frames
            "TableGlass", "TablePoker", "TableSteel", "TableWood", "TableFrameSteel", "TableFrameWood",
            // Seats (/tg/ chairs and sofas aren't dense). Not a booth: it is solid to the floor (owner, 2026-12-30).
            "PlasticChair", "PlasticChairBlue", "PlasticChairGrey", "OfficeChair", "OfficeChairBlue", "OfficeChairGrey",
            "ShuttleSeat", "ShuttleSeatCommand",
            // Flat on the floor, or small on a pipe
            "Vent", "AtmosInjector", "ScrubberIntake", "CargoPad", "ExportPad", "BountyPad", "AtmosMeter", "FloorDrain", "ConveyorBelt", "MassDriver",
            // Open at both ends for its belt
            "Recycler",
        };

        /// <summary>What a MULEbot drives over as well: the flat part of <see cref="WalkersPass"/>. The rest of that list stops it (bots.md §3a).</summary>
        private static readonly HashSet<string> RollersPass = new()
        {
            "Vent", "AtmosInjector", "ScrubberIntake", "CargoPad", "ExportPad", "BountyPad", "AtmosMeter", "FloorDrain", "ConveyorBelt", "MassDriver",
        };

        [Test]
        public void EveryFurniture_StopsRollersOrIsOnTheirPassList()
        {
            string[] wrong = AssetAuditUtilities.AllTileObjectSo()
                .Where(so => (so.layer == TileLayer.FurnitureBase || so.tabletop) && so.StopsRollers == RollersPass.Contains(so.name))
                .Select(AssetDatabase.GetAssetPath).ToArray();
            Assert.IsEmpty(wrong, "set blocksRollers, or add it to RollersPass if it lies flat on the floor:\n" + string.Join("\n", wrong));
        }

        [Test]
        public void EveryFurniture_BlocksWalkersOrIsOnThePassList()
        {
            TileObjectSo[] furniture = AssetAuditUtilities.AllTileObjectSo()
                .Where(so => so.layer == TileLayer.FurnitureBase || so.tabletop).ToArray();
            Assert.IsNotEmpty(furniture);
            var problems = new List<string>();
            foreach (TileObjectSo so in furniture)
            {
                bool passes = WalkersPass.Contains(so.name);
                string path = AssetDatabase.GetAssetPath(so);
                if (passes && so.blocksWalkers)
                    problems.Add($"{path}: on WalkersPass but blocksWalkers is set; pick one");
                else if (!passes && !so.blocksWalkers)
                    problems.Add($"{path}: set blocksWalkers, or add it to WalkersPass if a corgi walks under or over it");
            }

            IEnumerable<string> stale = WalkersPass.Except(furniture.Select(so => so.name));
            problems.AddRange(stale.Select(name => $"WalkersPass lists {name}, which no furniture tile object is called"));
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        [Test]
        public void OnlyFurniture_BlocksWalkers()
        {
            // A Draggable one is read from where it stands (NpcFootprints), so the supply crate on FurnitureTop counts.
            // A tabletop machine is read when it stands on the floor.
            string[] elsewhere = AssetAuditUtilities.AllTileObjectSo()
                .Where(so => so.blocksWalkers && so.layer != TileLayer.FurnitureBase
                    && !(so.layer == TileLayer.FurnitureTop && (so.tabletop || IsDraggable(so))))
                .Select(AssetDatabase.GetAssetPath).ToArray();
            Assert.IsEmpty(elsewhere, "blocksWalkers is read on FurnitureBase, or from a Draggable:\n" + string.Join("\n", elsewhere));
        }

        private static bool IsDraggable(TileObjectSo so) =>
            AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(so.PrefabAsset.Id))
                .GetComponent<Draggable>() != null;
    }
}
