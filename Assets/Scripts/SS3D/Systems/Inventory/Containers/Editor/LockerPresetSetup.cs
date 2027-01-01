#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using SS3D.Data.AssetDatabases;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Tier-B recipe (registered on <see cref="LockerPrefabSetup"/>): what each type of locker comes with, as
    /// <see cref="ContainerStartingContents"/> on its prefab. Edit <see cref="Presets"/>, not the prefab: a rerun applies
    /// it again. Idempotent.
    /// <para>
    /// The lists are /tg/'s <c>PopulateContents</c> (code/game/objects/structures/crates_lockers/closets, read 2027-01-01)
    /// cut to the items SS3D has. A type that isn't listed is empty: /tg/'s is too (plain, secure, evidence, freezer,
    /// Syndicate), SS3D has none of its items yet (surgery, mime, blue and purple wardrobes), or it waits for the owner
    /// (the armory's guns, expected-content C10).
    /// </para>
    /// </summary>
    public static class LockerPresetSetup
    {
        private const string References = "Assets/Content/Data/ObjectAssetReferences/";

        /// <summary>Locker prefab name → item asset names, in the order they are packed.</summary>
        public static readonly IReadOnlyDictionary<string, string[]> Presets = new Dictionary<string, string[]>
        {
            // secure/engineering.dm
            ["LockerCE"] = List(("HeadsetChiefEngineer", 1), ("DataDiskChiefEngineer", 1), ("GogglesMeson", 1), ("FireExtinguisher", 1),
                ("RapidPipeDispenser", 1)),
            ["LockerEngineering"] = List(("HeadsetEngineering", 1), ("ToolboxBlue", 1), ("EmergencyOxygenTank", 1), ("FacewearGasMask", 1),
                ("GogglesMeson", 1)),
            ["LockerEngineeringElectrical"] = List(("Multitool", 3), ("GloveInsulated", 2), ("ElectricalCable", 3)),
            ["LockerEngineeringWelding"] = List(("WeldingMask", 3), ("Welder", 3)),
            ["LockerAtmospherics"] = List(("HeadsetAtmospheric", 1), ("ToolboxBlue", 1), ("EmergencyOxygenTank", 1), ("FacewearGasMask", 1),
                ("TRayScanner", 1), ("FireExtinguisher", 1), ("RapidPipeDispenser", 1)),

            // secure/medical.dm (the doctor's is medical3) and the medical job closets
            ["LockerMedical"] = List(("HeadsetMedical", 1), ("PortableDefibrillator", 1), ("GloveLatex", 1), ("MedicalBelt", 1)),
            ["LockerCMO"] = List(("HeadsetChiefMedicalOfficer", 1), ("PortableDefibrillator", 1), ("LabCoat", 1), ("GloveLatex", 1)),
            ["LockerChemistry"] = List(("PillBottle", 4), ("Dropper", 1)),
            ["LockerGenetics"] = List(("JumpsuitGenetics", 2), ("LabCoat", 2)),
            ["LockerVirology"] = List(("JumpsuitVirology", 2), ("LabCoat", 2)),

            // secure/scientist.dm and the science job closets
            ["LockerRD"] = List(("HeadsetResearchDirector", 1), ("LabCoat", 1)),
            ["LockerScience"] = List(("JumpsuitSciencePurple", 3), ("LabCoat", 3), ("HeadsetScience", 2), ("FacewearGasMask", 3)),
            ["LockerRobotics"] = List(("LabCoat", 2), ("ShoeSneakersBlack", 2)),

            // secure/security.dm (the officer's is security/sec, whose full belt is the baton and cuffs here)
            ["SecurityLocker"] = List(("ArmorVestSecurity", 1), ("HelmetSecurity", 1), ("HeadsetSecurity", 1), ("GlassesSecurityHud", 1),
                ("FlashlightBlue", 1), ("StunBaton", 1), ("Handcuffs", 1)),
            ["LockerWarden"] = List(("HeadsetSecurity", 1), ("JumpsuitWarden", 1), ("FlashlightBlue", 1), ("Flashbang", 2), ("StunBaton", 1),
                ("Handcuffs", 2)),
            ["LockerHOS"] = List(("HeadsetHeadOfSecurity", 1), ("JumpsuitHeadOfSecurity", 1), ("Flashbang", 2), ("StunBaton", 1),
                ("Handcuffs", 1), ("Pinpointer", 1)),
            ["LockerBomb"] = List(("JumpsuitSecurity", 1), ("ShoeJackboots", 1)),

            // secure/cargo.dm, mine_items.dm and the cargo job closet
            ["LockerQM"] = List(("HeadsetQuartermaster", 1), ("JumpsuitQuartermaster", 1), ("EmergencyOxygenTank", 1)),
            ["LockerCargo"] = List(("JumpsuitCargoAlt", 3), ("ShoeSneakersBlack", 3), ("HeadsetSupply", 1)),
            ["LockerMining"] = List(("HeadsetSupply", 1), ("JumpsuitMiner", 1), ("FlashlightBlue", 1), ("GogglesMeson", 1)),

            // job_closets.dm (jcloset). /tg/ has no clown's locker; this is a spare of the job's own outfit.
            ["LockerCustodial"] = List(("JumpsuitJanitor", 1), ("ShoeGaloshes", 1), ("Janibelt", 1), ("LightReplacer", 1), ("TrashBag", 1),
                ("FlashlightBlue", 1), ("WetFloorSign", 3)),
            ["LockerClown"] = List(("FacewearClownMask", 1), ("JumpsuitClown", 1), ("ShoeClown", 1), ("BikeHorn", 1)),

            // l3closet.dm. Only the janitor's biosuit is in the game.
            ["LockerBiohazard"] = List(("FacewearGasMask", 1), ("OxygenTank", 1)),
            ["LockerBiohazardCustodial"] = List(("BiosuitJanitor", 1), ("BiosuitJanitorHood", 1), ("FacewearGasMask", 1),
                ("EmergencyOxygenTank", 1)),
            ["LockerBiohazardScience"] = List(("FacewearGasMask", 1), ("OxygenTank", 1)),
            ["LockerBiohazardSecurity"] = List(("FacewearGasMask", 1), ("OxygenTank", 1)),
            ["LockerBiohazardVirology"] = List(("FacewearGasMask", 1), ("OxygenTank", 1)),

            // utility_closets.dm. /tg/ rolls the oxygen and tool closets' contents; these are the likeliest rolls.
            ["LockerFire"] = List(("FacewearGasMask", 1), ("OxygenTank", 1), ("FireExtinguisher", 1), ("Crowbar", 1)),
            ["LockerOxygen"] = List(("EmergencyOxygenTank", 2), ("FacewearGasMask", 2)),
            ["LockerRadiation"] = List(("GeigerCounter", 1), ("RadiationSuit", 1), ("RadiationHood", 1)),
            ["LockerTools"] = List(("FlashlightBlue", 1), ("ScrewdriverBlue", 1), ("Wrench", 1), ("Welder", 1), ("Crowbar", 1),
                ("Wirecutters", 1), ("TRayScanner", 1)),

            // wardrobe.dm
            ["LockerWardrobeBlack"] = List(("ShoeSneakersBlack", 3)),
            ["LockerWardrobeGreen"] = List(("ShoeSneakersBlack", 3)),
            ["LockerWardrobeGrey"] = List(("JumpsuitGrey", 3), ("ShoeSneakersBlack", 3)),
            ["LockerWardrobeOrange"] = List(("JumpsuitPrisoner", 3)),
            ["LockerWardrobeRainbow"] = List(("JumpsuitWhite", 1), ("JumpsuitYellow", 1), ("JumpsuitClassicRed", 1), ("JumpsuitClassicBrown", 1),
                ("ShoeSneakersBlack", 1)),
            ["LockerWardrobeRed"] = List(("JumpsuitClassicRed", 3)),
            ["LockerWardrobeWhite"] = List(("JumpsuitWhite", 3)),
            ["LockerWardrobeYellow"] = List(("JumpsuitYellow", 3)),
        };

        /// <summary>How many lockers it changed.</summary>
        public static int SetupAll()
        {
            int changed = 0;
            foreach (string path in LockerPrefabSetup.LockerPaths)
            {
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    Presets.TryGetValue(System.IO.Path.GetFileNameWithoutExtension(path), out string[] items);
                    if (!Setup(root, items))
                    {
                        continue;
                    }

                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    changed++;
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            return changed;
        }

        /// <summary>The container a player opens, which the preset goes into; a locker's note slot is a container too.</summary>
        public static AttachedContainer StorageOf(GameObject locker) =>
            locker.GetComponentInChildren<ContainerInteractive>(true).attachedContainer;

        private static bool Setup(GameObject root, string[] items)
        {
            bool has = root.TryGetComponent(out ContainerStartingContents preset);
            if (items == null)
            {
                if (has)
                {
                    Object.DestroyImmediate(preset, true);
                }

                return has;
            }

            if (!has)
            {
                preset = root.AddComponent<ContainerStartingContents>();
            }

            AttachedContainer storage = StorageOf(root);
            bool changed = !has;

            // On, so a mapper's additions save beside the preset.
            SerializedObject container = new(storage);
            container.FindProperty("_saveContents").boolValue = true;
            changed |= container.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject packed = new(preset);
            packed.FindProperty("_container").objectReferenceValue = storage;
            SerializedProperty list = packed.FindProperty("_items");
            list.arraySize = items.Length;
            for (int i = 0; i < items.Length; i++)
            {
                list.GetArrayElementAtIndex(i).objectReferenceValue = Reference(items[i]);
            }

            return packed.ApplyModifiedPropertiesWithoutUndo() || changed;
        }

        private static ObjectAssetReference Reference(string item)
        {
            ObjectAssetReference reference = DB.LoadAssetAtPath<ObjectAssetReference>(References + item + ".asset");
            return reference != null ? reference : throw new System.IO.FileNotFoundException($"No item asset reference named {item}");
        }

        private static string[] List(params (string Item, int Count)[] entries) =>
            entries.SelectMany(entry => Enumerable.Repeat(entry.Item, entry.Count)).ToArray();
    }
}
#endif
