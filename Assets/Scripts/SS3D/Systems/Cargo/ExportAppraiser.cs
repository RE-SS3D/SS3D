using SS3D.Data.AssetDatabases;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Cargo.Bounties;
using SS3D.Systems.Cargo.Market;
using SS3D.Systems.Construction;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Hunger;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// What a thing and everything in it sells for (cargo.md §7, /tg/ <c>export_item_and_contents</c>). The shuttle sells by it and
    /// the scanner reads by it, so they always agree.
    /// </summary>
    public static class ExportAppraiser
    {
        /// <summary>A price that comes out a hair over a whole credit is that credit.</summary>
        private const float Hair = 0.001f;

        /// <summary>
        /// Adds <paramref name="thing"/> to <paramref name="report"/>, what is in it first, and takes each sale off
        /// <paramref name="market"/>. Pass a <see cref="ExportMarket.Copy"/> to only ask.
        /// </summary>
        public static void Appraise(GameObject thing, ExportCatalog catalog, ExportMarket market, ExportReport report) =>
            Visit(thing, catalog, market, report, null);

        private static void Visit(GameObject thing, ExportCatalog catalog, ExportMarket market, ExportReport report, ISaleTagged tag)
        {
            if (thing == null || catalog == null || !report.Visit(thing))
            {
                return;
            }

            if (thing.TryGetComponent(out ISaleTagged own) && own.SalePayee != 0)
            {
                tag = own;
            }

            foreach (AttachedContainer container in thing.GetComponentsInChildren<AttachedContainer>(true))
            {
                foreach (Item stored in container.Items)
                {
                    if (stored != null && !stored.Deleting)
                    {
                        report.HadContents = true;
                        Visit(stored.gameObject, catalog, market, report, tag);
                    }
                }
            }

            if (thing.TryGetComponent(out SupplyCrate crate))
            {
                foreach (ObjectAssetReference piece in crate.Furniture)
                {
                    report.HadContents = true;
                    SellPacked(piece, thing, catalog, market, report, tag);
                }
            }

            if (thing.TryGetComponent(out BountyCube cube) && cube.Value > 0)
            {
                // It says itself what it pays and to whom, whatever barcode it is wrapped in.
                report.Add(thing, BountyCube.Row, 1, cube.Price, 0, 0);
                foreach ((uint payee, int credits) in cube.Cuts(cube.Price))
                {
                    report.AddCut(BountyCube.Row, payee, credits);
                }

                return;
            }

            if (thing.TryGetComponent(out StockBlock block) && block.Material != null)
            {
                TrySell(thing, block.Material, block.PriceOn(market), block.Sheets, market, report, tag);
                return;
            }

            foreach (ExportRow row in catalog.Rows)
            {
                if (TryPrice(thing, row, out float price, out int amount) && TrySell(thing, row, market.PriceOf(row, price), amount, market, report, tag))
                {
                    return;
                }
            }
        }

        /// <summary>A machine or full tank still packed in <paramref name="crate"/> sells as it would standing beside it.</summary>
        private static void SellPacked(ObjectAssetReference piece, GameObject crate, ExportCatalog catalog, ExportMarket market, ExportReport report, ISaleTagged tag)
        {
            foreach (ExportRow row in catalog.Rows)
            {
                if (row.Measure != ExportMeasure.Food && row.Lists(piece.Id)
                    && TrySell(crate, row, row.Price + row.ContentsPrice, 1, market, report, tag))
                {
                    return;
                }
            }
        }

        private static bool TrySell(GameObject thing, ExportRow row, float price, int amount, ExportMarket market, ExportReport report, ISaleTagged tag)
        {
            int credits = Mathf.CeilToInt((price * amount * market.ShareOf(row) * market.TimesOf(row)) - Hair);
            if (credits <= 0)
            {
                return false;
            }

            market.Sold(row, amount);
            int cut = tag != null ? Mathf.RoundToInt(credits * tag.SaleCut) : 0;
            report.Add(thing, row, amount, credits, tag?.SalePayee ?? 0, cut);
            return true;
        }

        /// <summary>What one of it costs under <paramref name="row"/>, and how many it counts for. False when the row isn't for it.</summary>
        private static bool TryPrice(GameObject thing, ExportRow row, out float price, out int amount)
        {
            price = row.Price;
            amount = 1;
            switch (row.Measure)
            {
                case ExportMeasure.Crate:
                    return thing.TryGetComponent(out SupplyCrate crate) && !crate.NeedsCrowbar && !crate.IsMail;
                case ExportMeasure.WoodenCrate:
                    return thing.TryGetComponent(out SupplyCrate wooden) && wooden.NeedsCrowbar;
                case ExportMeasure.Food:
                    return thing.TryGetComponent(out EdibleItemExtension _) && !row.Lists(AssetIdOf(thing));
            }

            if (!row.Lists(AssetIdOf(thing)))
            {
                return false;
            }

            switch (row.Measure)
            {
                case ExportMeasure.Piece:
                    amount = Pieces(thing);
                    break;
                case ExportMeasure.Steel:
                    amount = Sheets(thing, MaterialsOf(thing).Steel);
                    break;
                case ExportMeasure.Glass:
                    amount = Sheets(thing, MaterialsOf(thing).Glass);
                    break;
                case ExportMeasure.Plasma:
                    amount = Sheets(thing, MaterialsOf(thing).Plasma);
                    break;
                case ExportMeasure.Tank:
                    if (thing.TryGetComponent(out SubstanceContainer tank) && tank.CapacityMl > 0f)
                    {
                        price += row.ContentsPrice * Mathf.Clamp01(tank.CurrentVolumeMl / tank.CapacityMl);
                    }

                    break;
                case ExportMeasure.Canister:
                    amount = thing.TryGetComponent(out GasCanister canister) && canister.Contents != null
                        && canister.Contents.TotalMoles > 0f ? 1 : 0;
                    break;
            }

            return amount > 0;
        }

        internal static string AssetIdOf(GameObject thing) =>
            thing.TryGetComponent(out IWorldObjectAsset asset) && asset.Asset != null ? asset.Asset.Id : string.Empty;

        internal static int Pieces(GameObject thing) =>
            thing.TryGetComponent(out Item item) && item.IsStackable ? item.StackCount : 1;

        private static MaterialAmounts MaterialsOf(GameObject thing) =>
            thing.TryGetComponent(out ItemMaterials materials) ? materials.Amounts : default;

        /// <summary>Whole sheets, as /tg/ pays for them: three quarters of one is worth nothing.</summary>
        private static int Sheets(GameObject thing, float each) => Mathf.FloorToInt((each * Pieces(thing)) + Hair);
    }
}
