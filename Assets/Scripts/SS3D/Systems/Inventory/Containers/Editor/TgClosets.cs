#if UNITY_EDITOR
using System.Collections.Generic;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// What /tg/ puts in each type of locker, whole and by its own item ids, whether or not SS3D has the item:
    /// <c>PopulateContents</c> in code/game/objects/structures/crates_lockers/closets, read 2027-01-01. An id is a type path
    /// without its <c>/obj/item/</c>. <see cref="TgItems"/> says which SS3D item each one is, and
    /// <see cref="LockerPresetSetup"/> packs those. Change a row only when /tg/ does, or to decide otherwise on purpose.
    /// </summary>
    public static class TgClosets
    {
        /// <summary>Locker prefab name → the /tg/ closet it is, with its contents in /tg/'s order.</summary>
        public static readonly IReadOnlyDictionary<string, TgCloset> ByLocker = new Dictionary<string, TgCloset>
        {
            // closets.dm, secure/_secure.dm, syndicate.dm: /tg/ leaves these types empty
            ["Locker"] = Closet("closet"),
            ["LockerSecure"] = Closet("closet/secure_closet"),
            ["LockerReinforced"] = Closet("closet/secure_closet"),
            ["LockerFreezer"] = Closet("closet/secure_closet/freezer"),
            ["LockerFreezerReinforced"] = Closet("closet/secure_closet/freezer"),
            ["LockerEvidence"] = Closet("closet/secure_closet/evidence"),
            ["LockerSyndicate"] = Closet("closet/syndicate"),

            // secure/engineering.dm
            ["LockerCE"] = Closet("closet/secure_closet/engineering_chief",
                "storage/bag/garment/engineering_chief", "disk/computer/command/ce", "radio/headset/heads/ce", "megaphone/command",
                "holosign_creator/atmos", "assembly/flash/handheld", "door_remote/chief_engineer", "storage/lockbox/medal/engineering",
                "circuitboard/machine/techfab/department/engineering", "extinguisher/advanced", "storage/box/skillchips/engineering",
                "storage/box/stickers/chief_engineer", "blueprints", "pipe_dispenser", "storage/photo_album/ce"),
            ["LockerEngineering"] = Closet("closet/secure_closet/engineering_personal",
                "radio/headset/headset_eng", "storage/toolbox/mechanical", "tank/internals/emergency_oxygen/engi",
                "holosign_creator/engineering", "clothing/mask/gas", "clothing/glasses/meson/engine", "storage/box/emptysandbags",
                "storage/bag/construction"),
            ["LockerEngineeringElectrical"] = Closet("closet/secure_closet/engineering_electrical",
                ("inducer", 2), ("storage/toolbox/electrical", 3), ("electronics/apc", 3), ("multitool", 3),
                ("clothing/gloves/color/yellow", 2)),
            ["LockerEngineeringWelding"] = Closet("closet/secure_closet/engineering_welding",
                ("clothing/head/utility/welding", 3), ("weldingtool", 3)),
            ["LockerAtmospherics"] = Closet("closet/secure_closet/atmospherics",
                "radio/headset/headset_eng", "storage/toolbox/mechanical", "tank/internals/emergency_oxygen/engi", "holosign_creator/atmos",
                "watertank/atmos", "clothing/suit/utility/fire/atmos", "clothing/gloves/atmos", "clothing/mask/gas/atmos",
                "clothing/head/utility/hardhat/welding/atmos", "clothing/glasses/meson/engine/tray", "extinguisher/advanced", "pipe_dispenser"),

            // secure/medical.dm and job_closets.dm
            ["LockerMedical"] = Closet("closet/secure_closet/medical3",
                "radio/headset/headset_med", "defibrillator/loaded", "clothing/gloves/latex/nitrile", "storage/belt/medical",
                "clothing/glasses/hud/health"),
            ["LockerSurgery"] = Closet("closet/secure_closet/medical2", ("tank/internals/anesthetic", 3), ("clothing/mask/breath/muzzle", 3)),
            ["LockerCMO"] = Closet("closet/secure_closet/chief_medical",
                "clothing/suit/bio_suit/cmo", "clothing/head/bio_hood/cmo", "storage/bag/garment/chief_medical", "disk/computer/command/cmo",
                "radio/headset/heads/cmo", "megaphone/command", "assembly/flash/handheld", "autosurgeon/medical_hud",
                "door_remote/chief_medical_officer", "clothing/neck/petcollar", "pet_carrier",
                "circuitboard/machine/techfab/department/medical", "storage/lockbox/medal/med", "reagent_containers/hypospray/cmo",
                "defibrillator/compact/loaded/cmo", "storage/photo_album/cmo"),
            ["LockerChemistry"] = Closet("closet/secure_closet/chemical",
                ("storage/box/pillbottles", 2), ("storage/box/medigels", 2), "ph_booklet", "reagent_containers/dropper",
                "reagent_containers/cup/bottle/acidic_buffer"),
            ["LockerGenetics"] = Closet("closet/wardrobe/genetics_white",
                ("clothing/under/rank/rnd/geneticist", 2), ("clothing/shoes/sneakers/white", 2), ("clothing/suit/toggle/labcoat/genetics", 2),
                ("storage/backpack/genetics", 2), ("storage/backpack/satchel/gen", 2), ("storage/backpack/messenger/gen", 2),
                ("storage/backpack/duffelbag/genetics", 2)),
            ["LockerVirology"] = Closet("closet/wardrobe/virology_white",
                ("clothing/under/rank/medical/virologist", 2), ("clothing/shoes/sneakers/white", 2),
                ("clothing/suit/toggle/labcoat/virologist", 2), ("clothing/mask/surgical", 2), ("storage/backpack/virology", 2),
                ("storage/backpack/satchel/vir", 2), ("storage/backpack/messenger/vir", 2), ("storage/backpack/duffelbag/virology", 2)),

            // secure/scientist.dm and job_closets.dm
            ["LockerRD"] = Closet("closet/secure_closet/research_director",
                "clothing/suit/bio_suit/scientist", "clothing/head/bio_hood/scientist", "storage/bag/garment/research_director",
                "disk/computer/command/rd", "radio/headset/heads/rd", "megaphone/command", "storage/lockbox/medal/sci",
                "assembly/flash/handheld", "door_remote/research_director", "circuitboard/machine/techfab/department/science",
                "storage/box/skillchips/science", "clothing/suit/armor/reactive/teleport", "laser_pointer", "storage/photo_album/rd"),
            ["LockerScience"] = Closet("closet/wardrobe/science_white",
                "clothing/accessory/pocketprotector", ("storage/backpack/science", 2), ("storage/backpack/satchel/science", 2),
                ("storage/backpack/duffelbag/science", 2), "clothing/suit/hooded/wintercoat/science", ("clothing/under/rank/rnd/scientist", 3),
                ("clothing/suit/toggle/labcoat/science", 3), ("clothing/shoes/sneakers/white", 3), ("radio/headset/headset_sci", 2),
                ("clothing/mask/gas", 3)),
            ["LockerRobotics"] = Closet("closet/wardrobe/robotics_black",
                ("clothing/glasses/hud/diagnostic", 2), ("clothing/under/rank/rnd/roboticist", 2), ("clothing/suit/toggle/labcoat", 2),
                ("clothing/shoes/sneakers/black", 2), ("clothing/gloves/fingerless", 2), ("clothing/head/soft/black", 2),
                Chance(40, "clothing/mask/bandana/skull/black", 2)),

            // secure/security.dm and utility_closets.dm
            ["SecurityLocker"] = Closet("closet/secure_closet/security/sec",
                "clothing/suit/armor/vest/alt/sec", "clothing/head/helmet/sec", "radio/headset/headset_sec", "radio/headset/headset_sec/alt",
                "clothing/glasses/hud/security/sunglasses", "flashlight/seclite", "clothing/gloves/tackler", "storage/belt/security/full"),
            ["LockerWarden"] = Closet("closet/secure_closet/warden",
                "dog_bone", "radio/headset/headset_sec", "holosign_creator/security", "storage/bag/garment/warden", "storage/box/zipties",
                "storage/box/flashbangs", "storage/belt/security/full", "flashlight/seclite", "door_remote/head_of_security",
                "storage/belt/bandolier", "gun/ballistic/shotgun/automatic/combat/compact"),
            ["LockerHOS"] = Closet("closet/secure_closet/hos",
                "disk/computer/command/hos", "radio/headset/heads/hos", "radio/headset/heads/hos/alt", "storage/bag/garment/hos",
                "storage/lockbox/medal/sec", "megaphone/sec", "holosign_creator/security", "storage/lockbox/loyalty", "storage/box/flashbangs",
                "shield/riot/tele", "storage/belt/security/full", "circuitboard/machine/techfab/department/security", "gun/energy/e_gun/hos",
                "pinpointer/nuke", "storage/photo_album/hos"),
            ["LockerArmory"] = Closet("closet/secure_closet/armory1, armory2 and armory3",
                ("clothing/suit/armor/riot", 3), ("clothing/head/helmet/toggleable/riot", 3), ("shield/riot", 3),
                "clothing/suit/hooded/ablative", ("storage/box/firingpins", 2), ("storage/box/rubbershot", 3),
                ("gun/ballistic/shotgun/riot", 3), "gun/energy/ionrifle", ("gun/energy/laser/pistol", 3), ("gun/energy/e_gun", 3),
                ("gun/energy/laser", 3)),
            ["LockerBomb"] = Closet("closet/bombcloset/security",
                "clothing/suit/utility/bomb_suit/security", "clothing/under/rank/security/officer", "clothing/shoes/jackboots",
                "clothing/head/utility/bomb_hood/security"),

            // secure/cargo.dm, job_closets.dm and code/modules/mining/mine_items.dm
            ["LockerQM"] = Closet("closet/secure_closet/quartermaster",
                "storage/lockbox/medal/cargo", "radio/weather_monitor", "radio/headset/heads/qm", "megaphone/cargo", "assembly/flash/handheld",
                "tank/internals/emergency_oxygen", "universal_scanner", "door_remote/quartermaster",
                "circuitboard/machine/techfab/department/cargo", "circuitboard/machine/ore_silo", "storage/bag/garment/quartermaster",
                "card/id/departmental_budget/car", "storage/photo_album/qm"),
            ["LockerCargo"] = Closet("closet/wardrobe/cargotech",
                "clothing/suit/hooded/wintercoat/cargo", ("clothing/under/rank/cargo/tech", 3), ("clothing/shoes/sneakers/black", 3),
                ("clothing/gloves/fingerless", 3), ("clothing/head/soft", 3), "radio/headset/headset_cargo"),
            ["LockerMining"] = Closet("closet/secure_closet/miner",
                ("stack/sheet/mineral/sandbags", 5), "storage/box/emptysandbags", "card/mining_point_card", "shovel", "pickaxe/mini",
                "radio/headset/headset_cargo/mining", "flashlight/seclite", "storage/bag/plants", "storage/bag/ore", "mining_scanner",
                "clothing/glasses/meson", "survivalcapsule", "assault_pod/mining", "gun/energy/recharge/kinetic_accelerator"),

            // job_closets.dm
            ["LockerCustodial"] = Closet("closet/jcloset",
                "clothing/under/rank/civilian/janitor", "clothing/gloves/color/black", "clothing/head/soft/purple", "paint/paint_remover",
                "melee/flyswatter", "flashlight", ("clothing/suit/caution", 3), "holosign_creator", "lightreplacer", "soap",
                "storage/bag/trash", "clothing/shoes/galoshes", "watertank/janitor", "storage/belt/janitor"),

            // /tg/ has no clown's or mime's closet: a spare of the job's outfit (code/modules/jobs/job_types)
            ["LockerClown"] = Ours("clothing/mask/gas/clown_hat", "clothing/under/rank/civilian/clown", "clothing/shoes/clown_shoes", "bikehorn"),
            ["LockerMime"] = Ours(
                "clothing/mask/gas/mime", "clothing/under/rank/civilian/mime", "clothing/suit/toggle/suspenders",
                "clothing/gloves/color/white", "clothing/head/beret/frenchberet", "clothing/shoes/laceup"),

            // l3closet.dm
            ["LockerBiohazard"] = Closet("closet/l3closet",
                "storage/bag/bio", "clothing/suit/bio_suit/general", "clothing/head/bio_hood/general", "clothing/mask/breath",
                "tank/internals/oxygen", "reagent_containers/syringe/antiviral"),
            ["LockerBiohazardCustodial"] = Closet("closet/l3closet/janitor",
                "clothing/suit/bio_suit/janitor", "clothing/head/bio_hood/janitor", "clothing/mask/breath", "tank/internals/oxygen",
                "reagent_containers/syringe/antiviral"),
            ["LockerBiohazardScience"] = Closet("closet/l3closet/scientist",
                "storage/bag/xeno", "clothing/suit/bio_suit/scientist", "clothing/head/bio_hood/scientist", "clothing/mask/breath",
                "tank/internals/oxygen"),
            ["LockerBiohazardSecurity"] = Closet("closet/l3closet/security",
                "clothing/suit/bio_suit/security", "clothing/head/bio_hood/security", "clothing/mask/breath", "tank/internals/oxygen",
                "reagent_containers/syringe/antiviral"),
            ["LockerBiohazardVirology"] = Closet("closet/l3closet/virology",
                "storage/bag/bio", "clothing/suit/bio_suit/virology", "clothing/head/bio_hood/virology", "clothing/mask/breath",
                "tank/internals/oxygen", "reagent_containers/syringe/antiviral"),

            // utility_closets.dm. The oxygen closet rolls one of five sets; these are the chances of each item over all of them
            ["LockerFire"] = Closet("closet/firecloset",
                "clothing/suit/utility/fire/firefighter", "clothing/mask/gas", "tank/internals/oxygen/red", "extinguisher",
                "clothing/head/utility/hardhat/red", "crowbar/large/emergency"),
            ["LockerOxygen"] = Closet("closet/emcloset",
                Chance(70, "tank/internals/emergency_oxygen"), Chance(90, "clothing/mask/breath"), Chance(40, "storage/toolbox/emergency"),
                Chance(20, "tank/internals/emergency_oxygen"), Chance(20, "clothing/mask/breath"), Chance(20, "tank/internals/oxygen"),
                Chance(20, "storage/medkit/emergency")),
            ["LockerRadiation"] = Closet("closet/radiation",
                "geiger_counter", "clothing/suit/utility/radiation", "clothing/head/utility/radiation"),
            ["LockerTools"] = Closet("closet/toolcloset",
                Chance(40, "clothing/suit/hazardvest"), Chance(70, "flashlight"), Chance(70, "screwdriver"), Chance(70, "wrench"),
                Chance(70, "weldingtool"), Chance(70, "crowbar"), Chance(70, "wirecutters"), Chance(70, "t_scanner"),
                Chance(20, "storage/belt/utility"), Chance(30, "stack/cable_coil", 3), Chance(20, "multitool"),
                Chance(40, "clothing/head/utility/hardhat"), Chance(5, "clothing/gloves/color/yellow")),

            // wardrobe.dm
            ["LockerWardrobeBlack"] = Closet("closet/wardrobe/black",
                ("clothing/under/color/black", 3), ("clothing/under/color/jumpskirt/black", 3), Chance(25, "clothing/suit/jacket/leather"),
                Chance(20, "clothing/suit/jacket/leather/biker"), ("clothing/shoes/sneakers/black", 3), ("clothing/head/hats/tophat", 3),
                ("clothing/head/soft/black", 3), ("clothing/mask/bandana/black", 2), Chance(40, "clothing/mask/bandana/skull/black")),
            ["LockerWardrobeBlue"] = Closet("closet/wardrobe",
                ("clothing/under/color/blue", 3), ("clothing/under/color/jumpskirt/blue", 3), ("clothing/shoes/sneakers/brown", 3)),
            ["LockerWardrobeGreen"] = Closet("closet/wardrobe/green",
                ("clothing/under/color/green", 3), ("clothing/under/color/jumpskirt/green", 3), ("clothing/shoes/sneakers/black", 3),
                ("clothing/mask/bandana/green", 2)),
            ["LockerWardrobeGrey"] = Closet("closet/wardrobe/grey",
                ("clothing/under/color/grey", 3), ("clothing/under/color/jumpskirt/grey", 3), ("clothing/shoes/sneakers/black", 3),
                ("clothing/head/soft/grey", 3), Chance(50, "storage/backpack/duffelbag"), Chance(40, "clothing/mask/bandana/black", 2),
                Chance(40, "clothing/under/misc/assistantformal", 2), Chance(30, "clothing/suit/hooded/wintercoat"),
                Chance(30, "clothing/shoes/winterboots"), Chance(30, "clothing/accessory/pocketprotector")),
            ["LockerWardrobeOrange"] = Closet("closet/wardrobe/orange",
                ("clothing/under/rank/prisoner", 3), ("clothing/under/rank/prisoner/skirt", 3), ("clothing/shoes/sneakers/orange", 3)),
            ["LockerWardrobeRainbow"] = Closet("closet/wardrobe/mixed",
                Chance(40, "clothing/suit/jacket/bomber"), "clothing/under/color/white", "clothing/under/color/jumpskirt/white",
                "clothing/under/color/blue", "clothing/under/color/jumpskirt/blue", "clothing/under/color/yellow",
                "clothing/under/color/jumpskirt/yellow", "clothing/under/color/green", "clothing/under/color/jumpskirt/green",
                "clothing/under/color/orange", "clothing/under/color/jumpskirt/orange", "clothing/under/color/pink",
                "clothing/under/color/jumpskirt/pink", "clothing/under/color/red", "clothing/under/color/jumpskirt/red",
                "clothing/under/color/darkblue", "clothing/under/color/jumpskirt/darkblue", "clothing/under/color/teal",
                "clothing/under/color/jumpskirt/teal", "clothing/under/color/lightpurple", "clothing/under/color/jumpskirt/lightpurple",
                "clothing/mask/bandana/red", "clothing/mask/bandana/blue", "clothing/mask/bandana/gold", "clothing/shoes/sneakers/black",
                "clothing/shoes/sneakers/brown", "clothing/shoes/sneakers/white", Chance(30, "clothing/suit/hooded/wintercoat"),
                Chance(30, "clothing/shoes/winterboots")),
            ["LockerWardrobeWhite"] = Closet("closet/wardrobe/white",
                ("clothing/under/color/white", 3), ("clothing/under/color/jumpskirt/white", 3), ("clothing/shoes/sneakers/white", 3),
                ("clothing/head/soft/mime", 3), ("clothing/mask/bandana/white", 2)),
            ["LockerWardrobeYellow"] = Closet("closet/wardrobe/yellow",
                ("clothing/under/color/yellow", 3), ("clothing/under/color/jumpskirt/yellow", 3), ("clothing/shoes/sneakers/orange", 3),
                ("clothing/mask/bandana/gold", 2)),

            // /tg/ has no plain red or purple wardrobe (its wardrobe/red is security's uniforms): filled as its other colours are
            ["LockerWardrobeRed"] = Ours(("clothing/under/color/red", 3), ("clothing/under/color/jumpskirt/red", 3)),
            ["LockerWardrobePurple"] = Ours(("clothing/under/color/lightpurple", 3), ("clothing/under/color/jumpskirt/lightpurple", 3)),
        };

        /// <summary>
        /// What /tg/ packs in a bag or belt that is itself in a locker (storage/garment.dm, storage/belt.dm). While SS3D
        /// doesn't have the bag, its contents lie loose in the locker.
        /// </summary>
        public static readonly IReadOnlyDictionary<string, TgItem[]> Bags = new Dictionary<string, TgItem[]>
        {
            ["storage/bag/garment/engineering_chief"] = List(
                "clothing/under/rank/engineering/chief_engineer", "clothing/under/rank/engineering/chief_engineer/skirt",
                "clothing/under/rank/engineering/chief_engineer/turtleneck", "clothing/under/rank/engineering/chief_engineer/turtleneck/skirt",
                "clothing/suit/hooded/wintercoat/engineering/ce", "clothing/glasses/meson/engine", "clothing/gloves/chief_engineer",
                "clothing/head/utility/hardhat/white", "clothing/head/utility/hardhat/welding/white", "clothing/neck/cloak/ce",
                "clothing/shoes/workboots"),
            ["storage/bag/garment/chief_medical"] = List(
                "clothing/under/rank/medical/chief_medical_officer", "clothing/under/rank/medical/chief_medical_officer/skirt",
                "clothing/under/rank/medical/chief_medical_officer/scrubs", "clothing/under/rank/medical/chief_medical_officer/turtleneck",
                "clothing/under/rank/medical/chief_medical_officer/turtleneck/skirt", "clothing/suit/hooded/wintercoat/medical/cmo",
                "clothing/suit/toggle/labcoat/cmo", "clothing/gloves/latex/nitrile", "clothing/head/beret/medical/cmo",
                "clothing/head/utility/surgerycap/cmo", "clothing/neck/cloak/cmo", "clothing/shoes/sneakers/white",
                "storage/backpack/chief_medic", "storage/backpack/satchel/chief_medic", "storage/backpack/duffelbag/chief_medic",
                "storage/backpack/messenger/chief_medic"),
            ["storage/bag/garment/research_director"] = List(
                "clothing/under/rank/rnd/research_director", "clothing/under/rank/rnd/research_director/skirt",
                "clothing/under/rank/rnd/research_director/alt", "clothing/under/rank/rnd/research_director/alt/skirt",
                "clothing/under/rank/rnd/research_director/turtleneck", "clothing/under/rank/rnd/research_director/turtleneck/skirt",
                "clothing/suit/hooded/wintercoat/science/rd", "clothing/head/beret/science/rd", "clothing/gloves/color/black",
                "clothing/neck/cloak/rd", "clothing/shoes/jackboots"),
            ["storage/bag/garment/hos"] = List(
                "clothing/under/rank/security/head_of_security", "clothing/under/rank/security/head_of_security/skirt",
                "clothing/under/rank/security/head_of_security/alt", "clothing/under/rank/security/head_of_security/alt/skirt",
                "clothing/under/rank/security/head_of_security/grey", "clothing/under/rank/security/head_of_security/parade",
                "clothing/under/rank/security/head_of_security/parade/female", "clothing/gloves/tackler/combat", "clothing/suit/armor/hos",
                "clothing/suit/armor/hos/hos_formal", "clothing/suit/armor/hos/trenchcoat/winter", "clothing/suit/armor/vest/leather",
                "clothing/glasses/hud/security/sunglasses/eyepatch", "clothing/glasses/hud/security/sunglasses/gars/giga",
                "clothing/head/hats/hos/beret", "clothing/head/hats/hos/cap", "clothing/mask/gas/sechailer/swat", "clothing/neck/cloak/hos"),
            ["storage/bag/garment/warden"] = List(
                "clothing/suit/armor/vest/warden", "clothing/head/hats/warden", "clothing/head/hats/warden/drill",
                "clothing/head/hats/warden/red", "clothing/head/beret/sec/navywarden", "clothing/suit/armor/vest/warden/alt",
                "clothing/under/rank/security/warden/formal", "clothing/under/rank/security/warden/skirt", "clothing/gloves/kaza_ruk/sec",
                "clothing/glasses/hud/security/sunglasses", "clothing/mask/gas/sechailer"),
            ["storage/bag/garment/quartermaster"] = List(
                "clothing/under/rank/cargo/qm", "clothing/under/rank/cargo/qm/skirt", "clothing/suit/hooded/wintercoat/cargo/qm",
                "clothing/suit/utility/fire/firefighter", "clothing/gloves/fingerless", "clothing/suit/jacket/quartermaster",
                "clothing/head/soft", "clothing/mask/gas", "clothing/neck/cloak/qm", "clothing/shoes/sneakers/brown"),
            ["storage/belt/security/full"] = List(
                "reagent_containers/spray/pepper", "restraints/handcuffs", "grenade/flashbang", "assembly/flash/handheld",
                "melee/baton/security/loaded"),
        };

        private static TgCloset Closet(string type, params TgItem[] items) => new(type, items);

        private static TgCloset Ours(params TgItem[] items) => new(null, items);

        private static TgItem[] List(params TgItem[] items) => items;

        /// <summary>An item /tg/ rolls for, by its <c>prob</c> in percent.</summary>
        private static TgItem Chance(int percent, string id, int count = 1) => new(id, count, percent);

        public readonly struct TgItem
        {
            public readonly string Id;
            public readonly int Count;
            public readonly int Percent;

            public TgItem(string id, int count, int percent)
            {
                Id = id;
                Count = count;
                Percent = percent;
            }

            public static implicit operator TgItem(string id) => new(id, 1, 100);

            public static implicit operator TgItem((string Id, int Count) item) => new(item.Id, item.Count, 100);
        }

        public sealed class TgCloset
        {
            /// <summary>Its /tg/ type, after <c>/obj/structure/</c>; null for a locker /tg/ doesn't have.</summary>
            public readonly string Type;
            public readonly IReadOnlyList<TgItem> Items;

            public TgCloset(string type, IReadOnlyList<TgItem> items)
            {
                Type = type;
                Items = items;
            }
        }
    }
}
#endif
