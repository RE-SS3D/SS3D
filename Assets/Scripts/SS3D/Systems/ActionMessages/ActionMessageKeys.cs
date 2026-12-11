using System.Collections.Generic;

namespace SS3D.Systems.ActionMessages
{
    /// <summary>
    /// Action line keys in the Examine string table with their English templates. Arguments: {0} the
    /// actor's name, {1} the target's, {2} the item's, each formatted by the viewer
    /// (examine feedback Decision 10). The text never travels on the wire, only the key.
    /// </summary>
    public static class ActionMessageKeys
    {
        public const string ExamineCue = "action.examine_cue";
        public const string TakeBlind = "action.take_blind";
        public const string TakeOpen = "action.take_open";
        public const string LightSwitch = "action.light_switch";
        public const string PlantCharge = "action.plant_charge";
        public const string NukeLoadDisk = "action.nuke_load_disk";
        public const string NukeArm = "action.nuke_arm";
        public const string NukeOpenPanel = "action.nuke_open_panel";
        public const string NukeCutWires = "action.nuke_cut_wires";
        public const string BoltDown = "action.bolt_down";
        public const string Unbolt = "action.unbolt";
        public const string PryAirlockOpen = "action.pry_airlock_open";
        public const string PryAirlockShut = "action.pry_airlock_shut";
        public const string ShockedBy = "action.shocked_by";
        public const string ShockFelt = "action.shock_felt";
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
        public const string PointAtPerson = "action.point_at_person";
        public const string PointAtThing = "action.point_at_thing";
        public const string PointAtNothing = "action.point_at_nothing";
        public const string PointAtSelf = "action.point_at_self";

        private static readonly Dictionary<string, string> English = new()
        {
            { ExamineCue, "{0} looks you over." },
            { TakeBlind, "{0} is reaching into your pockets!" },
            { TakeOpen, "{0} is trying to take your {2}!" },
            { LightSwitch, "{0} flicks the light switch." },
            { PlantCharge, "{0} plants something on the {1}." },
            { NukeLoadDisk, "{0} slides a disk into the {1}." },
            { NukeArm, "{0} starts arming the {1}!" },
            { NukeOpenPanel, "{0} starts unscrewing the {1}'s wiring panel." },
            { NukeCutWires, "{0} starts cutting the {1}'s wires." },
            { BoltDown, "{0} starts bolting the {1} to the floor." },
            { Unbolt, "{0} starts unbolting the {1} from the floor." },
            { PryAirlockOpen, "{0} pries the {1} open." },
            { PryAirlockShut, "{0} forces the {1} shut." },
            { ShockedBy, "{0} was shocked by the {1}!" },
            { ShockFelt, "You feel a powerful shock coursing through your body!" },
            { SlippedOn, "{0} slips on the {1}!" },
            { SlippedOnFloor, "{0} slips on the wet floor!" },
            { MopIsDry, "Your mop is dry." },
            { IsEmpty, "The {2} is empty." },
            { ThrowsUp, "{0} throws up!" },
            { Pees, "{0} pees on the floor." },
            { Poops, "{0} poops on the floor." },
            { PeesInto, "{0} pees in the {2}." },
            { PoopsInto, "{0} poops in the {2}." },
            { NoNeedToGo, "You don't need to go." },
            { CrushedBy, "The {1} closes on {0}, crushing them!" },
            { CrushFelt, "The door closes on you and crushes you!" },
            { PointAtPerson, "{0} is pointing at {1}." },
            { PointAtThing, "{0} is pointing at the {1}." },
            { PointAtNothing, "{0} is pointing over there." },
            { PointAtSelf, "{0} is pointing at themselves." },
        };

        /// <summary>
        /// The line for a point (the owner, 2026-12-05: "a chat bubble with X is pointing at Y"): a character is named bare,
        /// a thing with "the", the pointer's own body as "themselves", and a spot with nothing to name says "over there".
        /// </summary>
        public static string PointKey(bool hasTarget, bool targetIsPerson, bool targetIsActor = false) =>
            !hasTarget ? PointAtNothing : targetIsActor ? PointAtSelf : targetIsPerson ? PointAtPerson : PointAtThing;

        /// <summary>
        /// Gesture lines (the point; the rest are plain action lines): body language told in the speech chip's own look, led
        /// by the gesture's icon, with the actor's and the target's names drawn in <see cref="ActionNameColours"/>.
        /// </summary>
        public static bool IsGesture(string key) => key is PointAtPerson or PointAtThing or PointAtNothing or PointAtSelf;

        /// <summary>Lines where a target that is the viewer reads "you" instead of their name.</summary>
        public static bool NamesViewerAsYou(string key) => key == PointAtPerson;

        /// <summary>Lines aimed at the viewer that should outrank routine ones (action-messages.md §5).</summary>
        public static bool IsHostile(string key) => key == TakeBlind || key == TakeOpen;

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
