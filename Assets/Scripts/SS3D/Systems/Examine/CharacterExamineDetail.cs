using System.Collections.Generic;
using SS3D.Systems.Entities.Grabbing;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Restraints;

namespace SS3D.Systems.Examine
{
    /// <summary>
    /// Body of the held-examine panel for a character (examine.md §5, §7): the presented job, the
    /// health lines, and on yourself the identity you are presenting. Range bands apply as for objects.
    /// </summary>
    public static class CharacterExamineDetail
    {
        public const string PresentingKey = "examine.self.presenting";
        public const string PresentingFallback = "You are presenting: {0}, {1}.";
        public const string PresentingNoJobKey = "examine.self.presenting_no_job";
        public const string PresentingNoJobFallback = "You are presenting: {0}.";
        public const string PresentingNothingKey = "examine.self.presenting_nothing";
        public const string PresentingNothingFallback = "Nobody can tell who you are.";

        public const string CuffedKey = "examine.character.handcuffed";
        public const string CuffedFallback = "Is handcuffed.";
        public const string CuffedSelfKey = "examine.self.handcuffed";
        public const string CuffedSelfFallback = "You are handcuffed.";
        public const string HeldKey = "examine.character.held";
        public const string HeldFallback = "Someone has hold of them.";
        public const string HeldSelfKey = "examine.self.held";
        public const string HeldSelfFallback = "Someone has hold of you.";
        public const string ChokedKey = "examine.character.choked";
        public const string ChokedFallback = "Is being strangled!";
        public const string ChokedSelfKey = "examine.self.choked";
        public const string ChokedSelfFallback = "You are being strangled!";

        /// <summary>English seed for the Examine table.</summary>
        public static readonly (string Key, string English)[] TableEntries =
        {
            (PresentingKey, PresentingFallback),
            (PresentingNoJobKey, PresentingNoJobFallback),
            (PresentingNothingKey, PresentingNothingFallback),
            (CuffedKey, CuffedFallback),
            (CuffedSelfKey, CuffedSelfFallback),
            (HeldKey, HeldFallback),
            (HeldSelfKey, HeldSelfFallback),
            (ChokedKey, ChokedFallback),
            (ChokedSelfKey, ChokedSelfFallback),
        };

        public static string Build(ExamineContent content, HumanInventory inventory, bool isSelf, bool withinCloseRange) =>
            ExamineDetailText.Build(content, withinCloseRange, Lines(inventory, isSelf));

        /// <summary>The lines alone, without the target's own description: what anyone, or a camera, can tell by looking.</summary>
        public static List<ExamineSection> Lines(HumanInventory inventory, bool isSelf)
        {
            List<ExamineSection> sections = new();
            bool presenting = PresentedIdentity.TryResolve(inventory, out PresentedIdentity identity);
            if (!isSelf && presenting && !string.IsNullOrWhiteSpace(identity.Job))
            {
                sections.Add(new ExamineSection(identity.TaggedJob));
            }

            CharacterExamineHealthBuilder.AppendSections(ResolveHealthController(inventory), isSelf, sections);
            if (BodyRestraint.Holds(inventory))
            {
                sections.Add(new ExamineSection(isSelf
                    ? ExamineText.Get(CuffedSelfKey, CuffedSelfFallback)
                    : ExamineText.Get(CuffedKey, CuffedFallback)));
            }

            if (BodyGrab.StageOn(inventory) == GrabStage.Choke)
            {
                sections.Add(new ExamineSection(isSelf
                    ? ExamineText.Get(ChokedSelfKey, ChokedSelfFallback)
                    : ExamineText.Get(ChokedKey, ChokedFallback)));
            }
            else if (BodyGrab.IsHeld(inventory))
            {
                sections.Add(new ExamineSection(isSelf
                    ? ExamineText.Get(HeldSelfKey, HeldSelfFallback)
                    : ExamineText.Get(HeldKey, HeldFallback)));
            }

            if (isSelf)
            {
                sections.Add(new ExamineSection(PresentingLine(PresentedIdentity.NameFor(PresentedIdentity.FaceName(inventory), identity.Name), identity)));
            }

            return sections;
        }

        /// <summary>"You are presenting: [Name], [Job]" — what others read on you (examine.md §7).</summary>
        /// <param name="name">Who their face and ID say they are; null for nobody.</param>
        /// <param name="identity">The ID they present, for its job.</param>
        public static string PresentingLine(string name, PresentedIdentity identity)
        {
            if (name == null)
            {
                return ExamineText.Get(PresentingNothingKey, PresentingNothingFallback);
            }

            if (string.IsNullOrWhiteSpace(identity.Job))
            {
                return ExamineText.Get(PresentingNoJobKey, PresentingNoJobFallback, name);
            }

            return ExamineText.Get(PresentingKey, PresentingFallback, name, identity.TaggedJob);
        }

        private static HumanHealthController ResolveHealthController(HumanInventory inventory)
        {
            if (inventory == null)
            {
                return null;
            }

            if (inventory.TryGetComponent(out HumanHealthController health))
            {
                return health;
            }

            health = inventory.GetComponentInParent<HumanHealthController>();
            return health != null ? health : inventory.GetComponentInChildren<HumanHealthController>();
        }
    }
}
