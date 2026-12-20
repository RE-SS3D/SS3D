using System.Collections.Generic;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The combat hold's numbers (the item's <see cref="HeldItemPose"/>): where the hands grip it in a combat stance, and
    /// where the item itself is placed (hung from the primary hand, or in the chest's or the body's frame). How the fingers
    /// close is the hand pose's (<see cref="ViewerHoldEdit.HandPoseOf"/>), not part of this.
    /// </summary>
    public readonly struct CombatGrips
    {
        public CombatGrips(HandGrip primary, HandGrip secondary, bool hasSecondary, bool captured = true,
            HeldItemAnchor anchor = HeldItemAnchor.PrimaryHand, HandGrip placement = default)
        {
            Primary = primary;
            Secondary = secondary;
            HasSecondary = hasSecondary;
            Captured = captured;
            Anchor = anchor;
            Placement = placement;
        }

        /// <summary>The hand that holds the item: its bone in the item's frame, metres.</summary>
        public HandGrip Primary { get; }

        /// <summary>The other hand's bone in the item's frame, when it holds the item too.</summary>
        public HandGrip Secondary { get; }

        public bool HasSecondary { get; }

        /// <summary>The grips are the twin's capture or an edit's, not the game's attachment the entry starts from (which the viewer captures over).</summary>
        public bool Captured { get; }

        /// <summary>What the item hangs from: the primary hand, or (placed from the body) the chest or the root, with both hands reaching their grips on it.</summary>
        public HeldItemAnchor Anchor { get; }

        /// <summary>The item's pose in the chest's or the root's frame, metres: only used while the item is placed from the body.</summary>
        public HandGrip Placement { get; }

        public static CombatGrips Of(HeldItemPose pose) =>
            new(pose.Primary, pose.Secondary, pose.HasSecondary, pose.CapturedFromAnimation, pose.Anchor, pose.ItemPlacement);

        /// <summary>The grips and the placement into the item's entry (what undo, revert and paste put back).</summary>
        public void WriteTo(HeldItemPose pose)
        {
            pose.Primary = Primary;
            pose.Secondary = Secondary;
            pose.HasSecondary = HasSecondary;
            pose.CapturedFromAnimation = Captured;
            pose.Anchor = Anchor;
            pose.ItemPlacement = Placement;
        }

        /// <summary>The same hold; the placement only counts while the item is placed from the body (it is unused while the item hangs from the hand).</summary>
        public bool Same(CombatGrips other) =>
            Captured == other.Captured && HasSecondary == other.HasSecondary && Anchor == other.Anchor
            && SameGrip(Primary, other.Primary) && (!HasSecondary || SameGrip(Secondary, other.Secondary))
            && (Anchor == HeldItemAnchor.PrimaryHand || SameGrip(Placement, other.Placement));

        internal static bool SameGrip(HandGrip a, HandGrip b) =>
            new ItemGrip(a.Position, a.RotationQuaternion).Same(new ItemGrip(b.Position, b.RotationQuaternion));
    }

    /// <summary>Everything one item's edit can change, copied: what undo and redo put back.</summary>
    public readonly struct ViewerHoldState
    {
        public ViewerHoldState(ItemGrip right, ItemGrip ownLeft, bool leftOwn, HoldStyle style, ItemGrip throwGrip, bool hasThrow,
            CombatGrips? combat, ItemGrip pointGrip = default, bool hasPoint = false, ItemGrip throwUnderGrip = default, bool hasThrowUnder = false,
            HoldGuide.Pose[] handPoses = null, bool combatHip = false, bool dualCustom = false, Vector3 dualOffset = default,
            HeldItemPose[] entries = null, int entriesVersion = 0)
        {
            Entries = entries;
            EntriesVersion = entriesVersion;
            DualCustom = dualCustom;
            DualOffset = dualOffset;
            CombatHip = combatHip;
            ThrowUnder = throwUnderGrip;
            HasThrowUnder = hasThrowUnder;
            HandPoses = handPoses ?? new HoldGuide.Pose[ViewerHoldEdit.HandPoseSlots];
            Point = pointGrip;
            HasPoint = hasPoint;
            Right = right;
            OwnLeft = ownLeft;
            LeftOwn = leftOwn;
            Style = style;
            Throw = throwGrip;
            HasThrow = hasThrow;
            Combat = combat;
        }

        public ItemGrip Right { get; }

        public ItemGrip OwnLeft { get; }

        public bool LeftOwn { get; }

        public HoldStyle Style { get; }

        public ItemGrip Throw { get; }

        public bool HasThrow { get; }

        public CombatGrips? Combat { get; }

        /// <summary><see cref="Combat"/> is the grips of the gun aimed with one hand, not those of the two-handed aim.</summary>
        public bool CombatHip { get; }

        public ItemGrip Point { get; }

        public bool HasPoint { get; }

        /// <summary>The grip while thrown from below the waist, when the item has one of its own.</summary>
        public ItemGrip ThrowUnder { get; }

        public bool HasThrowUnder { get; }

        /// <summary>The item's hand poses (copies), one slot per situation and hand (<see cref="ViewerHoldEdit.HandPoseSlot"/>); null where it has none.</summary>
        public HoldGuide.Pose[] HandPoses { get; }

        /// <summary>Each hand has a hand pose of its own while two guns are aimed (<see cref="HeldItemDualWield.Custom"/>).</summary>
        public bool DualCustom { get; }

        /// <summary>Where the hands sit while two guns are aimed, over the body's own settings (<see cref="HeldItemDualWield.Offset"/>).</summary>
        public Vector3 DualOffset { get; }

        /// <summary>The item's whole combat grips, both aims' (<see cref="ViewerPoseStore.Entries"/>).</summary>
        public HeldItemPose[] Entries { get; }

        /// <summary>A new number for each time all of them were replaced (a PASTE ALL, its revert).</summary>
        public int EntriesVersion { get; }

        public bool Same(ViewerHoldState other)
        {
            if (!(EntriesVersion == other.EntriesVersion && Right.Same(other.Right) && LeftOwn == other.LeftOwn && DualCustom == other.DualCustom && DualOffset == other.DualOffset && (!LeftOwn || OwnLeft.Same(other.OwnLeft)) && Style == other.Style
                && HasThrow == other.HasThrow && (!HasThrow || Throw.Same(other.Throw))
                && HasThrowUnder == other.HasThrowUnder && (!HasThrowUnder || ThrowUnder.Same(other.ThrowUnder))
                && HasPoint == other.HasPoint && (!HasPoint || Point.Same(other.Point))
                && Combat.HasValue == other.Combat.HasValue && CombatHip == other.CombatHip
                && (!Combat.HasValue || Combat.Value.Same(other.Combat.Value))))
            {
                return false;
            }

            for (int slot = 0; slot < ViewerHoldEdit.HandPoseSlots; slot++)
            {
                if (!ViewerHoldEdit.SameHandPose(HandPoses[slot], other.HandPoses[slot]))
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>
    /// One item's hold as the Item holds mode edits it: where each hand grips it and which hold style carries it, where
    /// the throwing hand grips it while it is thrown (from above the head, from below the waist), where a pointing hand does,
    /// where a combat stance grips it, and how its fingers sit in each of those. The carry grips and style start from the
    /// item prefab (its <c>AttachmentPoint</c>, <c>AttachmentPointAlt</c> and <see cref="ItemHoldStyle"/>) and the other
    /// grips and the fingers from the held item poses asset; they change only here, live in the viewer, until saved
    /// (<see cref="ViewerHoldSetup.Save"/>). Every situation starts as the carry hold and keeps it until something is set
    /// for it. The combat grips are the asset's own entry, edited live and saved with it.
    /// </summary>
    public sealed class ViewerHoldEdit
    {
        /// <summary>How many situations an item has a hand pose for (<see cref="HeldItemSituation"/>: aim, both throws, point, carry, aim with one hand and two guns at once).</summary>
        public const int Situations = 7;

        /// <summary>How many hand poses an item has room for: each situation, for the hand that holds it and the other hand of a two-handed hold.</summary>
        public const int HandPoseSlots = Situations * 2;

        private ItemGrip _ownLeft;
        private ItemGrip _savedRight;
        private ItemGrip _savedLeft;
        private bool _savedLeftOwn;
        private HoldStyle _savedStyle;
        private ItemGrip _throw;
        private ItemGrip _savedThrow;
        private bool _savedHasThrow;
        private ItemGrip _point;
        private ItemGrip _savedPoint;
        private bool _savedHasPoint;
        private ItemGrip _throwUnder;
        private ItemGrip _savedThrowUnder;
        private bool _savedHasThrowUnder;
        private readonly HoldGuide.Pose[] _handPoses = new HoldGuide.Pose[HandPoseSlots];
        private readonly HoldGuide.Pose[] _savedHandPoses = new HoldGuide.Pose[HandPoseSlots];
        /// <summary>The item's combat entries in the poses asset: the two-handed aim's, then the one-handed aim's (null until the stance has taken the item).</summary>
        private readonly HeldItemPose[] _combatPoses = new HeldItemPose[2];
        private readonly CombatGrips?[] _combatBaselines = new CombatGrips?[2];

        private readonly HeldItemPoseLibrary _library;
        private static int Replacements;
        private int _entries;
        private int _savedEntries;
        private readonly ViewerHoldMode?[] _modeOverrides = new ViewerHoldMode?[2];

        public ViewerHoldEdit(GameObject prefab, HeldItemPoseLibrary library = null)
        {
            Prefab = prefab;
            _library = library;
            Kind = ViewerHeldItem.KindOf(prefab);
            IsAimedTool = ViewerHeldItem.IsAimedTool(prefab);
            Wield = DefaultWield;
            Reload();
        }

        public GameObject Prefab { get; }

        // The left hand's image of a grip, mirrored the way this item is (Item.MirrorGripAcrossZ).
        private ItemGrip Mirror(ItemGrip grip) => grip.Mirrored(ContainerItemDisplay.MirrorsAcrossZ(Prefab.transform));

        /// <summary>How the game carries the item: a rifle or a pistol by its profile's hold style, anything else melee.</summary>
        public ViewerItemKind Kind { get; }

        /// <summary>Aimed as a gun without being one (<see cref="ViewerHeldItem.IsAimedTool"/>): carried by default, aimed in one hand as the game aims it.</summary>
        public bool IsAimedTool { get; }

        private ViewerHoldWield DefaultWield => IsAimedTool ? ViewerHoldWield.One : ViewerHoldWield.Two;

        /// <summary>Whether a gun is held in two hands (the start) or one when aimed. A tester's pick, not saved.</summary>
        public ViewerHoldWield Wield { get; set; } = ViewerHoldWield.Two;

        /// <summary>The mode the item is shown in under an intent: the tester's pick, else the default (<see cref="ViewerHoldModes.DefaultMode"/>).</summary>
        public ViewerHoldMode ModeFor(ViewerHoldIntent intent) => _modeOverrides[(int)intent] ?? ViewerHoldModes.DefaultMode(Kind, intent, IsAimedTool);

        /// <summary>The mode under an intent is the default one, not the tester's pick.</summary>
        public bool ModeIsDefault(ViewerHoldIntent intent) => !_modeOverrides[(int)intent].HasValue;

        /// <summary>Picks the mode under an intent; the default one clears the pick.</summary>
        public void SetMode(ViewerHoldIntent intent, ViewerHoldMode mode)
        {
            _modeOverrides[(int)intent] = mode == ViewerHoldModes.DefaultMode(Kind, intent, IsAimedTool) ? null : mode;
        }

        /// <summary>Back to the defaults: each intent's own mode, and the hands the item style says.</summary>
        public void ResetModes()
        {
            _modeOverrides[0] = null;
            _modeOverrides[1] = null;
            Wield = DefaultWield;
        }

        public string Name => Prefab.name;

        /// <summary>The item root's local scale, which the grip's units are measured in.</summary>
        public Vector3 Scale => Prefab.transform.localScale;

        /// <summary>The right hand's grip (the item's <c>AttachmentPoint</c>); the left hand's too unless it has its own.</summary>
        public ItemGrip Right { get; private set; }

        /// <summary>The left hand has its own grip (an <c>AttachmentPointAlt</c> of its own), not the right's mirrored.</summary>
        public bool LeftOwn { get; private set; }

        /// <summary>The left hand's own grip; the right's mirrored image while <see cref="LeftOwn"/> is false.</summary>
        public ItemGrip Left => LeftOwn ? _ownLeft : Mirror(Right);

        /// <summary>The hold style set on the item itself: <see cref="HoldStyle.Auto"/> lets the table and the item's size pick.</summary>
        public HoldStyle OwnStyle { get; set; }

        /// <summary>The hold a hand takes for this item, as the game resolves it; never <see cref="HoldStyle.Auto"/>.</summary>
        public HoldStyle ResolvedStyle
        {
            get
            {
                Item item = Prefab.GetComponent<Item>();
                return HoldStyles.Resolve(OwnStyle, Prefab.name, item != null ? item.SizeClass : SizeClass.Normal);
            }
        }

        /// <summary>The hold the item would get with no style of its own.</summary>
        public HoldStyle AutoStyle
        {
            get
            {
                Item item = Prefab.GetComponent<Item>();
                return HoldStyles.Resolve(HoldStyle.Auto, Prefab.name, item != null ? item.SizeClass : SizeClass.Normal);
            }
        }

        /// <summary>Something changed since the prefab and the poses asset were read.</summary>
        public bool Dirty => GripsDirty || HandPosesDirty || DualDirty || PastedAll;

        /// <summary>A PASTE ALL is not saved yet: SAVE keeps all of the item, on either tab.</summary>
        public bool PastedAll => _entries != _savedEntries;

        // Two guns -------------------------------------------------------------------------------------------------------------

        /// <summary>
        /// While two guns are aimed, each hand has a hand pose of its own (<see cref="HeldItemSituation.AimDualWield"/>) instead of
        /// the second gun being held as the first, mirrored. Saved in the poses asset (<see cref="HeldItemDualWield"/>).
        /// </summary>
        public bool DualCustom { get; set; }

        /// <summary>Where the hands sit while two guns are aimed, over the body's own settings: x each hand's distance from the centre line, y below the aim line, z out along it, metres.</summary>
        public Vector3 DualOffset { get; set; }

        private bool _savedDualCustom;
        private Vector3 _savedDualOffset;

        /// <summary>The two-guns setting changed since the poses asset was read.</summary>
        public bool DualDirty => DualCustom != _savedDualCustom || (DualOffset - _savedDualOffset).sqrMagnitude > 1e-8f;

        /// <summary>The two-guns setting as the poses asset has it saved changes nothing: mirrored, with the body's own hand spread.</summary>
        public bool DualIsDefault => !DualCustom && DualOffset.sqrMagnitude < 1e-8f;

        /// <summary>
        /// Both hands' custom poses start as the one-handed aim's (the second hand's is that one mirrored, as the hand takes it),
        /// to tweak from there; each hand keeps what it has set already when <paramref name="overwrite"/> is false.
        /// </summary>
        public void SeedDualFromOneHanded(bool overwrite)
        {
            HoldGuide.Pose source = HandPoseOf(HeldItemSituation.AimOneHanded, false);
            for (int other = 0; other < 2; other++)
            {
                if (overwrite || !HasHandPose(HeldItemSituation.AimDualWield, other == 1))
                {
                    SetHandPose(HeldItemSituation.AimDualWield, other == 1, source);
                }
            }
        }

        /// <summary>A grip changed: a carry grip or the hold style, a throw grip, the point grip or the combat grips (not the hand poses, which the Hand pose tab has).</summary>
        public bool GripsDirty => PrefabDirty || ThrowDirty || ThrowUnderDirty || PointDirty || CombatGripsDirty;

        /// <summary>A carry grip or the hold style changed: the prefab is to be written.</summary>
        public bool PrefabDirty => RightDirty || LeftDirty || StyleDirty;

        /// <summary>The throw grip was set, changed or cleared since it was read from the poses asset.</summary>
        public bool ThrowDirty => HasThrow != _savedHasThrow || (HasThrow && !_throw.Same(_savedThrow));

        /// <summary>The point grip was set, changed or cleared since it was read from the poses asset.</summary>
        public bool PointDirty => HasPoint != _savedHasPoint || (HasPoint && !_point.Same(_savedPoint));

        /// <summary>The below-the-waist throw grip was set, changed or cleared since it was read from the poses asset.</summary>
        public bool ThrowUnderDirty => HasThrowUnder != _savedHasThrowUnder || (HasThrowUnder && !_throwUnder.Same(_savedThrowUnder));

        /// <summary>The combat grips (or the placement) changed since they were first edited (or last saved).</summary>
        public bool CombatDirty => CombatGripsDirty;

        /// <summary>The combat grips (or the placement) of either aim, two-handed or one-handed, changed since they were first edited (or last saved).</summary>
        public bool CombatGripsDirty => VariantDirty(0) || VariantDirty(1);

        private bool VariantDirty(int variant) =>
            _combatBaselines[variant].HasValue && _combatPoses[variant] != null && !CombatGrips.Of(_combatPoses[variant]).Same(_combatBaselines[variant].Value);

        /// <summary>
        /// The combat hold shown is a gun aimed with one hand, from the hip or held out (<see cref="ViewerHoldModes.OneHandedAim"/>):
        /// the combat grips, the baseline and the undo steps are those of the item's entry for it, not of its two-handed aim.
        /// </summary>
        public bool OneHanded { get; set; }

        private int Variant => OneHanded ? 1 : 0;

        /// <summary>
        /// The item's entry in the held item poses asset the combat stance reads live (set while the body holds it in one), or
        /// null: the two-handed aim's, or the one-handed aim's while <see cref="OneHanded"/>.
        /// </summary>
        public HeldItemPose CombatPose
        {
            get => _combatPoses[Variant];
            set => _combatPoses[Variant] = value;
        }

        /// <summary>The item's entry for the one-handed aim, whichever aim is shown; null until the stance has taken the item in it.</summary>
        public HeldItemPose OneHandedPose => _combatPoses[1];

        /// <summary>The item is thrown from a grip of its own, not the one it is carried by.</summary>
        public bool HasThrow { get; private set; }

        /// <summary>The right hand's grip while the item is thrown (the carry grip when it has none of its own); the left takes it mirrored.</summary>
        public ItemGrip ThrowGrip => HasThrow ? _throw : Right;

        /// <summary>A hand's grip while the item is thrown: the throw grip, mirrored for the left, else the carry grip it has.</summary>
        public ItemGrip ThrowGripOf(bool left) => HasThrow ? (left ? Mirror(_throw) : _throw) : GripOf(left);

        /// <summary>
        /// Sets the throw grip from a hand's grip: the item has a throw grip of its own from then on. The left's is the right's
        /// mirrored, so setting the left sets the right to the mirror image.
        /// </summary>
        public void SetThrowGrip(bool left, ItemGrip grip)
        {
            if (!HasThrow)
            {
                // Starts where the carry grip is, so the item looks the same until it is moved.
                _throw = Right;
                HasThrow = true;
            }

            _throw = left ? Mirror(grip) : grip;
        }

        /// <summary>The item is thrown from its carry grip again.</summary>
        public void ClearThrowGrip() => HasThrow = false;

        /// <summary>The item is held by a grip of its own while the arm points, not the one it is carried by.</summary>
        public bool HasPoint { get; private set; }

        /// <summary>The right hand's grip while the arm points (the carry grip when it has none of its own); the left takes it mirrored.</summary>
        public ItemGrip PointGrip => HasPoint ? _point : Right;

        /// <summary>A hand's grip while its arm points: the point grip, mirrored for the left, else the carry grip it has.</summary>
        public ItemGrip PointGripOf(bool left) => HasPoint ? (left ? Mirror(_point) : _point) : GripOf(left);

        /// <summary>
        /// Sets the point grip from a hand's grip: the item has a point grip of its own from then on. The left's is the right's
        /// mirrored, so setting the left sets the right to the mirror image.
        /// </summary>
        public void SetPointGrip(bool left, ItemGrip grip)
        {
            if (!HasPoint)
            {
                // Starts where the carry grip is, so the item looks the same until it is moved.
                _point = Right;
                HasPoint = true;
            }

            _point = left ? Mirror(grip) : grip;
        }

        /// <summary>The item is held by its carry grip while the arm points again.</summary>
        public void ClearPointGrip() => HasPoint = false;

        /// <summary>The point grip as the poses asset has it saved, or null when the item has none.</summary>
        public ItemGrip? SavedPointGrip => _savedHasPoint ? _savedPoint : null;

        /// <summary>The throw grip as the poses asset has it saved (what a save writes it as), or null when the item has none.</summary>
        public ItemGrip? SavedThrowGrip => _savedHasThrow ? _savedThrow : null;

        /// <summary>Takes the combat grips as they are now for the baseline Revert and the dirty mark compare with (the first edit of them, or a save).</summary>
        public void RememberCombat()
        {
            _combatBaselines[Variant] = CombatPose != null ? CombatGrips.Of(CombatPose) : null;
        }

        /// <summary>Takes the combat grips of both aims as they are now: after a save.</summary>
        public void RememberAllCombat()
        {
            for (int variant = 0; variant < _combatPoses.Length; variant++)
            {
                if (_combatPoses[variant] != null)
                {
                    _combatBaselines[variant] = CombatGrips.Of(_combatPoses[variant]);
                }
            }
        }

        /// <summary>Whether the combat grips of the aim shown have a baseline yet.</summary>
        public bool HasCombatBaseline => _combatBaselines[Variant].HasValue;

        /// <summary>The combat grips of both aims back to the baseline.</summary>
        public void RevertCombat()
        {
            for (int variant = 0; variant < _combatPoses.Length; variant++)
            {
                if (_combatPoses[variant] != null && _combatBaselines[variant].HasValue)
                {
                    _combatBaselines[variant].Value.WriteTo(_combatPoses[variant]);
                }
            }
        }

        /// <summary>Copies everything an edit can change.</summary>
        public ViewerHoldState Capture() =>
            new(Right, _ownLeft, LeftOwn, OwnStyle, _throw, HasThrow, CombatPose != null ? CombatGrips.Of(CombatPose) : null, _point, HasPoint,
                _throwUnder, HasThrowUnder, CloneHandPoses(_handPoses), OneHanded, DualCustom, DualOffset,
                ViewerPoseStore.Entries(_library, Prefab), _entries);

        /// <summary>Makes every hold of this item what was copied from another (<paramref name="from"/>), its combat grips too.</summary>
        public void PasteAll(ViewerHoldState from)
        {
            // An aim the other item never had a grip for keeps this item's.
            HeldItemPose[] entries = ViewerPoseStore.Entries(_library, Prefab);
            for (int i = 0; i < entries.Length; i++)
            {
                // What REVERT brings back is what the item had, even when its combat stance was not shown yet.
                if (!_combatBaselines[i].HasValue && entries[i] != null)
                {
                    _combatBaselines[i] = CombatGrips.Of(entries[i]);
                }

                if (from.Entries?[i] != null)
                {
                    entries[i] = from.Entries[i];
                    entries[i].CapturedFromAnimation = true;
                }
            }

            Restore(new ViewerHoldState(from.Right, from.OwnLeft, from.LeftOwn, from.Style, from.Throw, from.HasThrow, null, from.Point,
                from.HasPoint, from.ThrowUnder, from.HasThrowUnder, from.HandPoses, OneHanded, from.DualCustom, from.DualOffset,
                entries, ++Replacements));
        }

        /// <summary>Everything back to what is saved, the combat grips a PASTE ALL replaced too.</summary>
        public void Revert(HeldItemPoseLibrary saved)
        {
            RevertCombat();
            if (PastedAll && saved != null)
            {
                HeldItemPose[] entries = ViewerPoseStore.Entries(saved, Prefab);
                HeldItemPose[] now = ViewerPoseStore.Entries(_library, Prefab);
                for (int i = 0; i < entries.Length; i++)
                {
                    entries[i] ??= now[i];
                }

                ViewerPoseStore.WriteEntries(_library, Prefab, entries);
                _entries = ++Replacements;
            }

            Reload();
        }

        /// <summary>Puts a copy back (the combat grips only while the item's entry is there to put them in).</summary>
        public void Restore(ViewerHoldState state)
        {
            Right = state.Right;
            _ownLeft = state.OwnLeft;
            LeftOwn = state.LeftOwn;
            OwnStyle = state.Style;
            _throw = state.Throw;
            HasThrow = state.HasThrow;
            _point = state.Point;
            HasPoint = state.HasPoint;
            _throwUnder = state.ThrowUnder;
            HasThrowUnder = state.HasThrowUnder;
            DualCustom = state.DualCustom;
            DualOffset = state.DualOffset;
            for (int slot = 0; slot < HandPoseSlots; slot++)
            {
                _handPoses[slot] = state.HandPoses[slot]?.Clone();
            }

            if (state.EntriesVersion != _entries)
            {
                ViewerPoseStore.WriteEntries(_library, Prefab, state.Entries);
                _entries = state.EntriesVersion;
            }

            // Into the entry of the aim it was copied from, whichever aim is shown now.
            HeldItemPose combat = _combatPoses[state.CombatHip ? 1 : 0];
            if (state.Combat.HasValue && combat != null)
            {
                state.Combat.Value.WriteTo(combat);
            }
        }

        /// <summary>
        /// Takes one hold from a copy of another item's (or this one's) state: the carry grips and style, a throw grip, the
        /// point grip or the combat grips. A combat hold needs this item's entry in the poses asset to be there to take it;
        /// false when it is not (nothing changed).
        /// </summary>
        public bool Paste(ViewerHoldContext context, ViewerHoldState from)
        {
            switch (context)
            {
                case ViewerHoldContext.Throw:
                    _throw = from.Throw;
                    HasThrow = from.HasThrow;
                    return true;
                case ViewerHoldContext.ThrowUnder:
                    _throwUnder = from.ThrowUnder;
                    HasThrowUnder = from.HasThrowUnder;
                    return true;
                case ViewerHoldContext.Point:
                    _point = from.Point;
                    HasPoint = from.HasPoint;
                    return true;
                case ViewerHoldContext.Combat:
                    // The grips of one aim do not fit the other (a hip hold hangs from the hand; a two-handed one may be placed on the chest).
                    if (CombatPose == null || !from.Combat.HasValue || from.CombatHip != OneHanded)
                    {
                        return false;
                    }

                    from.Combat.Value.WriteTo(CombatPose);
                    return true;
                default:
                    Right = from.Right;
                    _ownLeft = from.OwnLeft;
                    LeftOwn = from.LeftOwn;
                    OwnStyle = from.Style;
                    return true;
            }
        }

        /// <summary>The item is held by a grip of its own while thrown from below the waist, not the throw grip it has (else the carry grip).</summary>
        public bool HasThrowUnder { get; private set; }

        /// <summary>The right hand's grip while the item is thrown from below the waist: its own, else the throw grip, else the carry grip; the left takes it mirrored.</summary>
        public ItemGrip ThrowUnderGrip => HasThrowUnder ? _throwUnder : ThrowGrip;

        /// <summary>A hand's grip while the item is thrown from below the waist.</summary>
        public ItemGrip ThrowUnderGripOf(bool left) => HasThrowUnder ? (left ? Mirror(_throwUnder) : _throwUnder) : ThrowGripOf(left);

        /// <summary>
        /// Sets the below-the-waist throw grip from a hand's grip: the item has one of its own from then on, starting where the
        /// grip it had (the throw grip, else the carry grip) was, so it looks the same until it is moved. The left's is the
        /// right's mirrored.
        /// </summary>
        public void SetThrowUnderGrip(bool left, ItemGrip grip)
        {
            if (!HasThrowUnder)
            {
                _throwUnder = ThrowGrip;
                HasThrowUnder = true;
            }

            _throwUnder = left ? Mirror(grip) : grip;
        }

        /// <summary>The item is thrown from below by its throw grip (else its carry grip) again.</summary>
        public void ClearThrowUnderGrip() => HasThrowUnder = false;

        /// <summary>The below-the-waist throw grip as the poses asset has it saved, or null when the item has none.</summary>
        public ItemGrip? SavedThrowUnderGrip => _savedHasThrowUnder ? _savedThrowUnder : null;

        // The hand poses --------------------------------------------------------------------------------------------------------

        /// <summary>The slot a situation's hand pose is in: for the hand that holds the item, or the other hand of a two-handed hold.</summary>
        public static int HandPoseSlot(HeldItemSituation situation, bool secondary) => ((int)situation * 2) + (secondary ? 1 : 0);

        /// <summary>
        /// The fingers the item sets in a situation (right side bones; the left hand takes them mirrored), or null while it
        /// leaves them as the carry hold has them. Only the bones set are in it.
        /// </summary>
        public HoldGuide.Pose HandPoseOf(HeldItemSituation situation, bool secondary) => _handPoses[HandPoseSlot(situation, secondary)];

        /// <summary>
        /// The fingers a situation lays for a hand: the pose it has set, else, for two guns at once, the one-handed aim's pose the
        /// hand starts from (<see cref="SetHandBone"/> sets the first bone of a hand's own pose from it).
        /// </summary>
        public HoldGuide.Pose EffectiveHandPoseOf(HeldItemSituation situation, bool secondary)
        {
            HoldGuide.Pose own = HandPoseOf(situation, secondary);
            return (own == null || own.Bones.Length == 0) && situation == HeldItemSituation.AimDualWield ? HandPoseOf(HeldItemSituation.AimOneHanded, false) : own;
        }

        /// <summary>The same as the poses asset has it saved, or null when it has none.</summary>
        public HoldGuide.Pose SavedHandPoseOf(HeldItemSituation situation, bool secondary) => _savedHandPoses[HandPoseSlot(situation, secondary)];

        /// <summary>The situation's hand pose changed since the poses asset was read.</summary>
        public bool HandPoseDirty(HeldItemSituation situation, bool secondary)
        {
            int slot = HandPoseSlot(situation, secondary);
            return !SameHandPose(_handPoses[slot], _savedHandPoses[slot]);
        }

        /// <summary>Some situation's hand pose changed since the poses asset was read.</summary>
        public bool HandPosesDirty
        {
            get
            {
                for (int slot = 0; slot < HandPoseSlots; slot++)
                {
                    if (!SameHandPose(_handPoses[slot], _savedHandPoses[slot]))
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        /// <summary>The situation has fingers of its own set.</summary>
        public bool HasHandPose(HeldItemSituation situation, bool secondary) => _handPoses[HandPoseSlot(situation, secondary)] is { Bones: { Length: > 0 } };

        /// <summary>Turns one finger bone in a situation (right side local rotation), adding the bone to the item's hand pose for it.</summary>
        public void SetHandBone(HeldItemSituation situation, bool secondary, string bone, Quaternion rightLocal)
        {
            int slot = HandPoseSlot(situation, secondary);
            if (situation == HeldItemSituation.AimDualWield && !HasHandPose(situation, secondary))
            {
                // A hand with no pose of its own for two guns shows the one-handed aim's: turning a joint starts from it, not from nothing.
                _handPoses[slot] = HandPoseOf(HeldItemSituation.AimOneHanded, false)?.Clone();
            }

            _handPoses[slot] ??= new HoldGuide.Pose { Bones = new string[0], Rotations = new Quaternion[0] };
            _handPoses[slot].SetRotation(bone, rightLocal);
        }

        /// <summary>One bone back to what the poses asset has: its saved rotation, or left as the carry hold has it when the asset sets none.</summary>
        public void RevertHandBone(HeldItemSituation situation, bool secondary, string bone)
        {
            int slot = HandPoseSlot(situation, secondary);
            HoldGuide.Pose saved = _savedHandPoses[slot];
            int index = saved?.IndexOf(bone) ?? -1;
            if (index >= 0)
            {
                SetHandBone(situation, secondary, bone, saved.Rotations[index]);
            }
            else
            {
                RemoveHandBone(situation, secondary, bone);
            }
        }

        /// <summary>One bone is left as the carry hold has it again.</summary>
        public void RemoveHandBone(HeldItemSituation situation, bool secondary, string bone)
        {
            int slot = HandPoseSlot(situation, secondary);
            HoldGuide.Pose pose = _handPoses[slot];
            int index = pose?.IndexOf(bone) ?? -1;
            if (index < 0)
            {
                return;
            }

            List<string> bones = new(pose.Bones);
            List<Quaternion> rotations = new(pose.Rotations);
            bones.RemoveAt(index);
            rotations.RemoveAt(index);
            _handPoses[slot] = bones.Count == 0 ? null : new HoldGuide.Pose { Bones = bones.ToArray(), Rotations = rotations.ToArray() };
        }

        /// <summary>The situation's fingers are left as the carry hold has them again.</summary>
        public void ClearHandPose(HeldItemSituation situation, bool secondary) => _handPoses[HandPoseSlot(situation, secondary)] = null;

        /// <summary>The situation's hand pose back to what the poses asset has.</summary>
        public void RevertHandPose(HeldItemSituation situation, bool secondary)
        {
            int slot = HandPoseSlot(situation, secondary);
            _handPoses[slot] = _savedHandPoses[slot]?.Clone();
        }

        /// <summary>The situation's hand pose was saved as it is now (the item's other edits stay unsaved).</summary>
        public void MarkHandPoseSaved(HeldItemSituation situation, bool secondary)
        {
            int slot = HandPoseSlot(situation, secondary);
            _savedHandPoses[slot] = _handPoses[slot]?.Clone();
        }

        /// <summary>Takes the situation's fingers from <paramref name="pose"/> (its bones, copied; its arm and grip point are not kept): null clears them.</summary>
        public void SetHandPose(HeldItemSituation situation, bool secondary, HoldGuide.Pose pose)
        {
            _handPoses[HandPoseSlot(situation, secondary)] = pose == null || pose.Bones.Length == 0
                ? null
                : new HoldGuide.Pose { Bones = (string[])pose.Bones.Clone(), Rotations = (Quaternion[])pose.Rotations.Clone() };
        }

        /// <summary>The two hand poses turn the same bones the same way (none and an empty one are the same).</summary>
        internal static bool SameHandPose(HoldGuide.Pose a, HoldGuide.Pose b)
        {
            bool aNone = a == null || a.Bones.Length == 0;
            bool bNone = b == null || b.Bones.Length == 0;
            return aNone || bNone ? aNone && bNone : a.Same(b);
        }

        private static HoldGuide.Pose[] CloneHandPoses(HoldGuide.Pose[] poses)
        {
            HoldGuide.Pose[] copy = new HoldGuide.Pose[poses.Length];
            for (int slot = 0; slot < poses.Length; slot++)
            {
                copy[slot] = poses[slot]?.Clone();
            }

            return copy;
        }

        /// <summary>The right hand's grip changed since the prefab was read.</summary>
        public bool RightDirty => !Right.Same(_savedRight);

        /// <summary>The left hand's grip, or whether it has one of its own, changed since the prefab was read.</summary>
        public bool LeftDirty => LeftOwn != _savedLeftOwn || (LeftOwn && !_ownLeft.Same(_savedLeft));

        public bool StyleDirty => OwnStyle != _savedStyle;

        /// <summary>The left hand had its own grip when the prefab was read.</summary>
        public bool SavedLeftOwn => _savedLeftOwn;

        public ItemGrip GripOf(bool left) => left ? Left : Right;

        /// <summary>A hand's grip as the prefab has it saved (what the Compare view shows as the old one).</summary>
        public ItemGrip SavedGripOf(bool left) => !left ? _savedRight : _savedLeftOwn ? _savedLeft : Mirror(_savedRight);

        /// <summary>The hold a hand took for this item when the prefab was read; never <see cref="HoldStyle.Auto"/>.</summary>
        public HoldStyle SavedResolvedStyle
        {
            get
            {
                Item item = Prefab.GetComponent<Item>();
                return HoldStyles.Resolve(_savedStyle, Prefab.name, item != null ? item.SizeClass : SizeClass.Normal);
            }
        }

        /// <summary>
        /// Sets a hand's grip. The left hand's, while it has none of its own, is the right's mirrored: setting it sets the
        /// right grip to the mirror image, so editing either hand edits the shared grip and both hands show it.
        /// </summary>
        public void SetGrip(bool left, ItemGrip grip)
        {
            if (!left)
            {
                Right = grip;
            }
            else if (LeftOwn)
            {
                _ownLeft = grip;
            }
            else
            {
                Right = Mirror(grip);
            }
        }

        /// <summary>Gives the left hand its own grip, starting where the mirrored one is, so the item looks the same until it is moved.</summary>
        public void SplitLeft()
        {
            if (LeftOwn)
            {
                return;
            }

            _ownLeft = Mirror(Right);
            LeftOwn = true;
        }

        /// <summary>The left hand shares the right's grip again (mirrored).</summary>
        public void JoinLeft() => LeftOwn = false;

        /// <summary>
        /// Reads the carry grips and style from the prefab, and the throw grip from the poses asset, again: after a save, or to
        /// drop every edit (the combat grips go back with <see cref="RevertCombat"/>).
        /// </summary>
        public void Reload()
        {
            ViewerHeldItem.GripFor(Prefab, false, out Vector3 position, out Quaternion rotation);
            Right = new ItemGrip(position, rotation);

            Item item = Prefab.GetComponent<Item>();
            LeftOwn = item != null && item.AttachmentPointAlt != null && item.AttachmentPointAlt != item.AttachmentPoint;
            ViewerHeldItem.GripFor(Prefab, true, out position, out rotation);
            _ownLeft = new ItemGrip(position, rotation);

            OwnStyle = Prefab.TryGetComponent(out ItemHoldStyle own) ? own.Style : HoldStyle.Auto;

            _savedRight = Right;
            _savedLeftOwn = LeftOwn;
            _savedLeft = _ownLeft;
            _savedStyle = OwnStyle;

            HandGrip savedGrip = default;
            HasThrow = _library != null && _library.TryGetThrowGrip(Prefab, out savedGrip);
            _throw = HasThrow ? new ItemGrip(savedGrip.Position, savedGrip.RotationQuaternion) : Right;
            _savedHasThrow = HasThrow;
            _savedThrow = _throw;

            HasPoint = _library != null && _library.TryGetPointGrip(Prefab, out savedGrip);
            _point = HasPoint ? new ItemGrip(savedGrip.Position, savedGrip.RotationQuaternion) : Right;
            _savedHasPoint = HasPoint;
            _savedPoint = _point;

            HasThrowUnder = _library != null && _library.TryGetThrowUnderGrip(Prefab, out savedGrip);
            _throwUnder = HasThrowUnder ? new ItemGrip(savedGrip.Position, savedGrip.RotationQuaternion) : ThrowGrip;
            _savedHasThrowUnder = HasThrowUnder;
            _savedThrowUnder = _throwUnder;

            DualCustom = _savedDualCustom = false;
            DualOffset = _savedDualOffset = Vector3.zero;
            if (_library != null && _library.TryGetDualWield(Prefab, out HeldItemDualWield dual))
            {
                DualCustom = _savedDualCustom = dual.Custom;
                DualOffset = _savedDualOffset = dual.Offset;
            }

            for (int situation = 0; situation < Situations; situation++)
            {
                for (int other = 0; other < 2; other++)
                {
                    HeldItemHandPose saved = _library?.GetHandPose(Prefab, (HeldItemSituation)situation, other == 1);
                    int slot = HandPoseSlot((HeldItemSituation)situation, other == 1);
                    _handPoses[slot] = saved != null && saved.Bones.Length > 0 ? new HoldGuide.Pose { Bones = (string[])saved.Bones.Clone(), Rotations = (Quaternion[])saved.Rotations.Clone() } : null;
                    _savedHandPoses[slot] = _handPoses[slot]?.Clone();
                }
            }

            if (_entries != _savedEntries)
            {
                // Saved or reverted after a PASTE ALL: what the poses copy has now is what REVERT brings back.
                HeldItemPose[] now = ViewerPoseStore.Entries(_library, Prefab);
                for (int i = 0; i < now.Length; i++)
                {
                    if (now[i] != null)
                    {
                        _combatBaselines[i] = CombatGrips.Of(now[i]);
                    }
                }

                _savedEntries = _entries;
            }
        }
    }
}
