using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>The intent the body is in: the game's Help carries things, Harm is combat's (its stance).</summary>
    public enum ViewerHoldIntent
    {
        Help,
        Harm,
    }

    /// <summary>
    /// What the body is doing with the item on top of carrying it: the special cases the hold has to look right in. Each runs
    /// in either intent; the game only offers some of them in one (see <see cref="ViewerHoldModes.GameNote"/>), the viewer
    /// lets any be tried.
    /// </summary>
    public enum ViewerHoldMode
    {
        /// <summary>Just carrying it: the hold guide's arms in Help, the combat stance's guard in Harm.</summary>
        Carry,
        /// <summary>A gun raised and aimed at a point (the right button held in the game).</summary>
        Aim,
        /// <summary>The item readied and thrown at a point, from above the head (a far target: the game's overhand throw).</summary>
        Throw,
        /// <summary>The item readied and thrown from below the waist (a target within three and a half metres: the game's underhand toss).</summary>
        ThrowUnder,
        /// <summary>The selected hand's arm out toward a point (middle click in the game).</summary>
        Point,
    }

    /// <summary>
    /// Which hold the tabs edit: each is a situation the item is held in, with its own grip and its own hand pose, which are
    /// the carry hold's until set. Carry is the item's attachment grips in the prefab and its hold style's hand pose; Throw is
    /// the grip and fingers of the throwing hand while the item is readied and thrown from above the head, ThrowUnder from
    /// below the waist; Combat is what a combat stance holds it with; Point is the pointing hand's while its arm is out (all
    /// of these in the held item poses asset).
    /// </summary>
    public enum ViewerHoldContext
    {
        Carry,
        Throw,
        Combat,
        Point,
        ThrowUnder,
    }

    /// <summary>Whether the tester has a gun aimed in two hands (the start, as the game does with the other hand free) or one.</summary>
    public enum ViewerHoldWield
    {
        /// <summary>One hand: a pistol held out with the other hand off it, any other gun from the hip; its own grip and hand pose, not the two-handed aim's.</summary>
        One,
        /// <summary>
        /// Two hands: the other hand on the gun, in the item's own stance (a pistol held out with both hands, any other gun
        /// shouldered). A pistol is never shouldered in the game, so this is not the rifle's stance for it.
        /// </summary>
        Two,
    }

    /// <summary>
    /// The rules behind the Item holds mode's situations: which mode and stance each intent gives an item by default, and
    /// what the game does with the others. Pure, so the defaults can be tested.
    /// </summary>
    public static class ViewerHoldModes
    {
        /// <summary>
        /// The mode an item is shown in by default in an intent: a gun in Harm is aimed, everything else is carried, an aimed tool
        /// (<paramref name="aimedTool"/>, <see cref="ViewerHeldItem.IsAimedTool"/>) too.
        /// </summary>
        public static ViewerHoldMode DefaultMode(ViewerItemKind kind, ViewerHoldIntent intent, bool aimedTool = false)
        {
            return intent == ViewerHoldIntent.Harm && kind != ViewerItemKind.Melee && !aimedTool ? ViewerHoldMode.Aim : ViewerHoldMode.Carry;
        }

        /// <summary>The mode is a throw, from above the head or from below the waist.</summary>
        public static bool IsThrow(ViewerHoldMode mode) => mode == ViewerHoldMode.Throw || mode == ViewerHoldMode.ThrowUnder;

        /// <summary>The hold is a throw's, from above the head or from below the waist.</summary>
        public static bool IsThrow(ViewerHoldContext context) => context == ViewerHoldContext.Throw || context == ViewerHoldContext.ThrowUnder;

        /// <summary>
        /// The situation a hold is the grip and the hand pose of in the held item poses asset; null for the carry hold, which is the
        /// prefab's and the hold guide's. A gun aimed with one hand (<paramref name="oneHanded"/>) is a situation of its own.
        /// </summary>
        public static HeldItemSituation? SituationOf(ViewerHoldContext context, bool oneHanded = false) => context switch
        {
            ViewerHoldContext.Throw => HeldItemSituation.ThrowOver,
            ViewerHoldContext.ThrowUnder => HeldItemSituation.ThrowUnder,
            ViewerHoldContext.Combat => oneHanded ? HeldItemSituation.AimOneHanded : HeldItemSituation.Aim,
            ViewerHoldContext.Point => HeldItemSituation.Point,
            _ => null,
        };

        /// <summary>
        /// The hold being edited: a throw in either intent is the throw grip (from above or from below, by the mode); a point
        /// while carrying is the point grip; otherwise a combat stance (Harm, or a gun aimed) is the combat grip and carrying
        /// is the carry grip.
        /// </summary>
        public static ViewerHoldContext ContextFor(ViewerHoldMode mode, bool carrying)
        {
            if (mode == ViewerHoldMode.Throw)
            {
                return ViewerHoldContext.Throw;
            }

            if (mode == ViewerHoldMode.ThrowUnder)
            {
                return ViewerHoldContext.ThrowUnder;
            }

            if (!carrying)
            {
                return ViewerHoldContext.Combat;
            }

            return mode == ViewerHoldMode.Point ? ViewerHoldContext.Point : ViewerHoldContext.Carry;
        }

        /// <summary>Only a gun can be aimed.</summary>
        public static bool CanAim(ViewerItemKind kind) => kind != ViewerItemKind.Melee;

        /// <summary>
        /// The tester picked one hand for a gun: nothing is on it but the hand that holds it. A pistol is held out with the other
        /// hand off it and any other gun from the hip, and either has its own grip and hand pose for it, apart from the two-handed
        /// aim's (the game's <see cref="ProceduralCombatState.GunInOneHand"/>).
        /// </summary>
        public static bool OneHandedAim(ViewerItemKind kind, ViewerHoldWield wield) => CanAim(kind) && wield == ViewerHoldWield.One;

        /// <summary>
        /// The stance the body stands in. Help carries (Peaceful) unless the item is aimed; Harm is the stance of the item
        /// (a gun's, else Melee), its own kind's whatever hands it is wielded with: a pistol's is held out (with the other hand on it,
        /// or off it in one hand), any other gun's is aimed from the hip in one hand and shouldered in two. An aimed tool
        /// (<paramref name="aimedTool"/>) takes its gun stance only aimed; carried in Harm it is a melee item, as the game holds it.
        /// </summary>
        public static ViewerStance StanceFor(ViewerItemKind kind, ViewerHoldIntent intent, ViewerHoldMode mode, ViewerHoldWield wield,
            bool aimedTool = false)
        {
            bool combat = intent == ViewerHoldIntent.Harm || (mode == ViewerHoldMode.Aim && CanAim(kind));
            if (!combat)
            {
                return ViewerStance.Peaceful;
            }

            if (!CanAim(kind) || (aimedTool && mode != ViewerHoldMode.Aim))
            {
                return ViewerStance.Melee;
            }

            return kind == ViewerItemKind.Pistol ? ViewerStance.Pistol : ViewerStance.Rifle;
        }

        /// <summary>What the game does with a mode in an intent when it is not the whole story; null when the game does just this.</summary>
        public static string GameNote(ViewerHoldIntent intent, ViewerHoldMode mode)
        {
            switch (mode)
            {
                case ViewerHoldMode.Aim when intent == ViewerHoldIntent.Help:
                    return "THE GAME AIMS IN HARM INTENT: HOLDING THE RIGHT BUTTON SWITCHES TO IT";
                case ViewerHoldMode.Point when intent == ViewerHoldIntent.Harm:
                    return "THE GAME POINTS IN HELP INTENT ONLY (HARM IS COMBAT'S): THIS IS A TRY-OUT";
                default:
                    return null;
            }
        }

        /// <summary>The label for the one thing the mode's button does.</summary>
        public static string ActionLabel(ViewerItemKind kind, ViewerHoldIntent intent, ViewerHoldMode mode, bool aimedTool = false)
        {
            switch (mode)
            {
                case ViewerHoldMode.Aim:
                    return aimedTool ? null : "FIRE";
                case ViewerHoldMode.Throw:
                case ViewerHoldMode.ThrowUnder:
                    return "THROW";
                case ViewerHoldMode.Carry when intent == ViewerHoldIntent.Harm && (kind == ViewerItemKind.Melee || aimedTool):
                    return "SWING";
                default:
                    return null;
            }
        }

        /// <summary>Where a point goes without a cursor or a target: in front of the body, at chest height.</summary>
        public static Vector3 FallbackPoint(Vector3 position, Quaternion rotation) => position + (rotation * new Vector3(0.6f, 1.2f, 3f));
    }
}
