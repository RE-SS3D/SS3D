using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>How long an offered item stays offered (inventory-storage.md §9). Pure, so EditMode tests can check it.</summary>
    public static class OfferRules
    {
        /// <summary>The two bodies may be this far apart, metres, middle to middle: a step more than an arm reaches.</summary>
        public const float FarthestApart = 2f;

        /// <summary>How high above the feet of whoever it is offered to the arm goes, metres.</summary>
        public const float HandHeight = 1.15f;

        /// <summary>The arm is held out only toward someone ahead of the body, not past this from the way it faces, degrees.</summary>
        public const float WidestReach = 100f;

        /// <summary>
        /// Whether the offer stands: the hand still holds what it offered, the body can act, whoever it is for is still there to
        /// take it, and near enough.
        /// </summary>
        public static bool Stands(bool holdsIt, bool canAct, bool takerCanTake, float metresApart) =>
            holdsIt && canAct && takerCanTake && metresApart <= FarthestApart;

        /// <summary>Whether the arm shows the offer: with their back turned, the giver lowers it until they turn round again.</summary>
        public static bool ArmIsOut(Vector3 facing, Vector3 toTaker) =>
            Vector3.Angle(Vector3.ProjectOnPlane(facing, Vector3.up), Vector3.ProjectOnPlane(toTaker, Vector3.up)) <= WidestReach;
    }
}
