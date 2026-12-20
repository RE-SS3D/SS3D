using System;
using System.Collections.Generic;
using SS3D.Systems.Tile.MapEditor.Commands;
using SS3D.Systems.Tile.MapEditor.Gases;
using SS3D.Systems.Tile.MapEditor.Liquids;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor
{
    /// <summary>How much of a substance the next click places, or Delete takes away (the view model's amounts).</summary>
    public interface IMapEditorAmounts
    {
        /// <summary>Litres in the ball of liquid.</summary>
        float LiquidLitres { get; }

        /// <summary>Moles in the cloud of gas.</summary>
        float GasMoles { get; }
    }

    /// <summary>
    /// What Substances › Liquids and › Gases share (creative-mode.md §2): an amount a click adds to the tile's ball or cloud and
    /// Delete takes away, 1 to 1000 (litres or moles) in steps that suit their size; the edits their keys make; and, for the
    /// editor's hub, the statics the liquids and gases read and the gas clouds' lifetime.
    /// </summary>
    public static class MapEditorSubstances
    {
        public const float LeastAmount = 1f;
        public const float MostAmount = 1000f;

        private static MapEditorGasClouds Clouds;

        /// <summary>
        /// <paramref name="amount"/> to a step that suits its size, for the amount slider: whole units under 20, then 5 under 100,
        /// 10 under 500, and 50.
        /// </summary>
        public static float Round(float amount)
        {
            float step = StepAt(amount);
            return Mathf.Clamp(Mathf.Round(amount / step) * step, LeastAmount, MostAmount);
        }

        /// <summary>
        /// <paramref name="amount"/> turned <paramref name="notches"/> of the wheel: a notch is a step of <see cref="Round"/>'s at
        /// that amount, and ten of them with <paramref name="fast"/> (Shift).
        /// </summary>
        public static float Scrolled(float amount, int notches, bool fast)
        {
            for (int notch = 0; notch < Mathf.Abs(notches); notch++)
            {
                // Down from 20 is to 19, not 15: the step below the amount.
                float step = StepAt(notches > 0 ? amount : amount - 0.5f) * (fast ? 10f : 1f);
                amount = Round(amount + (notches > 0 ? step : -step));
            }

            return amount;
        }

        /// <summary>An amount a client asks to take away, as the server takes it: one a tile can be given, or else all of it.</summary>
        public static float Removing(float amount) => amount is >= LeastAmount and <= MostAmount ? amount : MostAmount;

        /// <summary>Whether a catalog key is a liquid or a gas.</summary>
        public static bool IsSubstance(string assetName) =>
            MapEditorLiquidCatalog.TryDecode(assetName, out _) || MapEditorGasCatalog.TryDecode(assetName, out _);

        /// <summary>Adds the edit that places the held liquid or gas on <paramref name="position"/>'s tile. False for another key.</summary>
        public static bool TryPlace(string assetName, Vector3 position, IMapEditorAmounts amounts, List<MapEditorCommandDto> into)
        {
            if (MapEditorLiquidCatalog.TryDecode(assetName, out _))
                into.Add(MapEditorLiquidCatalog.Place(assetName, position, amounts.LiquidLitres));
            else if (MapEditorGasCatalog.TryDecode(assetName, out _))
                into.Add(MapEditorGasCatalog.Place(assetName, position, amounts.GasMoles));
            else
                return false;

            return true;
        }

        /// <summary>Whether Delete on this scope takes an amount of a substance away rather than an object.</summary>
        public static bool Clears(MapEditorDeleteScope scope) => scope is MapEditorDeleteScope.Liquid or MapEditorDeleteScope.GasCloud;

        /// <summary>Adds the edit that takes the held amount away from <paramref name="position"/>'s tile. False if it holds none.</summary>
        public static bool TryClear(MapEditorDeleteScope scope, Vector3 position, IMapEditorAmounts amounts, List<MapEditorCommandDto> into) =>
            scope == MapEditorDeleteScope.GasCloud
                ? MapEditorGasCatalog.TryClear(position, amounts.GasMoles, into)
                : MapEditorLiquidCatalog.TryClear(position, amounts.LiquidLitres, into);

        /// <summary>Whether <paramref name="position"/>'s tile holds something Delete on this scope takes away.</summary>
        public static bool HasAt(MapEditorDeleteScope scope, Vector3 position) =>
            scope == MapEditorDeleteScope.GasCloud ? MapEditorGasCatalog.HasCloudAt(position) : MapEditorLiquidCatalog.HasLiquidAt(position);

        /// <summary>
        /// The map editor exists (its hub's awake, on every peer): the liquids and gases learn which tab this client has open
        /// (<paramref name="openTab"/>, null while the editor is shut) and whether anyone edits, and the gas clouds start.
        /// </summary>
        public static void Bind(Func<MapEditorSubcategory?> openTab, Func<bool> isAnyoneEditing)
        {
            MapEditorLiquids.IsShowingSpilled = () => openTab() == MapEditorSubcategory.Liquids;
            MapEditorLiquids.IsAnyoneEditing = isAnyoneEditing;
            MapEditorGases.IsShowingReleased = () => openTab() == MapEditorSubcategory.Gases;
            MapEditorGases.IsAnyoneEditing = isAnyoneEditing;
            Clouds?.Dispose();
            Clouds = new MapEditorGasClouds();
            MapEditorGases.Current = Clouds;
        }

        /// <summary>The map editor goes (its hub is destroyed): the clouds go with it.</summary>
        public static void Unbind()
        {
            MapEditorLiquids.IsShowingSpilled = null;
            MapEditorLiquids.IsAnyoneEditing = null;
            MapEditorGases.IsShowingReleased = null;
            MapEditorGases.IsAnyoneEditing = null;
            Clouds?.Dispose();
            Clouds = null;
            MapEditorGases.Current = null;
        }

        private static float StepAt(float amount) => amount < 20f ? 1f : amount < 100f ? 5f : amount < 500f ? 10f : 50f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Clouds = null;
    }
}
