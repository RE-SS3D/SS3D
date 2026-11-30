using System.Collections.Generic;
using SS3D.Systems.Inventory.Items;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// Picks the hold for an item, as Space Station 3D Deluxe's <c>HumanPoser.HoldFor</c> does from tg paths: the
    /// item's own <see cref="ItemHoldStyle"/>, else this table by prefab name (prefix), else by size (huge things
    /// under the arm held wide, bulky ones under the arm, the rest hanging at the side). Only things with a business
    /// end or holding a fluid are held upright in the fist (Soda).
    /// </summary>
    public static class HoldStyles
    {
        /// <summary>Prefab name prefixes and their holds. Longest match wins; ItemHoldStylesTests checks each names an item.</summary>
        public static readonly IReadOnlyDictionary<string, HoldStyle> ByPrefabName = new Dictionary<string, HoldStyle>
        {
            // Hangs at the side: things with a handle, gas tanks, and sheets and tiles (under the arm they clip).
            { "ToolboxBlue", HoldStyle.Briefcase },
            { "Medkit", HoldStyle.Briefcase },
            { "PortableDefibrillator", HoldStyle.Briefcase },
            { "Boombox", HoldStyle.Briefcase },
            { "OxygenTank", HoldStyle.Briefcase },
            { "PlasmaTank", HoldStyle.Briefcase },
            { "FloorTile", HoldStyle.Briefcase },
            { "SteelSheet", HoldStyle.Briefcase },
            { "SteelReinforcedSheet", HoldStyle.Briefcase },
            { "GlassSheet", HoldStyle.Briefcase },
            { "GlassReinforcedSheet", HoldStyle.Briefcase },
            // Long things over the shoulder.
            { "SteelRod", HoldStyle.ShoulderCarry },
            { "WoodPlank", HoldStyle.ShoulderCarry },
            { "WoodLog", HoldStyle.ShoulderCarry },
            { "LightTube", HoldStyle.ShoulderCarry },
            { "M4", HoldStyle.ShoulderCarry },
            { "C20R", HoldStyle.ShoulderCarry },
            { "LaserRifle", HoldStyle.ShoulderCarry },
            { "IonRifle", HoldStyle.ShoulderCarry },
            { "Flamethrower", HoldStyle.ShoulderCarry },
            // Upright in the fist: things with a business end, and things holding a fluid. Everything else small
            // enough hangs at the side (ForSize).
            { "SodaCan", HoldStyle.Soda },
            { "Mug", HoldStyle.Soda },
            { "EmergencyOxygenTank", HoldStyle.Soda },
            { "SecurityPistol", HoldStyle.Soda },
            { "Stechkin", HoldStyle.Soda },
            { "Taser", HoldStyle.Soda },
            { "StunBaton", HoldStyle.Soda },
            { "KitchenKnife", HoldStyle.Soda },
            { "GlassShard", HoldStyle.Soda },
            { "Hatchet", HoldStyle.Soda },
            { "Screwdriver", HoldStyle.Soda },
            { "Wrench", HoldStyle.Soda },
            { "Wirecutters", HoldStyle.Soda },
            { "Welder", HoldStyle.Soda },
            { "Multitool", HoldStyle.Soda },
            { "Pen", HoldStyle.Soda },
            { "Stamp", HoldStyle.Soda },
        };

        /// <summary>The hold for <paramref name="item"/>; never <see cref="HoldStyle.Auto"/>.</summary>
        public static HoldStyle Resolve(Item item)
        {
            if (item == null)
            {
                return HoldStyle.None;
            }

            if (item.TryGetComponent(out ItemHoldStyle own) && own.Style != HoldStyle.Auto)
            {
                return own.Style;
            }

            HoldStyle byName = ForPrefabName(item.gameObject.name);
            return byName != HoldStyle.Auto ? byName : ForSize(item.SizeClass);
        }

        /// <summary>The table's hold for a prefab or instance name ("(Clone)" ignored); Auto when it has none.</summary>
        public static HoldStyle ForPrefabName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return HoldStyle.Auto;
            }

            int clone = name.IndexOf("(Clone)", System.StringComparison.Ordinal);
            if (clone >= 0)
            {
                name = name.Substring(0, clone).TrimEnd();
            }

            HoldStyle best = HoldStyle.Auto;
            int bestLength = 0;
            foreach (KeyValuePair<string, HoldStyle> entry in ByPrefabName)
            {
                if (entry.Key.Length > bestLength && name.StartsWith(entry.Key, System.StringComparison.Ordinal))
                {
                    best = entry.Value;
                    bestLength = entry.Key.Length;
                }
            }

            return best;
        }

        public static HoldStyle ForSize(SizeClass size) => size switch
        {
            SizeClass.Huge => HoldStyle.HugeUnderarm,
            SizeClass.Bulky => HoldStyle.Underarm,
            _ => HoldStyle.Briefcase,
        };
    }
}
