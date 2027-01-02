using SS3D.Localization;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Examine.Editor
{
    public static class ExamineIdentificationKeySetup
    {
        /// <summary>Tier C seed — no MenuItem. Call from batch if Examine keys drift.</summary>
        public static void AddIdentificationCardTemplateKeys()
        {
            FluentSource.UpsertEnglish(ExamineIdentificationKeys.OwnerLine, ExamineIdentificationKeys.OwnerFallback);
            FluentSource.UpsertEnglish(ExamineIdentificationKeys.RoleLine, ExamineIdentificationKeys.RoleFallback);
            FluentSource.UpsertEnglish(ExamineStructuralIntegrityKeys.Damaged, ExamineStructuralIntegrityKeys.DamagedFallback);
            FluentSource.UpsertEnglish(ExamineStructuralIntegrityKeys.Cracked, ExamineStructuralIntegrityKeys.CrackedFallback);
            FluentSource.UpsertEnglish(ExamineStructuralIntegrityKeys.TornMetal, ExamineStructuralIntegrityKeys.TornMetalFallback);
            FluentSource.UpsertEnglish(ExamineStructuralIntegrityKeys.GougedWood, ExamineStructuralIntegrityKeys.GougedWoodFallback);
            FluentSource.UpsertEnglish(ExamineStructuralIntegrityKeys.SplitWood, ExamineStructuralIntegrityKeys.SplitWoodFallback);
            FluentSource.UpsertEnglish(ExamineStructuralIntegrityKeys.ChippedGlass, ExamineStructuralIntegrityKeys.ChippedGlassFallback);
            FluentSource.UpsertEnglish(ExamineStructuralIntegrityKeys.FracturedGlass, ExamineStructuralIntegrityKeys.FracturedGlassFallback);
            FluentSource.UpsertEnglish(ExamineStructuralIntegrityKeys.DentedDevice, ExamineStructuralIntegrityKeys.DentedDeviceFallback);
            FluentSource.UpsertEnglish(ExamineStructuralIntegrityKeys.BrokenDevice, ExamineStructuralIntegrityKeys.BrokenDeviceFallback);
            FluentSource.UpsertEnglish(ExamineSealKeys.Intact, ExamineSealKeys.IntactFallback);
            FluentSource.UpsertEnglish(ExamineSealKeys.Breached, ExamineSealKeys.BreachedFallback);
            FluentSource.UpsertEnglish(ExamineTankKeys.Fill, ExamineTankKeys.FillFallback);
            FluentSource.UpsertEnglish(ExamineFoodKeys.Bitten, ExamineFoodKeys.BittenFallback);
            // Job clothing (ClothingImportSetup.Garments).
            FluentSource.UpsertEnglish("items.clothing.jumpsuit_captain.name", "Captain's Jumpsuit");
            FluentSource.UpsertEnglish("items.clothing.jumpsuit_captain.desc", "A navy jumpsuit with gold trim, cut for whoever is in charge.");
            FluentSource.UpsertEnglish("items.clothing.cap_captain.name", "Captain's Garrison Cap");
            FluentSource.UpsertEnglish("items.clothing.cap_captain.desc", "A blue garrison cap with a gold badge.");
            FluentSource.UpsertEnglish("items.clothing.backpack_command.name", "Command Backpack");
            FluentSource.UpsertEnglish("items.clothing.backpack_command.desc", "A backpack in command blue.");
            FluentSource.UpsertEnglish("items.clothing.jumpsuit_medical.name", "Medical Scrubs");
            FluentSource.UpsertEnglish("items.clothing.jumpsuit_medical.desc", "White scrubs, easy to spot blood on.");
            FluentSource.UpsertEnglish("items.clothing.lab_coat.name", "Lab Coat");
            FluentSource.UpsertEnglish("items.clothing.lab_coat.desc", "A long white coat worn over the uniform.");
            FluentSource.UpsertEnglish("items.clothing.backpack_medical.name", "Medical Backpack");
            FluentSource.UpsertEnglish("items.clothing.backpack_medical.desc", "A white backpack with a green stripe.");
            FluentSource.UpsertEnglish("items.clothing.armor_vest_security.name", "Armor Vest");
            FluentSource.UpsertEnglish("items.clothing.armor_vest_security.desc", "A ballistic vest. Good against blows and bullets, poor against fire.");
            FluentSource.UpsertEnglish("items.clothing.helmet_security.name", "Security Helmet");
            FluentSource.UpsertEnglish("items.clothing.helmet_security.desc", "A hard helmet marked POLICE.");
            FluentSource.UpsertEnglish("items.clothing.cap_security.name", "Security Cap");
            FluentSource.UpsertEnglish("items.clothing.cap_security.desc", "A red cap marked POLICE.");
            FluentSource.UpsertEnglish("items.clothing.glasses_security_hud.name", "Security Glasses");
            FluentSource.UpsertEnglish("items.clothing.glasses_security_hud.desc", "Red-tinted security glasses.");
            FluentSource.UpsertEnglish("items.clothing.backpack_security.name", "Security Backpack");
            FluentSource.UpsertEnglish("items.clothing.backpack_security.desc", "A black backpack with red trim.");
            FluentSource.UpsertEnglish("items.clothing.hard_hat_yellow.name", "Hard Hat");
            FluentSource.UpsertEnglish("items.clothing.hard_hat_yellow.desc", "A yellow hard hat with a lamp.");
            FluentSource.UpsertEnglish("items.clothing.shoe_work_boots.name", "Work Boots");
            FluentSource.UpsertEnglish("items.clothing.shoe_work_boots.desc", "A pair of laced yellow work boots.");
            FluentSource.UpsertEnglish("items.clothing.welding_mask.name", "Welding Helmet");
            FluentSource.UpsertEnglish("items.clothing.welding_mask.desc", "A dark-visored welding helmet.");
            FluentSource.UpsertEnglish("items.clothing.goggles_meson.name", "Meson Goggles");
            FluentSource.UpsertEnglish("items.clothing.goggles_meson.desc", "Green-lensed engineering goggles.");
            FluentSource.UpsertEnglish("items.clothing.radiation_suit.name", "Radiation Suit");
            FluentSource.UpsertEnglish("items.clothing.radiation_suit.desc", "A suit that protects against radiation. The label reads, 'Made with lead. Please do not consume insulation.'");
            FluentSource.UpsertEnglish("items.clothing.radiation_hood.name", "Radiation Hood");
            FluentSource.UpsertEnglish("items.clothing.radiation_hood.desc", "A hood with radiation protective properties. The label reads, 'Made with lead. Please do not consume insulation.'");
            FluentSource.UpsertEnglish("items.clothing.biosuit_janitor.name", "Janitor's Bio Suit");
            FluentSource.UpsertEnglish("items.clothing.biosuit_janitor.desc", "A grey and purple suit that keeps the muck of the job off whoever wears it.");
            FluentSource.UpsertEnglish("items.clothing.biosuit_janitor_hood.name", "Janitor's Bio Hood");
            FluentSource.UpsertEnglish("items.clothing.biosuit_janitor_hood.desc", "A hood with a purple visor that keeps the muck off your face.");
            FluentSource.UpsertEnglish("items.clothing.jumpsuit_syndicate.name", "Tactical Turtleneck");
            FluentSource.UpsertEnglish("items.clothing.jumpsuit_syndicate.desc", "Black fatigues with red bands. Nobody on the crew wears these.");
            FluentSource.UpsertEnglish("items.clothing.armor_vest_syndicate.name", "Syndicate Armor Vest");
            FluentSource.UpsertEnglish("items.clothing.armor_vest_syndicate.desc", "A black plate vest with shoulder guards.");
            FluentSource.UpsertEnglish("items.clothing.shoe_syndicate_boots.name", "Combat Boots");
            FluentSource.UpsertEnglish("items.clothing.shoe_syndicate_boots.desc", "A pair of black combat boots.");
            FluentSource.UpsertEnglish("items.clothing.glove_syndicate.name", "Combat Gloves");
            FluentSource.UpsertEnglish("items.clothing.glove_syndicate.desc", "Black fingerless combat gloves.");
            FluentSource.UpsertEnglish("items.clothing.glove_insulated.name", "Insulated Gloves");
            FluentSource.UpsertEnglish("items.clothing.glove_insulated.desc", "A pair of insulated gloves.");
            FluentSource.UpsertEnglish("items.clothing.shoe_hi_tops.name", "High Top Sneakers");
            FluentSource.UpsertEnglish("items.clothing.shoe_jackboots.name", "Jackboots");
            FluentSource.UpsertEnglish("items.clothing.shoe_jackboots.desc", "A pair of jackboots.");
            FluentSource.UpsertEnglish("items.clothing.syndicate_hardsuit.name", "Syndicate Hardsuit");
            FluentSource.UpsertEnglish("items.clothing.syndicate_hardsuit.desc", "Armored pressure suit. Sealed with its helmet it keeps out vacuum and cold, but it does not supply air.");
            FluentSource.UpsertEnglish("items.clothing.syndicate_hardsuit_helmet.name", "Syndicate Hardsuit Helmet");
            FluentSource.UpsertEnglish("items.clothing.syndicate_hardsuit_helmet.desc", "Armored sealed helmet. It completes the hardsuit's seal and doubles as a mask for internals.");
            FluentSource.UpsertEnglish("items.clothing.syndicate_magboots.name", "Syndicate Magboots");
            FluentSource.UpsertEnglish("items.clothing.syndicate_magboots.desc", "Magnetic boots. Switched on, they hold you to the deck against moving air.");
            const string PlainSuit = "Armored pressure suit. Sealed with its helmet it keeps out vacuum and cold, but it does not supply air.";
            const string PlainHelmet = "Armored sealed helmet. It completes the hardsuit's seal and doubles as a mask for internals.";
            foreach ((string key, string department, string suit, string helmet) in new[]
            {
                ("atmos", "Atmospherics",
                    "Armored pressure suit with heat shielding where the radiation plates were. Sealed with its helmet it keeps out vacuum, cold and fire, but it does not supply air.",
                    "Armored sealed helmet with heat shielding. It completes the hardsuit's seal and doubles as a mask for internals."),
                ("engineer", "Engineering",
                    "Armored pressure suit with radiation shielding. Sealed with its helmet it keeps out vacuum, cold and radiation, but it does not supply air.",
                    "Armored sealed helmet with radiation shielding. It completes the hardsuit's seal and doubles as a mask for internals."),
                ("medical", "Medical", PlainSuit, PlainHelmet),
            })
            {
                FluentSource.UpsertEnglish($"items.clothing.{key}_hardsuit.name", $"{department} Hardsuit");
                FluentSource.UpsertEnglish($"items.clothing.{key}_hardsuit.desc", suit);
                FluentSource.UpsertEnglish($"items.clothing.{key}_hardsuit_helmet.name", $"{department} Hardsuit Helmet");
                FluentSource.UpsertEnglish($"items.clothing.{key}_hardsuit_helmet.desc", helmet);
                FluentSource.UpsertEnglish($"items.clothing.{key}_magboots.name", $"{department} Magboots");
                FluentSource.UpsertEnglish($"items.clothing.{key}_magboots.desc", "Magnetic boots. Switched on, they hold you to the deck against moving air.");
            }

            Debug.Log("Added identification card + structural integrity template keys to the Examine English table.");
        }

        /// <summary>
        /// Tier C seed — no MenuItem. Writes the keyword-tagged English text (examine.md §3) for every
        /// key whose fallback constant carries <c>&lt;k=…&gt;</c> markup, plus the substance, low-tank,
        /// item size/stack, short-look and self-presenting keys. The fallback constants are the source; rerun after editing them.
        /// </summary>
        public static void AddExamineFeedbackKeys()
        {
            (string, string)[] entries =
            {
                (ExamineStructuralIntegrityKeys.Damaged, ExamineStructuralIntegrityKeys.DamagedFallback),
                (ExamineStructuralIntegrityKeys.Cracked, ExamineStructuralIntegrityKeys.CrackedFallback),
                (ExamineStructuralIntegrityKeys.TornMetal, ExamineStructuralIntegrityKeys.TornMetalFallback),
                (ExamineStructuralIntegrityKeys.GougedWood, ExamineStructuralIntegrityKeys.GougedWoodFallback),
                (ExamineStructuralIntegrityKeys.SplitWood, ExamineStructuralIntegrityKeys.SplitWoodFallback),
                (ExamineStructuralIntegrityKeys.ChippedGlass, ExamineStructuralIntegrityKeys.ChippedGlassFallback),
                (ExamineStructuralIntegrityKeys.FracturedGlass, ExamineStructuralIntegrityKeys.FracturedGlassFallback),
                (ExamineStructuralIntegrityKeys.FracturedFloor, ExamineStructuralIntegrityKeys.FracturedFloorFallback),
                (ExamineStructuralIntegrityKeys.DamagedPlating, ExamineStructuralIntegrityKeys.DamagedPlatingFallback),
                (ExamineStructuralIntegrityKeys.DentedDevice, ExamineStructuralIntegrityKeys.DentedDeviceFallback),
                (ExamineStructuralIntegrityKeys.BrokenDevice, ExamineStructuralIntegrityKeys.BrokenDeviceFallback),
                (ExamineSealKeys.Intact, ExamineSealKeys.IntactFallback),
                (ExamineSealKeys.Breached, ExamineSealKeys.BreachedFallback),
                (ExamineTankKeys.Fill, ExamineTankKeys.FillFallback),
                (ExamineTankKeys.FillLow, ExamineTankKeys.FillLowFallback),
                (ExamineHealthKeys.DeadSelf, ExamineHealthKeys.DeadSelfFallback),
                (ExamineHealthKeys.DeadOther, ExamineHealthKeys.DeadOtherFallback),
                (ExamineHealthKeys.CardiacArrestSelf, ExamineHealthKeys.CardiacArrestSelfFallback),
                (ExamineHealthKeys.CardiacArrestOther, ExamineHealthKeys.CardiacArrestOtherFallback),
                (ExamineHealthKeys.CriticalSelf, ExamineHealthKeys.CriticalSelfFallback),
                (ExamineHealthKeys.CriticalOther, ExamineHealthKeys.CriticalOtherFallback),
                (ExamineHealthKeys.DownedSelf, ExamineHealthKeys.DownedSelfFallback),
                (ExamineHealthKeys.DownedOther, ExamineHealthKeys.DownedOtherFallback),
                (ExamineHealthKeys.ShockSelf, ExamineHealthKeys.ShockSelfFallback),
                (ExamineHealthKeys.ShockOther, ExamineHealthKeys.ShockOtherFallback),
                (ExamineHealthKeys.FeelShortOfBreath, ExamineHealthKeys.FeelShortOfBreathFallback),
                (ExamineHealthKeys.FeelLightHeaded, ExamineHealthKeys.FeelLightHeadedFallback),
                (ExamineHealthKeys.FeelFaintCold, ExamineHealthKeys.FeelFaintColdFallback),
                (ExamineHealthKeys.PaleOther, ExamineHealthKeys.PaleOtherFallback),
                (ExamineHealthKeys.FlushedSelf, ExamineHealthKeys.FlushedSelfFallback),
                (ExamineHealthKeys.FlushedOther, ExamineHealthKeys.FlushedOtherFallback),
                (ExamineHealthKeys.DrunkSelf, ExamineHealthKeys.DrunkSelfFallback),
                (ExamineHealthKeys.DrunkOther, ExamineHealthKeys.DrunkOtherFallback),
                (ExamineHealthKeys.WastedSelf, ExamineHealthKeys.WastedSelfFallback),
                (ExamineHealthKeys.WastedOther, ExamineHealthKeys.WastedOtherFallback),
                (ExamineHealthKeys.SelfHurtAndBleeding, ExamineHealthKeys.SelfHurtAndBleedingFallback),
                (ExamineHealthKeys.SelfBleeding, ExamineHealthKeys.SelfBleedingFallback),
                (ExamineHealthKeys.SelfHurt, ExamineHealthKeys.SelfHurtFallback),
                (ExamineHealthKeys.SelfMissing, ExamineHealthKeys.SelfMissingFallback),
                (ExamineHealthKeys.SelfMissingAndHurtAndBleeding, ExamineHealthKeys.SelfMissingAndHurtAndBleedingFallback),
                (ExamineHealthKeys.SelfMissingAndBleeding, ExamineHealthKeys.SelfMissingAndBleedingFallback),
                (ExamineHealthKeys.SelfMissingAndHurt, ExamineHealthKeys.SelfMissingAndHurtFallback),
                (ExamineHealthKeys.OtherHurtAndBleeding, ExamineHealthKeys.OtherHurtAndBleedingFallback),
                (ExamineHealthKeys.OtherBleeding, ExamineHealthKeys.OtherBleedingFallback),
                (ExamineHealthKeys.OtherHurt, ExamineHealthKeys.OtherHurtFallback),
                (ExamineHealthKeys.OtherMissing, ExamineHealthKeys.OtherMissingFallback),
                (ExamineHealthKeys.OtherMissingAndHurtAndBleeding, ExamineHealthKeys.OtherMissingAndHurtAndBleedingFallback),
                (ExamineHealthKeys.OtherMissingAndBleeding, ExamineHealthKeys.OtherMissingAndBleedingFallback),
                (ExamineHealthKeys.OtherMissingAndHurt, ExamineHealthKeys.OtherMissingAndHurtFallback),
            };

            foreach ((string key, string value) in entries)
            {
                FluentSource.UpsertEnglish(key, value);
            }

            foreach ((string key, string value) in ExamineSubstanceKeys.All)
            {
                FluentSource.UpsertEnglish(key, value);
            }

            foreach ((string key, string value) in ExamineSmokingKeys.All)
            {
                FluentSource.UpsertEnglish(key, value);
            }

            foreach ((string key, string value) in ExamineBotanyKeys.All)
            {
                FluentSource.UpsertEnglish(key, value);
            }

            foreach ((string key, string value) in ExamineLiquidKeys.All)
            {
                FluentSource.UpsertEnglish(key, value);
            }

            foreach ((string key, string value) in SS3D.Systems.ActionMessages.ActionMessageKeys.All)
            {
                FluentSource.UpsertEnglish(key, value);
            }

            foreach ((string key, string value) in ExamineDeviceKeys.All)
            {
                FluentSource.UpsertEnglish(key, value);
            }

            foreach ((string key, string value) in SS3D.Systems.Furniture.Disposal.DisposalExamineKeys.All)
            {
                FluentSource.UpsertEnglish(key, value);
            }

            // What Cargo sends a few goodies in, and the coupon off a cigarette pack.
            FluentSource.UpsertEnglish("items.functional.storage.order_case.name", "Order lockbox");
            FluentSource.UpsertEnglish("items.functional.storage.order_case.desc", "A box used to secure small cargo orders from being looted by those who didn't order it. Yeah, cargo tech, that means you.");
            FluentSource.UpsertEnglish("items.functional.generic.cargo_coupon.name", "Coupon");
            FluentSource.UpsertEnglish("items.functional.generic.cargo_coupon.desc", "It doesn't matter if you didn't want it before, what matters now is that you've got a coupon for it!");

            // The bigger power cells (PowerCellPrefabSetup.Tiers).
            FluentSource.UpsertEnglish("items.parts.power_cells.power_cell_upgraded.name", "Upgraded Power Cell");
            FluentSource.UpsertEnglish("items.parts.power_cells.power_cell_upgraded.desc", "Holds two and a half times what a standard cell does.");
            FluentSource.UpsertEnglish("items.parts.power_cells.power_cell_high.name", "High-Capacity Power Cell");
            FluentSource.UpsertEnglish("items.parts.power_cells.power_cell_high.desc", "Holds ten times what a standard cell does.");
            FluentSource.UpsertEnglish("items.parts.power_cells.power_cell_super.name", "Super-Capacity Power Cell");
            FluentSource.UpsertEnglish("items.parts.power_cells.power_cell_super.desc", "Holds twenty times what a standard cell does.");
            FluentSource.UpsertEnglish("items.parts.power_cells.power_cell_hyper.name", "Hyper-Capacity Power Cell");
            FluentSource.UpsertEnglish("items.parts.power_cells.power_cell_hyper.desc", "Holds thirty times what a standard cell does.");
            FluentSource.UpsertEnglish("items.parts.power_cells.power_cell_bluespace.name", "Bluespace Power Cell");
            FluentSource.UpsertEnglish("items.parts.power_cells.power_cell_bluespace.desc", "Holds forty times what a standard cell does, more than should fit.");
            FluentSource.UpsertEnglish("items.parts.power_cells.megacell.name", "Megacell");
            FluentSource.UpsertEnglish("items.parts.power_cells.megacell.desc", "The big cell that runs an APC. It does not fit a cell charger.");
            FluentSource.UpsertEnglish("items.parts.power_cells.megacell_upgraded.name", "Upgraded Megacell");
            FluentSource.UpsertEnglish("items.parts.power_cells.megacell_upgraded.desc", "Holds two and a half times what a megacell does. APCs come with one.");
            FluentSource.UpsertEnglish("items.parts.power_cells.megacell_high.name", "High-Capacity Megacell");
            FluentSource.UpsertEnglish("items.parts.power_cells.megacell_high.desc", "Holds ten times what a megacell does.");
            FluentSource.UpsertEnglish("items.parts.power_cells.megacell_super.name", "Super-Capacity Megacell");
            FluentSource.UpsertEnglish("items.parts.power_cells.megacell_super.desc", "Holds twenty times what a megacell does.");
            FluentSource.UpsertEnglish("items.parts.power_cells.megacell_hyper.name", "Hyper-Capacity Megacell");
            FluentSource.UpsertEnglish("items.parts.power_cells.megacell_hyper.desc", "Holds thirty times what a megacell does.");
            FluentSource.UpsertEnglish("items.parts.power_cells.megacell_bluespace.name", "Bluespace Megacell");
            FluentSource.UpsertEnglish("items.parts.power_cells.megacell_bluespace.desc", "Holds forty times what a megacell does, more than should fit.");

            foreach ((string key, string value) in ExamineWeaponKeys.All)
            {
                FluentSource.UpsertEnglish(key, value);
            }

            foreach ((string key, string value) in ExamineNukeKeys.All)
            {
                FluentSource.UpsertEnglish(key, value);
            }

            foreach ((string key, string value) in ExamineSyndicateBombKeys.All)
            {
                FluentSource.UpsertEnglish(key, value);
            }

            foreach ((string key, string value) in ExamineCanisterKeys.All)
            {
                FluentSource.UpsertEnglish(key, value);
            }

            foreach ((string key, string value) in ExaminePipeKeys.All)
            {
                FluentSource.UpsertEnglish(key, value);
            }

            foreach ((string key, string value) in ExamineSupermatterKeys.All)
            {
                FluentSource.UpsertEnglish(key, value);
            }

            foreach ((string key, string value) in ExamineCargoKeys.All)
            {
                FluentSource.UpsertEnglish(key, value);
            }

            foreach ((string key, string value) in ExamineItemKeys.All)
            {
                FluentSource.UpsertEnglish(key, value);
            }

            foreach ((string key, string value) in PresentedIdentity.TableEntries)
            {
                FluentSource.UpsertEnglish(key, value);
            }

            foreach ((string key, string value) in CharacterExamineDetail.TableEntries)
            {
                FluentSource.UpsertEnglish(key, value);
            }
            Debug.Log("Wrote keyword-tagged examine keys to the Examine English table.");
        }

        /// <summary>Tier C seed — no MenuItem. Prefer <see cref="AddIdentificationCardTemplateKeys"/> which also upserts integrity keys.</summary>
        public static void AddStructuralIntegrityTemplateKeys()
        {
            FluentSource.UpsertEnglish(ExamineStructuralIntegrityKeys.Damaged, ExamineStructuralIntegrityKeys.DamagedFallback);
            FluentSource.UpsertEnglish(ExamineStructuralIntegrityKeys.Cracked, ExamineStructuralIntegrityKeys.CrackedFallback);
            FluentSource.UpsertEnglish(ExamineStructuralIntegrityKeys.TornMetal, ExamineStructuralIntegrityKeys.TornMetalFallback);
            FluentSource.UpsertEnglish(ExamineStructuralIntegrityKeys.GougedWood, ExamineStructuralIntegrityKeys.GougedWoodFallback);
            FluentSource.UpsertEnglish(ExamineStructuralIntegrityKeys.SplitWood, ExamineStructuralIntegrityKeys.SplitWoodFallback);
            FluentSource.UpsertEnglish(ExamineStructuralIntegrityKeys.ChippedGlass, ExamineStructuralIntegrityKeys.ChippedGlassFallback);
            FluentSource.UpsertEnglish(ExamineStructuralIntegrityKeys.FracturedGlass, ExamineStructuralIntegrityKeys.FracturedGlassFallback);
            FluentSource.UpsertEnglish(ExamineStructuralIntegrityKeys.DentedDevice, ExamineStructuralIntegrityKeys.DentedDeviceFallback);
            FluentSource.UpsertEnglish(ExamineStructuralIntegrityKeys.BrokenDevice, ExamineStructuralIntegrityKeys.BrokenDeviceFallback);

            Debug.Log("Added structural integrity template keys to the Examine English table.");
        }

    }
}
