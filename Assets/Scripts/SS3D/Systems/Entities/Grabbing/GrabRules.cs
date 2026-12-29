using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Entities.Grabbing
{
    /// <summary>
    /// Pure rules for the grab (main-hud.md §7, Documents/plans/grab.plan.md): what tightens to what, how long it takes, how the
    /// holder is slowed and how long it takes to get out. First numbers, for the owner's hand test.
    /// </summary>
    public static class GrabRules
    {
        /// <summary>Tightening a drag into a hold, seconds. /tg/ does it at once; half a second lets someone step back.</summary>
        public const float HoldSeconds = 0.5f;

        /// <summary>Tightening a hold into a choke, seconds, standing still.</summary>
        public const float ChokeSeconds = 3f;

        /// <summary>The holder's pace against a walk.</summary>
        public const float HoldPace = 0.6f;
        public const float ChokePace = 0.3f;

        /// <summary>How long it takes to get out of a hold, seconds: no roll, near /tg/'s average.</summary>
        public const float ResistHoldSeconds = 3f;
        public const float ResistChokeSeconds = 10f;

        /// <summary>Someone out of breath takes this many times as long.</summary>
        public const float ExhaustedFactor = 2f;

        /// <summary>Below this share of their stamina they are out of breath.</summary>
        public const float ExhaustedBelow = 0.1f;

        /// <summary>What struggling costs, stamina a second, of the 10 a rested body has.</summary>
        public const float StruggleStaminaPerSecond = 0.8f;

        /// <summary>A held person this far from the holder, m (planar, between their middles), is near enough to tighten on.</summary>
        public const float TightenReach = 1.5f;

        /// <summary>Someone held on their feet stands this far from the holder, m, as close as clothes allow ...</summary>
        public const float HoldDistance = 0.4f;

        /// <summary>
        /// ... and this far round from the holder's front, degrees, away from the holding arm: that arm is too short to go round
        /// someone straight ahead, and would pass through them.
        /// </summary>
        public const float HoldAngle = 60f;

        /// <summary>
        /// The holder and the held person push each other apart only this close, m, where two others would at their controllers'
        /// 0.5 m (<c>BodySoftContact</c>). It keeps the holder from walking into someone they have pressed against a wall.
        /// </summary>
        public const float HoldContact = 0.25f;

        /// <summary>How fast a held person is swung round to the holder's front, degrees a second.</summary>
        public const float SwingRate = 360f;

        /// <summary>A thrown person goes this far, m, and a metre more out of a choke (combat.md §5).</summary>
        public const float HoldThrowRange = 3f;
        public const float ChokeThrowRange = 4f;

        /// <summary>However near the click, they leave the holder's arms at least this far, m.</summary>
        public const float LeastThrow = 1f;

        /// <summary>They, and whoever they hit, are down this long, seconds.</summary>
        public const float ThrownSeconds = 2f;

        /// <summary>What a wall in their way does to them.</summary>
        public const float WallBrute = 5f;

        /// <summary>
        /// Slammed on a table (combat.md §5, /tg/ <c>tablepush</c> and, out of a choke, <c>tablelimbsmash</c>): down this long,
        /// seconds, brute to the chest, or to the head out of a choke, and stamina of the 10 a rested body has.
        /// </summary>
        public const float SlammedSeconds = 3f;
        public const float SlamBrute = 10f;
        public const float SlamHeadBrute = 30f;
        public const float SlamStamina = 4f;
        public const float SlamChokedStamina = 6f;

        /// <summary>
        /// What a Ctrl + click on the person you drag tightens the grip to: a drag to a hold in either intent, a hold to a choke
        /// in harm only. False when it does nothing.
        /// </summary>
        public static bool TryTighten(GrabStage stage, bool harm, out GrabStage next)
        {
            next = stage;
            switch (stage)
            {
                case GrabStage.Drag:
                    next = GrabStage.Hold;
                    return true;
                case GrabStage.Hold when harm:
                    next = GrabStage.Choke;
                    return true;
                default:
                    return false;
            }
        }

        public static float SecondsTo(GrabStage stage) => stage switch
        {
            GrabStage.Hold => HoldSeconds,
            GrabStage.Choke => ChokeSeconds,
            _ => 0f,
        };

        /// <summary>The holder's pace against a walk; a plain drag doesn't slow a walk.</summary>
        public static float PaceAt(GrabStage stage) => stage switch
        {
            GrabStage.Hold => HoldPace,
            GrabStage.Choke => ChokePace,
            _ => 1f,
        };

        /// <summary>How far they can be thrown out of a grip; a plain drag throws nobody.</summary>
        public static float ThrowRange(GrabStage stage) => stage switch
        {
            GrabStage.Hold => HoldThrowRange,
            GrabStage.Choke => ChokeThrowRange,
            _ => 0f,
        };

        /// <summary>Where a throw at <paramref name="aim"/> goes: the way along the deck, and how far in m, no further than the grip allows.</summary>
        public static float ThrowAt(Vector3 thrower, Vector3 forward, Vector3 aim, GrabStage stage, out Vector3 way)
        {
            Vector3 toward = aim - thrower;
            toward.y = 0f;
            way = Flat(toward, Flat(forward, Vector3.forward));
            return Mathf.Clamp(toward.magnitude, LeastThrow, ThrowRange(stage));
        }

        /// <summary>The speed along the deck that carries a limp body <paramref name="distance"/> m from where it is held, slide included (measured).</summary>
        public static float ThrowSpeed(float distance) => 0.5f + (1.9f * distance);

        public static bool IsExhausted(float staminaShare) => staminaShare < ExhaustedBelow;

        public static float ResistSeconds(GrabStage stage, bool exhausted) =>
            (stage == GrabStage.Choke ? ResistChokeSeconds : ResistHoldSeconds) * (exhausted ? ExhaustedFactor : 1f);

        /// <summary>
        /// Where someone held on their feet by <paramref name="hand"/> goes this step: round the holder toward
        /// <see cref="HoldAngle"/>, no faster than <see cref="SwingRate"/>, at <see cref="HoldDistance"/>. Round, not across, or
        /// they would pass through the holder.
        /// </summary>
        public static Vector3 HoldPoint(Vector3 holder, Vector3 holderForward, Vector3 held, HandSide hand, float seconds)
        {
            float round = hand == HandSide.Left ? HoldAngle : -HoldAngle;
            Vector3 front = Quaternion.AngleAxis(round, Vector3.up) * Flat(holderForward, Vector3.forward);
            Vector3 way = Flat(held - holder, front);
            float left = Vector3.SignedAngle(way, front, Vector3.up);
            float turn = Mathf.Clamp(left, -SwingRate * seconds, SwingRate * seconds);
            Vector3 point = holder + (Quaternion.AngleAxis(turn, Vector3.up) * way * HoldDistance);
            point.y = held.y;
            return point;
        }

        /// <summary>The turn that brings someone held on their feet to face as the holder does, degrees this step.</summary>
        public static float HoldTurn(Vector3 heldForward, Vector3 holderForward, float seconds)
        {
            Vector3 front = Flat(holderForward, Vector3.forward);
            float left = Vector3.SignedAngle(Flat(heldForward, front), front, Vector3.up);
            return Mathf.Clamp(left, -SwingRate * seconds, SwingRate * seconds);
        }

        private static Vector3 Flat(Vector3 way, Vector3 otherwise)
        {
            way.y = 0f;
            return way.sqrMagnitude > 0.0001f ? way.normalized : otherwise;
        }
    }
}
