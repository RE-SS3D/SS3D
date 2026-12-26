using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>What an empty Help hand does to another person who needs neither CPR nor helping up.</summary>
    public enum HelpTouch : byte
    {
        Hug = 0,
        PatHead = 1,
        Shake = 2,
    }

    /// <summary>
    /// The empty-handed Help click on a person (health.md §4), /tg/'s <c>help_shake_act</c> (<c>carbon_defense.dm</c>): someone
    /// lying down is shaken, a head is patted and anyone else gets a hug. Pure.
    /// </summary>
    public static class HelpTouchRules
    {
        /// <summary>The lines it raises, keys in the Examine table's <c>action.</c> range.</summary>
        public const string HugLine = "action.hug";
        public const string PatHeadLine = "action.pat_head";
        public const string ShakeLine = "action.shake";
        public const string HelpedUpLine = "action.helped_up";

        /// <summary><c>ActionVisibility.Public</c>, which this folder can't see.</summary>
        public const byte Everyone = 0;

        /// <summary>Seconds a shake takes off a knockdown: /tg/'s <c>adjust_status_effects_on_shake_up</c>.</summary>
        public const float ShakeSeconds = 6f;

        /// <summary>Seconds before the hand helps, hits or shoves again: /tg/'s <c>CLICK_CD_MELEE</c>.</summary>
        public const float RecoverySeconds = 0.8f;

        /// <summary>A click this near the middle of a head is meant for it, metres: the face is 0.13 across to each side, hair more.</summary>
        public const float HeadClickRadius = 0.21f;

        /// <summary>The neck is this far under the middle of the head, metres: what was clicked above it is the head.</summary>
        private const float NeckBelowHead = 0.14f;

        /// <summary>A click along <paramref name="ray"/> is meant for the head whose middle is <paramref name="head"/>.</summary>
        public static bool PointsAtHead(Ray ray, Vector3 head)
        {
            Vector3 toHead = head - ray.origin;
            float along = Vector3.Dot(toHead, ray.direction);
            return along > 0f && (toHead - (ray.direction * along)).sqrMagnitude <= HeadClickRadius * HeadClickRadius;
        }

        /// <summary>The spot clicked on someone standing is their head, whose middle is <paramref name="head"/>.</summary>
        public static bool IsAtHead(Vector3 point, Vector3 head) => point.y >= head.y - NeckBelowHead;

        public static HelpTouch Choose(bool isLying, bool atHead) =>
            isLying ? HelpTouch.Shake : atHead ? HelpTouch.PatHead : HelpTouch.Hug;

        /// <summary>
        /// Nobody is touched while they get up: their body shows nothing until it stands. A hug and a pat step in on two feet, so
        /// a helper who is down can only shake.
        /// </summary>
        public static bool IsPossible(HelpTouch touch, bool helperIsDown, bool isGettingUp) =>
            !isGettingUp && (touch == HelpTouch.Shake || !helperIsDown);

        public static string NameOf(HelpTouch touch) => touch switch
        {
            HelpTouch.Shake => "Shake",
            HelpTouch.PatHead => "Pat on the head",
            _ => "Hug",
        };

        /// <summary>
        /// The line everyone reads. A shake has one, whether the body is stunned, asleep, dead or playing dead
        /// (<c>FallDownAction</c>), so shaking someone tells you nothing the body doesn't.
        /// </summary>
        public static string LineFor(HelpTouch touch) => touch switch
        {
            HelpTouch.Shake => ShakeLine,
            HelpTouch.PatHead => PatHeadLine,
            _ => HugLine,
        };
    }
}
