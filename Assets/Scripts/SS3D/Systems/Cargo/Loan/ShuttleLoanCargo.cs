using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Data.AssetDatabases;
using SS3D.Data.Generated;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Paper;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;
using Random = UnityEngine.Random;

namespace SS3D.Systems.Cargo.Loan
{
    /// <summary>
    /// Server: what CentCom puts aboard the shuttle it borrowed (/tg/ <c>shuttle_loan_situation/spawn_items</c>), as things to
    /// stand on a free deck tile each.
    /// </summary>
    internal static class ShuttleLoanCargo
    {
        /// <summary>The bomb's timer when the shuttle is lent: three to five minutes are left of it at the dock.</summary>
        public const int ShortestFuse = 480;
        public const int LongestFuse = 600;

        /// <summary>/tg/'s crates, those of them Cargo sells here. Robotics and weed control are missing.</summary>
        public static readonly string[] Resupply =
        {
            "supplies-oxygen", "security-supplies", "food-ingredients", "engineering-tools", "engineering-gear", "science-plasma", "medical-basic",
        };

        private const float GoodLuckShare = 0.95f;

        public static List<Action<Vector3>> Of(ShuttleLoanKind kind, TileMap hull, ObjectAssetReference crate, SupplyCatalog catalog, CentComPaperwork paperwork)
        {
            List<Action<Vector3>> things = new();
            switch (kind)
            {
                case ShuttleLoanKind.Resupply:
                    foreach (string id in Resupply)
                    {
                        SupplyPack pack = catalog.At(catalog.IndexOf(id));
                        things.Add(tile => StandCrate(hull, crate, pack, tile));
                    }

                    break;
                case ShuttleLoanKind.Bomb:
                    things.Add(tile => StandBomb(hull, tile));
                    things.Add(tile => LayNote(hull, tile));
                    break;
                case ShuttleLoanKind.Paperwork:
                    for (int i = 0; i < CentComPaperwork.Documents.Length; i++)
                    {
                        int index = i;
                        things.Add(tile =>
                        {
                            if (LaySheet(hull, tile) is { } sheet)
                            {
                                paperwork.ServerPrint(sheet, index);
                            }
                        });
                    }

                    break;
            }

            return things;
        }

        private static void StandCrate(TileMap hull, ObjectAssetReference crate, SupplyPack pack, Vector3 tile)
        {
            SupplyCrate stood = pack != null ? SupplyCrateSpawner.ServerStand(crate, hull, tile) : null;
            if (stood != null)
            {
                stood.ServerPack(pack, new CrateShipment { HasSlip = false });
            }
        }

        private static void StandBomb(TileMap hull, Vector3 tile)
        {
            if (Lay(Items.SyndicateBomb, hull, tile) is { } item && item.TryGetComponent(out SyndicateBomb bomb))
            {
                bomb.ServerSetTicking(Random.Range(ShortestFuse, LongestFuse + 1));
            }
        }

        private static void LayNote(TileMap hull, Vector3 tile)
        {
            if (LaySheet(hull, tile) is { } sheet)
            {
                string words = Random.value < GoodLuckShare ? "GOOD LUCK!" : "Somebody set us up the bomb!";
                sheet.ServerPrint(0, new[] { CanvasOp.TextBox(90, 420, 820, 300, words, PaperSettings.Get().PrintFont, new Color32(34, 34, 40, 255), 100) });
            }
        }

        private static NetworkedCanvas LaySheet(TileMap hull, Vector3 tile) =>
            Lay(Items.Paper, hull, tile) is { } item && item.TryGetComponent(out NetworkedCanvas sheet) ? sheet : null;

        private static Item Lay(string id, TileMap hull, Vector3 tile)
        {
            Item item = SubSystems.TryGet(out ItemSubSystem items)
                ? items.SpawnItemAtRest(id, hull.Frame.ToWorld(tile + new Vector3(0f, 0.05f, 0f)), hull.Frame.Heading + Random.Range(-20f, 20f))
                : null;
            return item != null ? item : null;
        }
    }
}
