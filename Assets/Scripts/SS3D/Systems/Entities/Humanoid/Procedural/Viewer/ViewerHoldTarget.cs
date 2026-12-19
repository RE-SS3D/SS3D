using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// What the Item holds mode edits, decided in one place: from the tester's picks (the tab, the hand, the weapon or a hand of a
    /// combat hold, what the carry hold and its hand pose move) and the facts of the scene they depend on
    /// (<see cref="ViewerHoldFacts"/>), which hold, which grip, which hand pose, and why a hand cannot be edited. The setup resolves
    /// it once a frame and whenever a pick or a fact changes, but not while the gizmo is dragged, so a drag edits one thing from
    /// start to end. These used to be a chain of properties read from the scene on every call, which could answer differently
    /// half way through a drag. It has no scene references, so every rule here is tested without one.
    /// </summary>
    internal sealed class ViewerHoldTarget
    {
        /// <summary>Why the second gun's hand cannot be edited: it is the first's, mirrored.</summary>
        internal const string TwinBlock = "THE SECOND GUN IS HELD AS THE FIRST, MIRRORED: EDIT THE HAND THAT HOLDS THE ITEM AND IT FOLLOWS, OR SET TWO GUNS TO CUSTOM FOR A POSE OF ITS OWN.";

        /// <summary>
        /// Why a grip cannot be edited while two guns are shown: the arms of a dual wield are spread apart, so the arm turns that
        /// keep a gun where its grip puts it are those of that spread, and are not those of one gun held out on its own (the hold
        /// the grip belongs to). The fingers are the same in both and can be edited.
        /// </summary>
        internal const string TwoGunsBlock = "TWO GUNS: DRAG THE GIZMO TO MOVE THE HANDS APART. SHOW ONE HAND TO EDIT ITS GRIP. THE FINGERS ARE ON THE HAND POSE TAB.";

        private ViewerHoldFacts _facts;

        // The tester's picks -------------------------------------------------------------------------------------------------

        /// <summary>What the panel edits: this item's grip in the hold shown, or that hold's hand pose.</summary>
        internal ViewerHoldTab Tab { get; set; } = ViewerHoldTab.Grip;

        /// <summary>The hand whose grip is being edited is the left.</summary>
        internal bool EditLeft { get; private set; }

        /// <summary>The weapon (not a hand's grip on it) was picked in a combat hold.</summary>
        internal bool WeaponPicked { get; private set; }

        /// <summary>What the carry hold's gizmo and numbers move.</summary>
        internal ViewerCarryTarget CarryTarget { get; set; } = ViewerCarryTarget.ItemAndHand;

        /// <summary>Whether the carry hold's Hand pose tab edits this item's own bones or the hold style's preset.</summary>
        internal ViewerPoseTarget PoseTarget { get; set; } = ViewerPoseTarget.Item;

        // What they come to ------------------------------------------------------------------------------------------------

        /// <summary>The facts this was last resolved from.</summary>
        internal ViewerHoldFacts Facts => _facts;

        /// <summary>The mode is on and has an item.</summary>
        internal bool HasItem => _facts.Active && _facts.HasEdit;

        /// <summary>The hand that throws (and holds a combat weapon) is the left.</summary>
        internal bool WeaponLeft => _facts.WeaponLeft;

        /// <summary>The arm that points is the left (only the left hand is shown), else the right.</summary>
        internal bool PointLeft => _facts.Hands == ViewerHands.Left;

        /// <summary>Which hold the tabs edit: a throw is a throw grip (above the head or below the waist), a point the point grip, a combat stance the combat grip, else the carry grip.</summary>
        internal ViewerHoldContext Context { get; private set; }

        /// <summary>The compare view the hands show: only the carry hold has a saved one to compare with.</summary>
        internal ViewerHoldCompare ActiveCompare { get; private set; }

        /// <summary>The weapon is placed from the chest or the body (the hold's anchor), so it has a place of its own and both hands reach their grips on it.</summary>
        internal bool Placed { get; private set; }

        /// <summary>What the weapon hangs from in the combat hold, or the hand when there is no combat hold yet.</summary>
        internal HeldItemAnchor CombatAnchor => _facts.HasCombatPose ? _facts.CombatAnchor : HeldItemAnchor.PrimaryHand;

        /// <summary>
        /// The other hand is part of the combat hold: it grips the item too (a two-handed hold), or guards beside it (a melee
        /// item the game does not hold as a weapon: both fists come up, the unarmed guard). Either way it has an arm and
        /// fingers of its own to edit.
        /// </summary>
        internal bool OtherHandInHold { get; private set; }

        /// <summary>The weapon can be placed from the chest or the body: guns only, and not one aimed with one hand (it hangs from that hand).</summary>
        internal bool CanPlace => _facts.IsGun && !_facts.OneHandedHold;

        /// <summary>The item is a gun (it aims, fires and can be placed from the body).</summary>
        internal bool IsGun => _facts.IsGun;

        /// <summary>The item is held in one hand when it aims (a pistol): the other hand stays out of the hold.</summary>
        internal bool OneHandedHold => _facts.OneHandedHold;

        /// <summary>The gizmo and the numbers edit the weapon's place (it is placed from the body and that was picked).</summary>
        internal bool EditsWeapon { get; private set; }

        /// <summary>The gizmo and the numbers move the weapon with the hand it hangs from (the arm turns to carry the hand along).</summary>
        internal bool MovesWeaponHand { get; private set; }

        /// <summary>A combat grip being edited is the other hand's (the one that does not hold the item), not the hand that holds it.</summary>
        internal bool EditsSecondary { get; private set; }

        /// <summary>What the combat hold's gizmo and numbers edit now.</summary>
        internal ViewerCombatTarget CombatTarget { get; private set; }

        /// <summary>The trigger hand's grip is edited on a weapon that hangs from it, and the arm can carry the hand: the hand moves on the weapon, which stays.</summary>
        internal bool HandMovesOnWeapon { get; private set; }

        /// <summary>The Grip tab moves the item and its hand together (the carry hold, on the item-and-hand target).</summary>
        internal bool MovesHand { get; private set; }

        /// <summary>The Grip tab moves the hand on the item, which stays (the carry hold, on the hand target).</summary>
        internal bool MovesHandOnItem { get; private set; }

        /// <summary>Both hands are shown and the aimed gun is held in one: the other hand holds a second gun of the same kind.</summary>
        internal bool DualWield { get; private set; }

        /// <summary>Two guns are shown and each hand has a hand pose of its own for them.</summary>
        internal bool DualCustomShown => DualWield && _facts.DualCustom;

        /// <summary>The combat gizmo moves the two guns' hands (the hand spread) in place of a grip.</summary>
        internal bool EditsSpread => DualWield && Context == ViewerHoldContext.Combat && Tab == ViewerHoldTab.Grip;

        /// <summary>The two-guns setting is on offer: a gun aimed in one hand, which is what a second gun can join.</summary>
        internal bool CanSetDual => HasItem && _facts.OneHandedAim && _facts.Mode == ViewerHoldMode.Aim && !_facts.AimedTool;

        /// <summary>
        /// The situation the hold shown is the grip and hand pose of in the held item poses asset: the carry hold's own bones
        /// while the item's pose is edited, null for the preset (the hold style's pose in the guide).
        /// </summary>
        internal HeldItemSituation? Situation { get; private set; }

        /// <summary>The hand pose edited is the preset: the hold style's, shared by every item held that way that sets none of its own.</summary>
        internal bool PoseShared => Situation == null;

        /// <summary>The hand pose edited is this item's own carry arm, wrist and fingers over the preset (absolute, not a turn).</summary>
        internal bool EditsCarryItem => Situation == HeldItemSituation.Carry;

        /// <summary>The hand pose edited is the other hand's: of a two-handed combat hold, or of the second gun while each hand has a pose of its own.</summary>
        internal bool EditsOtherHandPose => (Situation is HeldItemSituation.Aim or HeldItemSituation.AimDualWield) && EditLeft != _facts.WeaponLeft;

        /// <summary>The held style has a pose in the guide to edit (the preset), or there is an item to set bones on (an item's own carry pose needs the preset to lay over too).</summary>
        internal bool PoseEditable => Situation != null ? _facts.HasEdit && (!EditsCarryItem || _facts.HasPreset) : _facts.HasPreset;

        /// <summary>The gizmo and the numbers work on the edited hand now.</summary>
        internal bool Editing => CanEditHand(EditLeft);

        /// <summary>Why editing the edited hand is off now (the panel says so), or null when it is on.</summary>
        internal string EditBlock => HasItem ? BlockFor(EditLeft) : null;

        /// <summary>The EDIT switch's hand follows the hand shown: one hand shown in the carry hold is the one edited.</summary>
        internal bool HandLocked => _facts.Hands != ViewerHands.Both && Context == ViewerHoldContext.Carry;

        /// <summary>Takes the scene's facts and works out what they and the picks come to.</summary>
        internal void Resolve(in ViewerHoldFacts facts)
        {
            _facts = facts;
            Derive();
        }

        /// <summary>The hand the gizmo edits; the carry hold with one hand shown edits that hand. A hand, not the weapon, is edited.</summary>
        internal void PickHand(bool left)
        {
            WeaponPicked = false;
            EditLeft = Context != ViewerHoldContext.Carry ? left : (left && _facts.Hands != ViewerHands.Right) || _facts.Hands == ViewerHands.Left;
            Derive();
        }

        /// <summary>Another set of hands is shown: the left is edited when only it shows, and stays edited with both.</summary>
        internal void HandsShown(ViewerHands hands)
        {
            EditLeft = hands == ViewerHands.Left || (hands == ViewerHands.Both && EditLeft);
            Derive();
        }

        /// <summary>The hand the gizmo edits follows the hold: a throw's is the throwing hand, a point's the pointing hand, a combat grip starts on the hand that holds the item.</summary>
        internal void AlignToHold()
        {
            if (Context != ViewerHoldContext.Carry)
            {
                EditLeft = _facts.WeaponLeft;
                WeaponPicked = false;
                Derive();
            }
        }

        /// <summary>What a combat hold's gizmo edits: the weapon, or one of the two hands' grips.</summary>
        internal void PickCombat(ViewerCombatTarget target)
        {
            WeaponPicked = target == ViewerCombatTarget.Weapon;
            EditLeft = target == ViewerCombatTarget.OtherHand ? !_facts.WeaponLeft : _facts.WeaponLeft;
            Derive();
        }

        /// <summary>The weapon is picked (placing it on the chest or the body) or not (hanging it from the hand again).</summary>
        internal void PickWeapon(bool weapon)
        {
            WeaponPicked = weapon;
            Derive();
        }

        /// <summary>The hand's grip can be edited now: the arms are in the hold being edited, and the hand is one that grip is for.</summary>
        internal bool CanEditHand(bool left) => HasItem && BlockFor(left) == null;

        /// <summary>
        /// The hand shows holding the item: the HANDS switch's, except that a two-handed weapon in a combat hold has both hands
        /// whatever the switch shows (the other hand is part of the hold, and the switch only says which side holds the weapon).
        /// </summary>
        internal bool ShowsHand(bool left) => _facts.Hands == ViewerHands.Both || (_facts.Hands == ViewerHands.Left) == left || OtherHandInHold;

        /// <summary>Why the hand cannot be edited now, or null when it can.</summary>
        internal string BlockFor(bool left)
        {
            if (_facts.Mode == ViewerHoldMode.Point && Context != ViewerHoldContext.Point)
            {
                return "THE ARM IS POINTING IN A COMBAT STANCE: SWITCH TO CARRY OR THROW TO EDIT THE HOLD.";
            }

            if (Tab == ViewerHoldTab.Pose)
            {
                // Every hold has a hand pose: the carry hold's is the hold style's (every item held that way), the others are the item's own fingers.
                return Context == ViewerHoldContext.Carry ? CompareBlock(left) : HandPoseBlock(left);
            }

            switch (Context)
            {
                case ViewerHoldContext.Throw:
                case ViewerHoldContext.ThrowUnder:
                    return left == _facts.WeaponLeft ? null : $"ONLY THE THROWING HAND ({Side(_facts.WeaponLeft)}) HAS THE THROW GRIP: THE OTHER ONE POINTS.";
                case ViewerHoldContext.Point:
                    return left == PointLeft ? null : $"ONLY THE POINTING HAND ({Side(PointLeft)}) HAS THE POINT GRIP: THE OTHER ONE CARRIES.";
                case ViewerHoldContext.Combat:
                    return CombatBlock(left);
                default:
                    if ((MovesHand || MovesHandOnItem) && !(left ? _facts.CanMoveLeft : _facts.CanMoveRight))
                    {
                        return "THIS HOLD HAS NO ARM POSE IN THE GUIDE, SO THE HAND CANNOT FOLLOW: EDIT THE GRIP ON THE ITEM, OR PICK ANOTHER HOLD.";
                    }

                    return CompareBlock(left);
            }
        }

        private static string Side(bool left) => left ? "LEFT" : "RIGHT";

        private string CompareBlock(bool left)
        {
            if (_facts.Compare == ViewerHoldCompare.Saved)
            {
                return "SHOWING THE SAVED HOLD: SWITCH BACK TO PENDING TO EDIT.";
            }

            return _facts.Compare == ViewerHoldCompare.Split && left ? "SPLIT SHOWS THE SAVED HOLD ON THE LEFT HAND: EDIT THE RIGHT ONE." : null;
        }

        /// <summary>
        /// Why the hand pose of a hold other than carrying cannot be edited on a hand, or null when it can: only the hand that
        /// throws, points or holds the weapon has one (and in a combat stance the other hand of a two-handed hold).
        /// </summary>
        private string HandPoseBlock(bool left)
        {
            switch (Context)
            {
                case ViewerHoldContext.Throw:
                case ViewerHoldContext.ThrowUnder:
                    return left == _facts.WeaponLeft ? null : $"ONLY THE THROWING HAND ({Side(_facts.WeaponLeft)}) HAS A THROW HAND POSE: THE OTHER ONE POINTS.";
                case ViewerHoldContext.Point:
                    return left == PointLeft ? null : $"ONLY THE POINTING HAND ({Side(PointLeft)}) HAS A POINT HAND POSE: THE OTHER ONE CARRIES.";
                default:
                    if (left != _facts.WeaponLeft && DualWield)
                    {
                        // The second gun's hand is the first's, mirrored, unless the item gives it a pose of its own.
                        return _facts.DualCustom ? null : TwinBlock;
                    }

                    return left != _facts.WeaponLeft && !OtherHandInHold ? "THE OTHER HAND IS NOT PART OF THIS ITEM'S COMBAT HOLD: ONLY A TWO-HANDED HOLD, OR THE UNARMED GUARD, HAS A HAND POSE FOR IT." : null;
            }
        }

        private string CombatBlock(bool left)
        {
            if (!_facts.HasCombatPose)
            {
                return "WAITING FOR THE COMBAT STANCE TO TAKE THE ITEM.";
            }

            if (_facts.WeaponLeft)
            {
                return "HELD LEFT-HANDED IT IS THE RIGHT HAND'S HOLD, MIRRORED: SHOW THE RIGHT HAND TO EDIT IT.";
            }

            if (DualWield)
            {
                return TwoGunsBlock;
            }

            if (EditsWeapon)
            {
                return null;
            }

            if (left != _facts.WeaponLeft && !_facts.CombatHasSecondary)
            {
                return _facts.OffHandGuards
                    ? "THE OTHER HAND GUARDS BESIDE THE ITEM, AS THE GAME HOLDS A MELEE ITEM WITHOUT A WEAPON TRAIT: EDIT ITS ARM AND FINGERS ON THE HAND POSE TAB."
                    : "THE OTHER HAND DOES NOT HOLD THIS ITEM IN A COMBAT STANCE.";
            }

            return null;
        }

        private void Derive()
        {
            ViewerHoldFacts facts = _facts;
            Context = facts.HasEdit ? ViewerHoldModes.ContextFor(facts.Mode, facts.Carrying) : ViewerHoldContext.Carry;
            bool combat = Context == ViewerHoldContext.Combat;
            ActiveCompare = Context == ViewerHoldContext.Carry ? facts.Compare : ViewerHoldCompare.Pending;
            Placed = combat && facts.HasCombatPose && facts.CombatAnchor != HeldItemAnchor.PrimaryHand;
            OtherHandInHold = combat && !facts.OneHandedAim && (facts.CombatHasSecondary || facts.OffHandGuards);
            EditsWeapon = WeaponPicked && Placed;
            MovesWeaponHand = WeaponPicked && combat && !Placed && facts.HasCombatPose;
            EditsSecondary = !EditsWeapon && !MovesWeaponHand && EditLeft != facts.WeaponLeft;
            CombatTarget = EditsWeapon || MovesWeaponHand ? ViewerCombatTarget.Weapon : EditsSecondary ? ViewerCombatTarget.OtherHand : ViewerCombatTarget.TriggerHand;
            HandMovesOnWeapon = combat && CombatTarget == ViewerCombatTarget.TriggerHand && !Placed && facts.HasCombatPose && facts.HeldOnScreen && facts.CanCarryHandInAim;
            MovesHand = Context == ViewerHoldContext.Carry && CarryTarget == ViewerCarryTarget.ItemAndHand;
            MovesHandOnItem = Context == ViewerHoldContext.Carry && CarryTarget == ViewerCarryTarget.Hand;
            // An aimed tool is never two (DualWieldRules takes guns only): both hands shown, the other one is simply empty.
            DualWield = HasItem && facts.OneHandedAim && facts.Hands == ViewerHands.Both && facts.Mode == ViewerHoldMode.Aim && !facts.AimedTool;
            Situation = Context == ViewerHoldContext.Carry
                ? (PoseTarget == ViewerPoseTarget.Item ? HeldItemSituation.Carry : null)
                : combat && DualCustomShown ? HeldItemSituation.AimDualWield
                : ViewerHoldModes.SituationOf(Context, facts.OneHandedHold);
        }
    }

    /// <summary>
    /// The facts of the scene what the Item holds mode edits depends on (<see cref="ViewerHoldTarget"/>), read from it once
    /// (<c>ViewerHoldSetup.ReadFacts</c>): plain values, so a test can make any of them.
    /// </summary>
    internal struct ViewerHoldFacts
    {
        /// <summary>The mode is on.</summary>
        public bool Active;
        /// <summary>An item is being set up.</summary>
        public bool HasEdit;
        /// <summary>What the body is doing with the item, in the intent shown.</summary>
        public ViewerHoldMode Mode;
        /// <summary>The stance has the arms carrying the item by the hold guide (Peaceful).</summary>
        public bool Carrying;
        /// <summary>The hand that throws (and holds a combat weapon) is the left.</summary>
        public bool WeaponLeft;
        /// <summary>Which hands hold the item on screen.</summary>
        public ViewerHands Hands;
        /// <summary>Which hold is shown: pending, saved, or both side by side.</summary>
        public ViewerHoldCompare Compare;
        /// <summary>The combat stance holds the item, by an entry of the poses asset.</summary>
        public bool HasCombatPose;
        /// <summary>What that entry hangs the weapon from.</summary>
        public HeldItemAnchor CombatAnchor;
        /// <summary>That entry has the other hand on the item.</summary>
        public bool CombatHasSecondary;
        /// <summary>The gun is aimed with one hand (the GUN HANDS switch).</summary>
        public bool OneHandedAim;
        /// <summary>The combat hold shown is the item's one-handed variant.</summary>
        public bool OneHandedHold;
        /// <summary>The stance is the unarmed guard round a melee item the game holds as a plain item.</summary>
        public bool OffHandGuards;
        /// <summary>The item is a gun.</summary>
        public bool IsGun;
        /// <summary>Aimed as a gun without being one (<see cref="ViewerHeldItem.IsAimedTool"/>): the game never dual-wields it.</summary>
        public bool AimedTool;
        /// <summary>The item gives each hand its own hand pose while two guns are aimed.</summary>
        public bool DualCustom;
        /// <summary>The combat stance's copy of the item and the hand that holds it are there.</summary>
        public bool HeldOnScreen;
        /// <summary>The trigger hand's arm can be turned to carry the hand in the aim.</summary>
        public bool CanCarryHandInAim;
        /// <summary>The right arm can follow the item in the carry hold (it has the bones, and the style an arm pose).</summary>
        public bool CanMoveRight;
        /// <summary>The same for the left arm.</summary>
        public bool CanMoveLeft;
        /// <summary>The hold style has a hand pose in the guide (the preset).</summary>
        public bool HasPreset;
    }
}
