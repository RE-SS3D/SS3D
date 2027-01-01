using System.Collections.Generic;
using SS3D.Systems.Inventory.Items;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// Picks the hold for an item, as Space Station 3D Deluxe's <c>HumanPoser.HoldFor</c> does from tg paths: the
    /// item's own <see cref="ItemHoldStyle"/>, else this table by prefab name (prefix), else by size (huge things
    /// under the arm held wide, bulky ones under the arm, the rest hanging at the side). Only things with a business
    /// end or holding a fluid are held upright in the fist (Soda); the pistols hang at the side, weight forward.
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
            { "FireExtinguisher", HoldStyle.Briefcase },
            { "FloorTile", HoldStyle.Briefcase },
            { "SteelSheet", HoldStyle.Briefcase },
            { "PlasmaSheet", HoldStyle.Briefcase },
            { "SilverSheet", HoldStyle.Briefcase },
            { "GoldSheet", HoldStyle.Briefcase },
            { "TitaniumSheet", HoldStyle.Briefcase },
            { "UraniumSheet", HoldStyle.Briefcase },
            { "BluespaceCrystalSheet", HoldStyle.Briefcase },
            { "DiamondSheet", HoldStyle.Briefcase },
            { "SteelReinforcedSheet", HoldStyle.Briefcase },
            { "GlassSheet", HoldStyle.Briefcase },
            { "GlassReinforcedSheet", HoldStyle.Briefcase },
            // Bulky clothing hangs at the side too, by a top grab point (a backpack's handle, a vest's collar, a
            // folded suit's collar, a belt's buckle): under the arm it never fit.
            { "Backpack", HoldStyle.Briefcase },
            { "ArmorVest", HoldStyle.Briefcase },
            { "SyndicateHardsuit", HoldStyle.Briefcase },
            { "AtmosHardsuit", HoldStyle.Briefcase },
            { "EngineerHardsuit", HoldStyle.Briefcase },
            { "MedicalHardsuit", HoldStyle.Briefcase },
            { "Toolbelt", HoldStyle.Briefcase },
            { "MedicalBelt", HoldStyle.Briefcase },
            // A broken light tube is short: carried at the side, not over the shoulder like a whole one.
            { "LightTubeBroken", HoldStyle.Briefcase },
            // Big boxes rest on the forearms against the chest: hung from one hand they cut into the body.
            { "ParcelBulky", HoldStyle.FrontCarry },
            { "ParcelHuge", HoldStyle.FrontCarry },
            // Long things over the shoulder.
            { "SteelRod", HoldStyle.ShoulderCarry },
            { "WoodPlank", HoldStyle.ShoulderCarry },
            { "WoodLog", HoldStyle.ShoulderCarry },
            { "LightTube", HoldStyle.ShoulderCarry },
            { "M4", HoldStyle.ShoulderCarry },
            { "M16A1", HoldStyle.ShoulderCarry },
            { "C20R", HoldStyle.ShoulderCarry },
            { "DoubleBarrelShotgun", HoldStyle.ShoulderCarry },
            { "LaserRifle", HoldStyle.ShoulderCarry },
            { "IonRifle", HoldStyle.ShoulderCarry },
            { "Flamethrower", HoldStyle.ShoulderCarry },
            // Hangs at the side, weight forward of the grip: pistols (each also sets it on its own ItemHoldStyle).
            { "SecurityPistol", HoldStyle.BriefcaseFrontHeavy },
            { "Stechkin", HoldStyle.BriefcaseFrontHeavy },
            // By its edge, as a sheet of paper.
            { "Clipboard", HoldStyle.Pinch },
            // Upright in the fist: things with a business end, and things holding a fluid. Everything else small
            // enough hangs at the side (ForSize).
            { "SodaCan", HoldStyle.Soda },
            { "EmergencyOxygenTank", HoldStyle.Soda },
            { "EpinephrineMedipen", HoldStyle.Soda },
            { "Taser", HoldStyle.Soda },
            { "StunBaton", HoldStyle.Soda },
            { "TelescopicBatonBronze", HoldStyle.Soda },
            { "KitchenKnife", HoldStyle.Soda },
            { "BoxCutter", HoldStyle.Soda },
            { "GlassShard", HoldStyle.Soda },
            { "Hatchet", HoldStyle.Soda },
            { "Screwdriver", HoldStyle.Soda },
            { "Wrench", HoldStyle.Soda },
            { "Wirecutters", HoldStyle.Soda },
            { "Welder", HoldStyle.Soda },
            { "Multitool", HoldStyle.Soda },
            { "Pen", HoldStyle.Soda },
            { "Stamp", HoldStyle.Soda },
            { "DeadRatGrey", HoldStyle.Soda },
            { "DeadRatBrown", HoldStyle.Soda },
        };

        /// <summary>
        /// The hold for <paramref name="item"/>; never <see cref="HoldStyle.Auto"/>. Allocates (it reads the object's
        /// name), so resolve once per item a hand takes, not every frame.
        /// </summary>
        public static HoldStyle Resolve(Item item)
        {
            if (item == null)
            {
                return HoldStyle.None;
            }

            HoldStyle own = item.TryGetComponent(out ItemHoldStyle component) ? component.Style : HoldStyle.Auto;
            return Resolve(own, item.gameObject.name, item.SizeClass);
        }

        /// <summary>The rule itself: the item's own hold, else the table's by name, else by size.</summary>
        public static HoldStyle Resolve(HoldStyle own, string name, SizeClass size)
        {
            if (own != HoldStyle.Auto)
            {
                return own;
            }

            HoldStyle byName = ForPrefabName(name);
            return byName != HoldStyle.Auto ? byName : ForSize(size);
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
