using System;
using System.Collections.Generic;
using SS3D.Systems.Botany;
using SS3D.Systems.Entities.Grabbing;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Restraints;
using SS3D.Systems.Substances;

namespace SS3D.Systems.ActionMessages
{
    /// <summary>
    /// Action line keys in the Examine string table with their English templates. Arguments: {0} the
    /// actor's name, {1} the target's, {2} the item's, each formatted by the viewer
    /// (examine feedback Decision 10), and {3} an amount in mL in words. The text never travels on the wire, only the key
    /// and the number.
    /// </summary>
    public static class ActionMessageKeys
    {
        public const string ExamineCue = "action.examine_cue";
        public const string TakeBlind = "action.take_blind";
        public const string TakeOpen = "action.take_open";
        public const string PutOn = "action.put_on";
        public const string LightSwitch = "action.light_switch";
        public const string PlantCharge = "action.plant_charge";
        public const string NukeLoadDisk = "action.nuke_load_disk";
        public const string NukeArm = "action.nuke_arm";
        public const string NukeOpenPanel = "action.nuke_open_panel";
        public const string NukeCutWires = "action.nuke_cut_wires";
        public const string BoltDown = "action.bolt_down";
        public const string Unbolt = "action.unbolt";
        public const string LiftMachine = "action.lift_machine";
        public const string PutMachineDown = "action.put_machine_down";
        public const string PryAirlockOpen = "action.pry_airlock_open";
        public const string PryAirlockShut = "action.pry_airlock_shut";
        public const string Knock = "action.knock";
        public const string PullFireAlarm = "action.pull_fire_alarm";
        public const string ResetFireAlarm = "action.reset_fire_alarm";
        public const string ShockedBy = "action.shocked_by";
        public const string ShockFelt = "action.shock_felt";
        public const string DrowsyFelt = Sedation.DrowsyLine;
        public const string SlippedOn = "action.slipped_on";
        public const string SlippedOnFloor = "action.slipped_on_floor";
        public const string MopIsDry = "action.mop_is_dry";
        public const string IsEmpty = "action.is_empty";
        public const string ThrowsUp = "action.throws_up";
        public const string Pees = "action.pees";
        public const string Poops = "action.poops";
        public const string PeesInto = "action.pees_into";
        public const string PoopsInto = "action.poops_into";
        public const string NoNeedToGo = "action.no_need_to_go";
        public const string CrushedBy = "action.crushed_by";
        public const string CrushFelt = "action.crush_felt";
        public const string OtherHandBusy = "action.other_hand_busy";

        /// <summary>The stack in hand ({0}) and the one clicked ({2}) are different items.</summary>
        public const string StackDifferent = "action.stack_different";

        /// <summary>Two stacks together are more than one holds ({0}).</summary>
        public const string StackTooMany = "action.stack_too_many";
        public const string PointAtPerson = "action.point_at_person";
        public const string PointAtThing = "action.point_at_thing";
        public const string PointAtNothing = "action.point_at_nothing";
        public const string PointAtSelf = "action.point_at_self";
        public const string Hug = HelpTouchRules.HugLine;
        public const string PatHead = HelpTouchRules.PatHeadLine;
        public const string Shake = HelpTouchRules.ShakeLine;
        public const string HelpedUp = HelpTouchRules.HelpedUpLine;
        public const string Pet = "action.pet";
        public const string PetNamed = "action.pet_named";
        public const string HitCreature = "action.hit_creature";
        public const string HitCreatureNamed = "action.hit_creature_named";
        public const string KickCreature = "action.kick_creature";
        public const string KickCreatureNamed = "action.kick_creature_named";
        public const string BotLocked = "action.bot_locked";
        public const string HatchLocked = "action.hatch_locked";
        public const string HatchOpen = "action.hatch_open";
        public const string MuleKnocks = "action.mule_knocks";
        public const string MuleKnocksFelt = "action.mule_knocks_felt";
        public const string MuleDrivesOver = "action.mule_drives_over";
        public const string MuleDrivesOverFelt = "action.mule_drives_over_felt";
        public const string MuleSlows = "action.mule_slows";
        public const string MuleBlowsApart = "action.mule_blows_apart";
        public const string DisposalInsert = "action.disposal_insert";
        public const string DisposalEmptyBag = "action.disposal_empty_bag";
        public const string DisposalHandleDown = "action.disposal_handle_down";
        public const string DisposalHandleUp = "action.disposal_handle_up";
        public const string DisposalPumpOn = "action.disposal_pump_on";
        public const string DisposalPumpOff = "action.disposal_pump_off";
        public const string DisposalEject = "action.disposal_eject";
        public const string DisposalOutletAdjusted = "action.disposal_outlet_adjusted";
        public const string MachineLinkSaved = "action.machine_link_saved";
        public const string MachineLinkSet = "action.machine_link_set";
        public const string MachineLinkEmpty = "action.machine_link_empty";
        public const string ConveyorUnderSelf = "action.conveyor_under_self";
        public const string ConveyorOnBelt = "action.conveyor_on_belt";
        public const string ConveyorNoBelts = "action.conveyor_no_belts";
        public const string ConveyorNoFloor = "action.conveyor_no_floor";
        public const string ConveyorWire = "action.conveyor_wire";
        public const string DisposalWrapped = "action.disposal_wrapped";
        public const string DisposalUnwrapped = "action.disposal_unwrapped";
        public const string DisposalWrapBolted = "action.disposal_wrap_bolted";
        public const string DisposalWrapPaper = "action.disposal_wrap_paper";
        public const string DisposalWrapFastened = "action.disposal_wrap_fastened";
        public const string DisposalNoteAttached = "action.disposal_note_attached";
        public const string DisposalNoteThere = "action.disposal_note_there";
        public const string MailNotYours = "action.mail_not_yours";
        public const string CashNoAccount = "action.cash_no_account";
        public const string CashNoCard = "action.cash_no_card";
        public const string MarketNoPower = "action.market_no_power";
        public const string MarketAlloy = "action.market_alloy";
        public const string MarketWorthless = "action.market_worthless";
        public const string MarketBlock = "action.market_block";
        public const string StockTurning = "action.stock_turning";
        public const string StockLiquid = "action.stock_liquid";
        public const string DisposalTaggerHung = "action.disposal_tagger_hung";
        public const string DisposalTaggerTaken = "action.disposal_tagger_taken";
        public const string DisposalTaggerThere = "action.disposal_tagger_there";
        public const string DisposalClimbStart = "action.disposal_climb_start";
        public const string DisposalClimbed = "action.disposal_climbed";
        public const string DisposalClimbedOut = "action.disposal_climbed_out";
        public const string ClimbStart = "action.climb_start";
        public const string Climbed = "action.climbed";
        public const string ClimbKnockedOff = "action.climb_knocked_off";
        public const string ClimbNoRoom = "action.climb_no_room";
        public const string ShattersUnder = "action.shatters_under";
        public const string DisposalStopped = "action.disposal_stopped";
        public const string DisposalStruggle = "action.disposal_struggle";
        public const string DisposalSlid = "action.disposal_slid";
        public const string DisposalNoRoom = "action.disposal_no_room";
        public const string DisposalDispenserSet = "action.disposal_dispenser_set";
        public const string StasisLieDown = "action.stasis_lie_down";
        public const string StasisPutStart = "action.stasis_put_start";
        public const string StasisPut = "action.stasis_put";
        public const string StasisTookOff = "action.stasis_took_off";
        public const string DisposalPutStart = "action.disposal_put_start";
        public const string DisposalPut = "action.disposal_put";
        public const string DisposalShoved = "action.disposal_shoved";
        public const string DisposalWontFit = "action.disposal_wont_fit";
        public const string DisposalFrontOnly = "action.disposal_front_only";
        public const string DisposalPanelShut = "action.disposal_panel_shut";
        public const string DisposalBusy = "action.disposal_busy";
        public const string DisposalNotWelded = "action.disposal_not_welded";
        public const string AssemblyBoltFrameFirst = "action.assembly_bolt_frame_first";
        public const string AssemblyTooManyBots = "action.assembly_too_many_bots";
        public const string WelderOff = "action.welder_off";
        public const string FloorNeedsWrench = "action.floor_needs_wrench";
        public const string WelderNoFuel = "action.welder_no_fuel";
        public const string WelderRefuelled = "action.welder_refuelled";
        public const string WelderRefuelledLit = "action.welder_refuelled_lit";
        public const string AssemblyPartsReplaced = "action.assembly_parts_replaced";
        public const string AssemblyPartsInstalled = "action.assembly_parts_installed";
        public const string AssemblyPartsListed = "action.assembly_parts_listed";
        public const string AssemblyNoBetterParts = "action.assembly_no_better_parts";
        public const string AssemblyAlsoNeeds = "action.assembly_also_needs";
        public const string AssemblyNoPartsToInstall = "action.assembly_no_parts_to_install";
        public const string DisposalStuck = "action.disposal_stuck";
        public const string DisposalFilterAdded = "action.disposal_filter_added";
        public const string DisposalFilterRemoved = "action.disposal_filter_removed";
        public const string DisposalAttached = "action.disposal_attached";
        public const string DisposalDetached = "action.disposal_detached";
        public const string DisposalAttachFirst = "action.disposal_attach_first";
        public const string DisposalRemovePlating = "action.disposal_remove_plating";
        public const string PipeUnsafe = "action.pipe_unsafe";
        public const string PipeUnwrench = "action.pipe_unwrench";
        public const string PipeThrown = "action.pipe_thrown";
        public const string PipeBurst = "action.pipe_burst";
        public const string PipeWrenchDown = "action.pipe_wrench_down";
        public const string CableCut = "action.cable_cut";
        public const string CableRead = "action.cable_read";
        public const string PipeNoPlating = "action.pipe_no_plating";
        public const string PipeInWall = "action.pipe_in_wall";
        public const string PipeFloorInTheWay = "action.pipe_floor_in_the_way";
        public const string PipeLayerTaken = "action.pipe_layer_taken";
        public const string DisposalNoPlating = "action.disposal_no_plating";
        public const string DisposalNotOnWalls = "action.disposal_not_on_walls";
        public const string DisposalPipeThere = "action.disposal_pipe_there";
        public const string DisposalNeedsTrunk = "action.disposal_needs_trunk";
        public const string DisposalMachineThere = "action.disposal_machine_there";
        public const string DisposalMachineAbove = "action.disposal_machine_above";
        public const string DisposalWelded = "action.disposal_welded";
        public const string DisposalPanelOpened = "action.disposal_panel_opened";
        public const string DisposalPanelClosed = "action.disposal_panel_closed";
        public const string DisposalLanded = "action.disposal_landed";
        public const string DisposalBounced = "action.disposal_bounced";
        public const string DisposalTagShown = "action.disposal_tag_shown";
        public const string TrashBagGathered = "action.trash_bag_gathered";
        public const string DeviceInserted = "action.device_inserted";
        public const string DeviceSwapped = "action.device_swapped";
        public const string DeviceTakenOut = "action.device_taken_out";
        public const string DeviceCellRemoved = "action.device_cell_removed";
        public const string DeviceNoFit = "action.device_no_fit";
        public const string DeviceCellFull = "action.device_cell_full";
        public const string DeviceCellTooBig = "action.device_cell_too_big";
        public const string DeviceAccessDenied = "action.device_access_denied";
        public const string TrashBagNoRoom = "action.trash_bag_no_room";
        public const string TrashBagTooBig = "action.trash_bag_too_big";
        public const string TrashBagCantHold = "action.trash_bag_cant_hold";
        public const string TrashBagNothing = "action.trash_bag_nothing";
        public const string TrashBagModeAll = "action.trash_bag_mode_all";
        public const string TrashBagModeSame = "action.trash_bag_mode_same";
        public const string TrashBagModeOne = "action.trash_bag_mode_one";
        public const string PosterRip = "action.poster_rip";
        public const string PosterNotInLine = "action.poster_not_in_line";
        public const string PosterNotAWall = "action.poster_not_a_wall";
        public const string PosterNoRoom = "action.poster_no_room";
        public const string BatonStun = "action.baton_stun";
        public const string ThrownItemHit = "action.thrown_hit";
        public const string CaughtItem = "action.caught_item";
        public const string FireRoll = "action.fire_roll";
        public const string FireRolledOut = "action.fire_rolled_out";
        public const string LockerPushedOpen = "action.locker_pushed_open";
        public const string LockerPutStart = "action.locker_put_start";
        public const string LockerPut = "action.locker_put";
        public const string LockerShoved = "action.locker_shoved";
        public const string LockerStuck = "action.locker_stuck";
        public const string LockerCuffed = "action.locker_cuffed";
        public const string LockerForcing = "action.locker_forcing";
        public const string LockerShaking = "action.locker_shaking";
        public const string LockerBrokenOut = "action.locker_broken_out";
        public const string BatonKnock = "action.baton_knock";
        public const string BatonNoCell = "action.baton_no_cell";
        public const string BatonNoCharge = "action.baton_no_charge";
        public const string BatonCharging = "action.baton_charging";
        public const string SlippedOnFoam = "action.slipped_on_foam";
        public const string PrimeGrenade = "action.prime_grenade";
        public const string GrenadeFuseSet = "action.grenade_fuse_set";
        public const string LightAlreadyInstalled = "action.light_already_installed";
        public const string LightReplacerEmpty = "action.light_replacer_empty";
        public const string LightReplacerFull = "action.light_replacer_full";
        public const string LightReplacerNothing = "action.light_replacer_nothing";
        public const string LightReplacerStatus = "action.light_replacer_status";
        public const string CartAlreadyHas = "action.cart_already_has";
        public const string VehicleNoKey = "action.vehicle_no_key";
        public const string VehicleHasKey = "action.vehicle_has_key";
        public const string VehicleNoRoom = "action.vehicle_no_room";
        public const string JanicartHasBag = "action.janicart_has_bag";
        public const string JanicartHasUpgrade = "action.janicart_has_upgrade";
        public const string JanicartCleansFace = "action.janicart_cleans_face";
        public const string SprayNotEnough = "action.spray_not_enough";

        public const string EatBite = "action.eat_bite";
        public const string EatLastBite = "action.eat_last_bite";
        public const string TooFull = "action.too_full";
        public const string FeedTrying = "action.feed_trying";
        public const string FeedBite = "action.feed_bite";
        public const string FeedLastBite = "action.feed_last_bite";
        public const string FeedTooFull = "action.feed_too_full";
        public const string HungerSlight = "action.hunger_slight";
        public const string HungerModerate = "action.hunger_moderate";
        public const string HungerVery = "action.hunger_very";
        public const string HungerGone = "action.hunger_gone";
        public const string HungerFull = "action.hunger_full";

        private static readonly Dictionary<string, string> English = new()
        {
            { EatBite, "{0} takes a bite of the {2}." },
            { EatLastBite, "{0} finishes eating." },
            { TooFull, "You're too full to eat." },
            { FeedTrying, "{0} is trying to feed {1} the {2}." },
            { FeedBite, "{0} feeds {1} a bite of the {2}." },
            { FeedLastBite, "{0} feeds {1} the last bite." },
            { FeedTooFull, "They're too full to eat." },
            { HungerSlight, "You feel a little hungry." },
            { HungerModerate, "You are hungry. Your legs feel heavy." },
            { HungerVery, "You are starving. You can barely keep up." },
            { HungerGone, "You no longer feel hungry." },
            { HungerFull, "You are full." },
            { ExamineCue, "{0} looks you over." },
            { TakeBlind, "{0} is reaching into your pockets!" },
            { TakeOpen, "{0} is trying to take your {2}!" },
            { PutOn, "{0} is trying to put the {2} on you!" },
            { LightSwitch, "{0} flicks the light switch." },
            { PlantCharge, "{0} plants something on the {1}." },
            { NukeLoadDisk, "{0} slides a disk into the {1}." },
            { NukeArm, "{0} starts arming the {1}!" },
            { NukeOpenPanel, "{0} starts unscrewing the {1}'s wiring panel." },
            { NukeCutWires, "{0} starts cutting the {1}'s wires." },
            { BoltDown, "{0} starts bolting the {1} down." },
            { Unbolt, "{0} starts unbolting the {1}." },
            { LiftMachine, "{0} picks up the {1}." },
            { PutMachineDown, "{0} puts the {1} down." },
            { PryAirlockOpen, "{0} pries the {1} open." },
            { PryAirlockShut, "{0} forces the {1} shut." },
            { Knock, "{0} knocks on the {1}." },
            { PullFireAlarm, "{0} pulls the fire alarm!" },
            { ResetFireAlarm, "{0} resets the fire alarm." },
            { ShockedBy, "{0} was shocked by the {1}!" },
            { DrowsyFelt, "You feel drowsy." },
            { Tripping.ComesOnLine, "The colours seem brighter than they were." },

            // Hallucinations (chemistry.md §8b), in /tg/'s words: HallucinationRules.Lines picks among them.
            { "action.false_prick", "You feel a tiny prick!" },
            { "action.false_ducts", "You hear something squeezing through the ducts..." },
            { "action.false_itch_arm", "Your arm itches." },
            { "action.false_itch_back", "Your back itches." },
            { "action.false_cold", "You feel cold." },
            { "action.false_wet", "You feel wet." },
            { "action.false_faint", "You feel faint." },
            { ShockFelt, "You feel a powerful shock coursing through your body!" },
            { SlippedOn, "{0} slips on the {1}!" },
            { SlippedOnFloor, "{0} slips on the wet floor!" },
            { SlippedOnFoam, "{0} slips on the foam!" },
            { PrimeGrenade, "{0} primes the {2}!" },
            { GrenadeFuseSet, "You set the fuse to {0} seconds." },
            { LightAlreadyInstalled, "There is already a working light there." },
            { LightReplacerEmpty, "Your light replacer is empty." },
            { CartAlreadyHas, "There is no room for another {2} on the cart." },
            { VehicleNoKey, "The {2} has no key inserted!" },
            { VehicleHasKey, "There is already a key in the {2}." },
            { VehicleNoRoom, "There is no room to ride the {2} here." },
            { JanicartHasBag, "There is already a trash bag hooked on the {2}." },
            { JanicartHasUpgrade, "The {2} already has an upgrade. Take it out with a screwdriver first." },
            { JanicartCleansFace, "The {2} cleans your face!" },
            { SprayNotEnough, "There isn't enough left in the bottle." },
            { LightReplacerFull, "Your light replacer is already full." },
            { LightReplacerNothing, "Your light replacer can use nothing in that." },
            { LightReplacerStatus, "Your light replacer holds {0}." },
            { MopIsDry, "Your mop is dry." },
            { IsEmpty, "The {2} is empty." },
            { SmokingLines.Lit, "{0} lights the {2}." },
            { SmokingLines.LitFor, "{0} lights the {2} for {1}." },
            { SmokingLines.NoAir, "There isn't enough air here to light the {2}." },
            { SmokingLines.PutOut, "{0} drops their smoke and treads on it." },
            { SmokingLines.BurntOut, "The {2} has burnt out." },
            { SmokingLines.BigCloud, "{0} blows out a big cloud of smoke." },
            { SmokingLines.InFace, "{0} blows a cloud of smoke right in {1}'s face!" },
            { SmokingLines.Coughs, "{0} coughs." },
            { SmokingLines.PackEmpty, "The {2} is empty." },
            { SmokingLines.Coupon, "Ooh, free coupon!" },
            { SmokingLines.Dipped, "You dip your smoke in the {2}. It soaks up {3}." },
            { SmokingLines.DippedInPuddle, "You dip your smoke in the puddle. It soaks up {3}." },
            { SmokingLines.GoesOff, "{0} lights a smoke, and it blows up!" },
            { Addiction.CravesSmoke1, "You feel like having a smoke." },
            { Addiction.CravesSmoke2, "You're getting jittery. You could really use a smoke." },
            { Addiction.CravesSmoke3, "You can't take it! You need a smoke!" },
            { Addiction.CravesDrink1, "You could do with a drink." },
            { Addiction.CravesDrink2, "Your hands are shaking. You need a drink." },
            { Addiction.CravesDrink3, "You can't stop shaking! You need a drink!" },
            { Addiction.CravesOpioid1, "You ache all over." },
            { Addiction.CravesOpioid2, "You ache, and you can't get warm." },
            { Addiction.CravesOpioid3, "Everything hurts, and your stomach turns." },
            { Addiction.OverSmoke, "You no longer feel you need a smoke." },
            { Addiction.OverDrink, "You no longer feel you need a drink." },
            { Addiction.OverOpioid, "The aches are gone." },
            { PourLines.PouredInto, "You pour {3} into the {2}." },
            { PourLines.FilledFrom, "You take {3} from the {2}." },
            { PourLines.Drank, "You drink {3} from the {2}." },
            { PourLines.Opened, "You open the {2}." },
            { PourLines.AmountSet, "Pouring {3}" },
            { PourLines.IsFull, "The {2} is full." },
            { PourLines.IsSealed, "The {2} is sealed." },
            { PourLines.IsFrozen, "It's frozen solid." },
            { PourLines.StomachFull, "You can't drink any more." },
            { GiveDrinkInteraction.Trying, "{0} is trying to give {1} a drink from the {2}." },
            { GiveDrinkInteraction.Given, "{0} gives {1} a drink from the {2}." },
            { GiveDrinkInteraction.NoRoom, "They can't drink any more." },
            { MedipenLines.IntoYourself, "{0} injects themselves with the {2}." },
            { MedipenLines.IntoOther, "{0} injects {1} with the {2}." },
            { PillLines.Trying, "{0} is trying to give you a pill." },
            { PillLines.Swallowed, "You swallow the pill." },
            { PillLines.Given, "{0} gives {1} a pill." },
            { PillLines.StomachFull, "There's no room for it in the stomach." },
            { PillLines.Dissolved, "The pill dissolves in the {2}." },
            { PillLines.NoRoom, "The {2} has no room for it." },
            { QuickEquipLines.Nothing, "You aren't holding anything to put on." },
            { QuickEquipLines.Nowhere, "There's nowhere to put the {2}." },
            { QuickEquipLines.NoRoom, "The {2} has no room for it." },
            { QuickEquipLines.WontTake, "The {2} won't take that." },
            { QuickEquipLines.WontGo, "The {2} won't go there." },
            { QuickEquipLines.HandTaken, "Your hand isn't free." },
            { QuickEquipLines.NoBelt, "You have no belt to take anything from." },
            { QuickEquipLines.NoBag, "You have no bag to take anything from." },
            { ThrowsUp, "{0} throws up!" },
            { Pees, "{0} pees on the floor." },
            { Poops, "{0} poops on the floor." },
            { PeesInto, "{0} pees in the {2}." },
            { PoopsInto, "{0} poops in the {2}." },
            { NoNeedToGo, "You don't need to go." },
            { CrushedBy, "The {1} closes on {0}, crushing them!" },
            { CrushFelt, "The door closes on you and crushes you!" },
            { OtherHandBusy, "Your other hand needs to be free." },
            { StackDifferent, "The {2} doesn't stack with the {0} in your hand." },
            { StackTooMany, "That's too many: one stack holds {0}." },
            { PointAtPerson, "{0} is pointing at {1}." },
            { PointAtThing, "{0} is pointing at the {1}." },
            { PointAtNothing, "{0} is pointing over there." },
            { PointAtSelf, "{0} is pointing at themselves." },
            { Hug, "{0} gives {1} a hug." },
            { OfferLines.Offers, "{0} offers {1} the {2}." },
            { OfferLines.Takes, "{0} takes the {2} from {1}." },
            { PatHead, "{0} gives {1} a pat on the head." },
            { Shake, "{0} tries to get {1} back up." },
            { HelpedUp, "{0} helps {1} up." },
            { Pet, "{0} pets the {1}." },
            { PetNamed, "{0} pets {1}." },
            { HitCreature, "{0} hits the {1}." },
            { HitCreatureNamed, "{0} hits {1}." },
            { KickCreature, "{0} kicks the {1}." },
            { KickCreatureNamed, "{0} kicks {1}." },
            { BotLocked, "The {2}'s controls are locked." },
            { HatchLocked, "The maintenance panel is locked!" },
            { HatchOpen, "The maintenance panel must be closed!" },
            { MuleKnocks, "The {1} knocks over {0}!" },
            { MuleKnocksFelt, "The {2} knocks you over!" },
            { MuleDrivesOver, "The {1} drives over {0}!" },
            { MuleDrivesOverFelt, "The {2} drives over you!" },
            { MuleSlows, "The {1} slows down to avoid crushing {0}." },
            { MuleBlowsApart, "The {0} blows apart!" },
            { DisposalInsert, "{0} puts the {2} into the {1}." },
            { DisposalEmptyBag, "{0} empties the {2} into the {1}." },
            { DisposalHandleDown, "{0} pulls the {1}'s handle." },
            { DisposalHandleUp, "{0} lifts the {1}'s handle." },
            { DisposalPumpOn, "{0} switches the {1}'s pump on." },
            { DisposalPumpOff, "{0} switches the {1}'s pump off." },
            { DisposalEject, "{0} ejects what is in the {1}." },
            { DisposalOutletAdjusted, "You adjust the ejection force on the {1}." },
            // The multitool tying a stacking console to its machine, and laying belts (disposal.md "The trash room").
            { MachineLinkSaved, "You save the {1}'s link in the multitool." },
            { MachineLinkSet, "You link the {1} to the saved console." },
            { MachineLinkEmpty, "Use the multitool on a stacking console first." },
            { ConveyorUnderSelf, "You can't place a conveyor belt under yourself!" },
            { ConveyorOnBelt, "You can't place a conveyor belt on top of another conveyor belt." },
            { ConveyorNoBelts, "The lever did not detect any unlinked conveyor belts in range." },
            { ConveyorNoFloor, "There's no clear floor ahead for a conveyor belt." },
            { ConveyorWire, "You set the belt's wire mode {0}." },
            { DisposalWrapped, "{0} wraps a {1}." },
            { DisposalUnwrapped, "{0} unwraps a parcel." },
            { DisposalWrapBolted, "Unbolt it from the floor first." },
            { DisposalWrapPaper, "Not enough paper: it takes three sheets." },
            { DisposalWrapFastened, "Unfasten it from the port first." },
            { DisposalNoteAttached, "{0} attaches a note to the parcel." },
            { DisposalNoteThere, "This package already has a note attached." },
            { MailNotYours, "You can't open somebody else's mail! That's illegal!" },
            { CashNoAccount, "There is no bank account behind that card." },
            { CashNoCard, "There is no ID card in it to pay the money to." },
            { MarketNoPower, "It has no power!" },
            { MarketAlloy, "Alloy sheets are not allowed on the market." },
            { MarketWorthless, "The materials in that stack are worthless." },
            { MarketBlock, "You have created a stock block worth {0} credits! Sell it before it becomes liquid!" },
            { StockTurning, "The {1} is starting to become liquid!" },
            { StockLiquid, "The {1} becomes liquid!" },
            { DisposalTaggerHung, "{0} snaps a destination tagger onto the disposal unit." },
            { DisposalTaggerTaken, "{0} unhooks the destination tagger from the disposal unit." },
            { DisposalTaggerThere, "It already has a tagger." },
            { DisposalClimbStart, "{0} starts climbing into the {1}." },
            { DisposalClimbed, "{0} climbs into the {1}." },
            { DisposalClimbedOut, "{0} climbs out of the {1}." },
            { ClimbStart, "{0} starts climbing onto the {1}." },
            { Climbed, "{0} climbs onto the {1}." },
            { ClimbKnockedOff, "{0} knocks {1} off the {2}!" },
            { ClimbNoRoom, "There's no room to stand up there." },
            { ShattersUnder, "The {1} shatters under {0}!" },
            { DisposalStopped, "Your movement has slowed to a stop. If you tried, you could probably struggle free." },
            { DisposalStruggle, "You push against the thin pipe walls..." },
            { DisposalSlid, "You slide past and are unable to keep your grip!" },
            { DisposalNoRoom, "There's not enough room for that here." },
            { DisposalDispenserSet, "The pipe dispenser is set to {0}." },
            { StasisLieDown, "{0} lies down on the {1}." },
            { StasisPutStart, "{0} starts putting {1} on the {2}." },
            { StasisPut, "{0} puts {1} on the {2}." },
            { StasisTookOff, "{0} helps {1} off the {2}." },
            { DisposalPutStart, "{0} starts putting {1} into the {2}!" },
            { DisposalPut, "{0} puts {1} into the {2}!" },
            { DisposalShoved, "{0} shoves {1} into the {2}!" },
            { DisposalWontFit, "The {2} won't fit." },
            { DisposalFrontOnly, "The chute only takes things from the front." },
            { DisposalPanelShut, "Unscrew its panel first." },
            { DisposalBusy, "It won't open while it pumps, holds pressure or flushes." },
            { DisposalNotWelded, "It isn't welded in place yet." },
            { AssemblyBoltFrameFirst, "Bolt the frame down with a wrench before that board goes in." },
            { AssemblyTooManyBots, "The station can't run any more bots." },
            { WelderOff, "The welder has to be on for that." },
            { FloorNeedsWrench, "Rods hold this floor down. A wrench would undo them." },
            { WelderNoFuel, "The {2} is out of fuel." },
            { WelderRefuelled, "You refill the {2}." },
            { WelderRefuelledLit, "{0} catastrophically fails at refilling the {2}!" },
            { AssemblyPartsReplaced, "The RPED swaps in {0} better parts." },
            { AssemblyPartsInstalled, "The RPED installs {0} parts." },
            { AssemblyPartsListed, "It contains {0}. Open its panel to swap parts." },
            { AssemblyAlsoNeeds, "You also need {0} to hand." },
            { AssemblyNoBetterParts, "The RPED holds nothing better for it." },
            { AssemblyNoPartsToInstall, "The RPED holds none of the parts it still needs." },
            { DisposalStuck, "You can't let go of the {2}." },
            { DisposalFilterAdded, "Added \"{0}\" filter." },
            { DisposalFilterRemoved, "Removed \"{0}\" filter." },
            { DisposalAttached, "You attach the {0} to the underfloor." },
            { DisposalDetached, "You detach the {0} from the underfloor." },
            { DisposalAttachFirst, "You need to attach it to the plating first!" },
            { DisposalRemovePlating, "You can only attach the {0} if the floor plating is removed!" },
            { PipeUnsafe, "You feel air rushing past the fitting, and the pipe hisses loudly." },
            { PipeUnwrench, "{0} starts unwrenching the {1}." },
            { PipeThrown, "The escaping gas throws you off your feet!" },
            { PipeBurst, "The pipe bursts open in your hands!" },
            { PipeWrenchDown, "{0} starts wrenching the {1} down." },
            { CableCut, "{0} starts cutting the {1}." },
            { CableRead, "{0}" },
            { PipeNoPlating, "There's no plating here to fasten the pipe to." },
            { PipeInWall, "A pipe can't go in a wall or under a door." },
            { PipeFloorInTheWay, "Pry the floor tile up first." },
            { PipeLayerTaken, "There's already something on that line here." },
            { DisposalNoPlating, "There is no plating to attach the {0} to." },
            { DisposalNotOnWalls, "You can't build machines on walls, only disposal pipes!" },
            { DisposalPipeThere, "There is already a disposal pipe at that location!" },
            { DisposalNeedsTrunk, "The {0} requires a trunk underneath it in order to work!" },
            { DisposalMachineThere, "There is already a machine there!" },
            { DisposalMachineAbove, "You need to deconstruct disposal machinery above this pipe!" },
            { DisposalWelded, "The piece has been welded in place." },
            { DisposalPanelOpened, "{0} removes the screws around the {1}'s power connection." },
            { DisposalPanelClosed, "{0} attaches the screws around the {1}'s power connection." },
            { DisposalLanded, "The {2} lands in the disposal unit." },
            { DisposalBounced, "The {2} bounces off of the disposal unit's rim!" },
            { DisposalTagShown, "*{0}*" },
            { TrashBagGathered, "You pick it up into the {2}." },
            { DeviceInserted, "You put the {2} in." },
            { DeviceSwapped, "You swap in the {2}." },
            { DeviceTakenOut, "You take the {2} out." },
            { DeviceCellRemoved, "You unscrew the {2}, and it drops out." },
            { DeviceNoFit, "The {2} doesn't fit in it." },
            { DeviceCellFull, "There's already a power cell in it." },
            { DeviceCellTooBig, "The {2} is too big for it." },
            { DeviceAccessDenied, "The {2} says: access denied." },
            { TrashBagNoRoom, "There's no room in the {2}." },
            { TrashBagTooBig, "It's too big for the {2}." },
            { TrashBagCantHold, "The {2} can't hold that." },
            { TrashBagNothing, "There's nothing there to pick up." },
            { TrashBagModeAll, "The {2} will now pick up everything." },
            { TrashBagModeSame, "The {2} will now only pick up a single type." },
            { TrashBagModeOne, "The {2} will now pick up one at a time." },
            { PosterRip, "{0} rips down a poster in a single, decisive motion!" },
            { PosterNotInLine, "Stand in line with the wall." },
            { PosterNotAWall, "A poster needs a finished wall." },
            { PosterNoRoom, "There's no room for a poster there." },
            // The stun baton (combat.md §5, /tg/ baton.dm): the stun as onlookers see it, and why it wouldn't switch on.
            { BatonStun, "{0} stuns {1} with the {2}!" },
            { BatonKnock, "{0} knocks {1} down with the {2}!" },
            { BatonNoCell, "The {2} has no power cell." },
            { BatonNoCharge, "The {2} is out of charge." },
            { BatonCharging, "The {2} is still charging." },
            // Handcuffs (main-hud.md §7, /tg/ handcuffs.dm and carbon.dm).
            { CuffInteraction.Trying, "{0} is trying to put handcuffs on {1}!" },
            { CuffInteraction.Done, "{0} handcuffs {1}." },
            { UncuffInteraction.Trying, "{0} is trying to take the handcuffs off {1}!" },
            { UncuffInteraction.Done, "{0} takes the handcuffs off {1}." },
            { StruggleInteraction.Trying, "{0} attempts to remove the handcuffs!" },
            { StruggleInteraction.Done, "{0} manages to remove the handcuffs!" },
            // Hydroponics (botany.md §3).
            { BotanyLines.Planted, "{0} plants seeds in the {1}." },
            { BotanyLines.Harvested, "{0} harvests from the {1}." },
            { BotanyLines.HarvestedNothing, "You fail to harvest anything useful." },
            { BotanyLines.ClearedDead, "{0} removes the dead plant from the {1}." },
            { BotanyLines.Weeded, "{0} uproots the weeds in the {1}." },
            { BotanyLines.DugOut, "{0} digs out the {1}'s plant." },
            { BotanyLines.Composted, "{0} composts produce in the {1}." },
            { BotanyLines.TrayFull, "There's no room for that in the {2}." },
            { BotanyLines.GraftCut, "{0} cuts a graft from the plant in the {1}." },
            { BotanyLines.GraftJoined, "{0} grafts a cutting onto the plant in the {1}." },
            { BotanyLines.GeneCut, "{0} trims a gene from the plant in the {1}." },
            { BotanyLines.SeedsMade, "{0} feeds produce into the {1}, which keeps its seeds." },
            { BotanyLines.SeedsStored, "{0} puts seeds in the {1}." },
            { BotanyLines.BagEmptied, "{0} empties a bag into the {1}." },
            { BotanyLines.BagNothing, "There's nothing in the bag for the {2}." },
            { BotanyLines.HopperFull, "The {2} is full." },
            { BotanyLines.Loaded, "{0} puts produce in the {1}." },
            // The hold (main-hud.md §7, /tg/ living_defense.dm and living.dm).
            { GrabLines.Held, "{0} grabs hold of {1}!" },
            { GrabLines.Tightening, "{0} starts to tighten their grip on {1}!" },
            { GrabLines.Choked, "{0} is strangling {1}!" },
            { GrabLines.Eased, "{0} lets {1} breathe." },
            { GrabLines.Thrown, "{0} throws {1}!" },
            { GrabLines.Crashed, "{0} crashes into {1}!" },
            { GrabLines.Slammed, "{0} slams {1} onto a table!" },
            { GrabLines.Loosened, "{0} loses their hold on {1}!" },
            { GrabLines.Struggling, "{0} struggles against {1}'s grip!" },
            { GrabLines.BrokeFree, "{0} breaks free of {1}'s grip!" },
            // A thrown item landing on someone (combat.md §3, /tg/ living_defense.dm hitby).
            { ThrownItemHit, "{0} is hit by the {2}!" },
            { CaughtItem, "{0} catches the {2}!" },
            // People in lockers (inventory-storage.md §8, /tg/ closets.dm).
            { LockerPushedOpen, "{0} opens the {1} from inside." },
            { LockerPutStart, "{0} starts putting {1} into the {2}!" },
            { LockerPut, "{0} puts {1} into the {2}!" },
            { LockerShoved, "{0} shoves {1} into the {2}!" },
            { LockerStuck, "The door won't budge! Resist to force it." },
            { LockerCuffed, "You can't open the door with your hands cuffed." },
            { LockerForcing, "You lean on the {1}'s door and start forcing it open..." },
            { LockerShaking, "The {0} begins to shake violently!" },
            { LockerBrokenOut, "{0} breaks out of the {1}!" },
            // Stop, drop and roll (combat.md §3, /tg/ stop_drop_roll.dm).
            { FireRoll, "{0} rolls on the floor, trying to put themselves out!" },
            { FireRolledOut, "{0} puts themselves out!" },
        };

        /// <summary>A creature petted (npcs.md §8, /tg/ <c>pet_bonus</c>): Ian by name, a corgi with "the".</summary>
        public static string PetKey(bool properName) => properName ? PetNamed : Pet;

        /// <summary>
        /// An unarmed hit on a creature: a pet is kicked (/tg/ <c>_dog.dm</c> <c>response_harm_continuous</c>), anything else
        /// hit.
        /// </summary>
        public static string UnarmedCreatureKey(bool kicked, bool properName) =>
            kicked ? (properName ? KickCreatureNamed : KickCreature) : (properName ? HitCreatureNamed : HitCreature);

        /// <summary>
        /// The line for a point (the owner, 2026-12-05: "a chat bubble with X is pointing at Y"): a character is named bare,
        /// a thing with "the", the pointer's own body as "themselves", and a spot with nothing to name says "over there".
        /// </summary>
        public static string PointKey(bool hasTarget, bool targetIsPerson, bool targetIsActor = false) =>
            !hasTarget ? PointAtNothing : targetIsActor ? PointAtSelf : targetIsPerson ? PointAtPerson : PointAtThing;

        /// <summary>
        /// Gesture lines (the point; the rest are plain action lines): body language, which the action feed leads with the
        /// gesture's own icon.
        /// </summary>
        public static bool IsGesture(string key) => key is PointAtPerson or PointAtThing or PointAtNothing or PointAtSelf;

        /// <summary>Lines where a target that is the viewer reads "you" instead of their name.</summary>
        public static bool NamesViewerAsYou(string key) =>
            key is PointAtPerson or Hug or PatHead or Shake or HelpedUp
                or FeedTrying or FeedBite or FeedLastBite or GiveDrinkInteraction.Trying or GiveDrinkInteraction.Given
                or CuffInteraction.Trying or CuffInteraction.Done or UncuffInteraction.Trying or UncuffInteraction.Done
                or GrabLines.Held or GrabLines.Tightening or GrabLines.Choked or GrabLines.Eased or GrabLines.Loosened
                or LockerPutStart or LockerPut or LockerShoved
                or GrabLines.Thrown or GrabLines.Crashed or GrabLines.Slammed
                or OfferLines.Offers or OfferLines.Takes;

        /// <summary>
        /// Lines the one they are about should not miss (action-messages.md §5): someone doing something hostile to them, or
        /// an injury with nobody behind it, which is sent to them alone.
        /// </summary>
        public static bool IsHostile(string key) =>
            key is TakeBlind or TakeOpen or PutOn or BatonStun or BatonKnock or ShockFelt or CrushFelt or MuleKnocksFelt or MuleDrivesOverFelt or CuffInteraction.Trying or CuffInteraction.Done
                or LockerPutStart or LockerPut or LockerShoved
                or GrabLines.Held or GrabLines.Tightening or GrabLines.Choked or GrabLines.Thrown or GrabLines.Crashed or GrabLines.Slammed;

        /// <summary>
        /// Lines an interaction narrates to say why it didn't work: they go to the one who tried as a warning
        /// (<see cref="ActionMessageSubSystem.Warn"/>), so their templates may only name the item ({2}).
        /// </summary>
        public static bool IsRefusal(string key) =>
            key is PourLines.IsFull or PourLines.IsEmpty or PourLines.IsSealed or PourLines.IsFrozen or PourLines.StomachFull
                or PillLines.StomachFull or PillLines.NoRoom or InjectInteraction.BloodFull or TooFull
                or FeedTooFull or GiveDrinkInteraction.NoRoom
                or SmokingLines.PackEmpty or OtherHandBusy or BotanyLines.TrayFull or BotanyLines.HopperFull;

        /// <summary>
        /// A thing's <paramref name="name"/> in a line worded for people, who go by a bare name: with "the", or "The" where it
        /// starts the line, unless the line says it already. <paramref name="place"/>: 0 for the actor's place, 1 for the target's.
        /// </summary>
        public static string WithThe(string key, int place, string name)
        {
            string text = EnglishFor(key);
            int at = text != null ? text.IndexOf($"{{{place}}}", StringComparison.Ordinal) : -1;
            if (at < 0 || string.IsNullOrEmpty(name) || text.Substring(0, at).EndsWith("the ", StringComparison.OrdinalIgnoreCase))
            {
                return name;
            }

            return (at == 0 ? "The " : "the ") + name;
        }

        public static string EnglishFor(string key) => key != null && English.TryGetValue(key, out string text) ? text : null;

        public static IEnumerable<(string Key, string English)> All
        {
            get
            {
                foreach (KeyValuePair<string, string> pair in English)
                {
                    yield return (pair.Key, pair.Value);
                }
            }
        }
    }
}
