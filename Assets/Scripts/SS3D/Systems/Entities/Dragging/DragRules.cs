using SS3D.Systems.Entities.Grabbing;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Entities.Dragging
{
    /// <summary>Why a drag ended; <see cref="None"/> while it goes on.</summary>
    public enum DragEndReason
    {
        None,
        Released,
        Despawned,
        DraggerDown,
        Snagged,
        BrokeFree,
        Floating,
    }

    /// <summary>What the drag entry on a target's menu does, if it's there at all.</summary>
    public enum DragOffer
    {
        /// <summary>No entry: filtered out, not greyed (Decision 26).</summary>
        None,
        Start,
        Release,
    }

    /// <summary>What a primary click does while the drag modifier (Ctrl) is held.</summary>
    public enum DragClick
    {
        /// <summary>The modifier isn't held: an ordinary click.</summary>
        NotADragClick,

        /// <summary>Drag what is under the cursor.</summary>
        Start,

        /// <summary>Let go of what the body drags, wherever the cursor is.</summary>
        Release,

        /// <summary>On the person the body drags: grip them tighter, if there is a tighter grip (<see cref="GrabRules.TryTighten"/>).</summary>
        Tighten,

        /// <summary>Nothing draggable under the cursor: the click is swallowed, not turned into a pickup or an open.</summary>
        Nothing,
    }

    /// <summary>What the server knows about a running drag each step, for <see cref="DragRules.EvaluateEnd"/>.</summary>
    public struct DragEndInputs
    {
        public bool Released;
        public bool TargetGone;
        public bool DraggerGone;
        /// <summary>False once the dragger is Downed, knocked down, Critical or dead.</summary>
        public bool DraggerCanAct;
        /// <summary>The break rule fired (<see cref="DragRules.TickBreak"/>).</summary>
        public bool Snagged;
        /// <summary>A standing body walked out of the drag (<see cref="DragRules.MayBreakFree"/>). Furniture never does.</summary>
        public bool TargetBrokeFree;
        public bool DraggerFloating;
        public bool TargetFloating;
    }

    /// <summary>
    /// Pure rules for dragging bodies and furniture (Documents/archive/plans/drag-and-zero-g.plan.md, Decisions 9, 12, 13, 22,
    /// 26, 86; feel numbers from owner question 4, first guesses for the hand test). Everything here is planar: the rope
    /// pulls along the deck and never lifts.
    /// </summary>
    public static class DragRules
    {
        /// <summary>
        /// How far (horizontally) the server lets a client's body be from what it starts dragging. Generous, because an
        /// object's pivot can sit well past the edge the player clicked, and the server's copy of the body lags.
        /// </summary>
        public const float MaxStartDistance = 3f;

        /// <summary>
        /// A dragged body trails this far behind the dragger: its hips just clear of the dragger's 0.25 m capsule (0.8 m until the
        /// owner found dragged things lagging up to two tiles behind, 2026-12-14: "needs to be closer to the hand").
        /// </summary>
        public const float BodyRestDistance = 0.65f;

        /// <summary>Furniture keeps the distance it was picked up at, up to this.</summary>
        public const float FurnitureMaxRestDistance = 1.5f;

        /// <summary>The drag snags when the dragger and the target are further apart than this ...</summary>
        public const float BreakDistance = 2.5f;

        /// <summary>... for this long.</summary>
        public const float BreakSeconds = 1f;

        /// <summary>
        /// An item on its short rope lets go sooner (owner, 2026-12-05: the character dragged the air too long behind a
        /// snagged item): when it lags this far past the rope's length ...
        /// </summary>
        public const float ItemBreakLag = 0.7f;

        /// <summary>... for this long.</summary>
        public const float ItemBreakSeconds = 0.3f;

        /// <summary>Half-angle of the cone in front of the dragger that the target's hips must be in to start.</summary>
        public const float StartConeDegrees = 60f;

        /// <summary>
        /// Within this planar distance (m) the start cone doesn't apply: the target is at your side, and turning a few
        /// degrees would otherwise make Drag come and go (owner hand test 2026-12-05, a locker beside the player).
        /// </summary>
        public const float StartConeFreeDistance = 1.2f;

        /// <summary>Hands on a body on its feet meet this high above the dragger's feet.</summary>
        public const float StandingGripHeight = 0.9f;

        /// <summary>A body on the floor is held this high: about as low as the dragger's arm hangs.</summary>
        public const float LyingGripHeight = 0.62f;

        /// <summary>A body on the floor is held this far from the dragger, toward it.</summary>
        public const float LyingGripReach = 0.36f;

        /// <summary>How far to the dragging hand's side the hands meet, so the arm passes beside the torso.</summary>
        public const float GripSideOffset = 0.17f;

        /// <summary>
        /// An item dragged by hand trails this far behind the dragger on its rope (the grip's reach and a little more), so
        /// the arm reaches toward it (owner, 2026-12-05: "make the hands actually reach the item"). It is a real rigidbody
        /// pulled along the floor by <see cref="ItemPullAcceleration"/>, not carried.
        /// </summary>
        public const float ItemHoldDistance = 0.4f;

        /// <summary>
        /// Metres a second a rope shortens: an item's to <see cref="ItemHoldDistance"/> from where it was picked up, furniture's to
        /// <see cref="FurnitureHoldDistance"/> and a body's to <see cref="BodyRestDistance"/>, from the start or once the dragger
        /// walks off after a placing.
        /// </summary>
        public const float ReelSpeed = 3f;

        /// <summary>
        /// Dragged furniture is reeled in until its near side is this far from the dragger's middle, m: the dragger's 0.25 m capsule
        /// and a hand's room, so it follows close behind (owner, 2026-12-14: it lagged up to two tiles behind).
        /// </summary>
        public const float FurnitureHoldGap = 0.45f;

        /// <summary>An item lying lower than this above the dragger's feet is reached for like a body on the floor, higher like a standing one.</summary>
        public const float ItemLowGripBelow = 0.76f;

        /// <summary>
        /// A taut rope pulls an item at the dragger's speed plus this many metres a second per metre it lags the tether (6 until
        /// 2026-12-14, with the two below: a snappier pull, owner).
        /// </summary>
        public const float ItemPullGain = 9f;

        /// <summary>The fastest a rope pulls an item along the floor, m/s.</summary>
        public const float ItemPullMaxSpeed = 6f;

        /// <summary>
        /// The item's planar velocity closes on the wanted one over about this long, seconds: about twice as fast as
        /// <see cref="ItemPullGain"/> closes the lag, so the pull doesn't overshoot.
        /// </summary>
        public const float ItemPullResponse = 0.05f;

        /// <summary>The hardest the rope pulls an item, m/s²: well over friction and a brush with a wall, and no shove.</summary>
        public const float ItemPullMaxAcceleration = 60f;

        /// <summary>
        /// A floor this much higher than a dragged item's underside, m, is still level with it. Tiles match to the millimetre;
        /// a floor tile stands 14 to 33 mm above bare plating or lattice, and an item is pulled up onto it.
        /// </summary>
        public const float LevelFloorTolerance = 0.035f;

        /// <summary>
        /// Whether a floor whose top is at <paramref name="floorTop"/> is one an item with its underside at
        /// <paramref name="underside"/> slides onto, so its side face mustn't stop the item (<c>DragContacts</c>). A wall, a
        /// crate or a real step is higher and does.
        /// </summary>
        public static bool IsLevelFloor(float floorTop, float underside) => floorTop <= underside + LevelFloorTolerance;

        /// <summary>The rope of an item dragged by hand after <paramref name="seconds"/>: it reels in to <see cref="ItemHoldDistance"/>.</summary>
        public static float ItemRestDistance(float current, float seconds) =>
            Mathf.MoveTowards(current, ItemHoldDistance, ReelSpeed * seconds);

        /// <summary>A rope after <paramref name="seconds"/> of reeling in to <paramref name="hold"/>: it shortens, never lengthens.</summary>
        public static float ReelIn(float rope, float hold, float seconds) =>
            rope > hold ? Mathf.MoveTowards(rope, hold, ReelSpeed * seconds) : rope;

        /// <summary>The fastest a rope pulls furniture along, m/s: a walk and the reeling in together, and a little to catch up.</summary>
        public const float FurnitureCatchUpSpeed = 5f;

        /// <summary>Held up this far behind where the rope would have it, m, a long piece squeezes through (<see cref="DeckSweep.Squeezing"/>) ...</summary>
        public const float SqueezeLag = 0.45f;

        /// <summary>... once it has been for this long, s: in a corner with room for it, it turns free sooner.</summary>
        public const float SqueezeSeconds = 0.25f;

        /// <summary>
        /// How far a box reaches from its object's pivot toward <paramref name="toward"/> on the deck, m: its support distance
        /// that way (<paramref name="centreOffset"/> from the pivot, half-size <paramref name="extents"/>, world axes). A dragger
        /// further than that along the line can't be inside it. Never below zero.
        /// </summary>
        public static float BoxReach(Vector3 centreOffset, Vector3 extents, Vector3 toward)
        {
            toward.y = 0f;
            if (toward.sqrMagnitude < 1e-8f)
            {
                return 0f;
            }

            toward.Normalize();
            float reach = (centreOffset.x * toward.x) + (centreOffset.z * toward.z)
                + (Mathf.Abs(toward.x) * extents.x) + (Mathf.Abs(toward.z) * extents.z);
            return Mathf.Max(0f, reach);
        }

        /// <summary>
        /// The rope furniture reels in to: its <paramref name="reach"/> toward the dragger (<see cref="BoxReach"/>) plus
        /// <see cref="FurnitureHoldGap"/>, so its near side ends just behind the dragger's hand and never inside them.
        /// </summary>
        public static float FurnitureHoldDistance(float reach) => reach + FurnitureHoldGap;

        /// <summary>
        /// The acceleration (m/s², planar, mass-free) a rope puts on a dragged item: none while it is slack
        /// (<paramref name="offset"/>, from the item to the rope's tether point, is zero), else toward the dragger's velocity
        /// plus <see cref="ItemPullGain"/> times the lag, as hard as <see cref="ItemPullMaxAcceleration"/>. Vertical motion is
        /// left to gravity and the floor, so the item slides, tumbles over what is in its way and falls off an edge.
        /// </summary>
        public static Vector3 ItemPullAcceleration(Vector3 draggerVelocity, Vector3 offset, Vector3 velocity)
        {
            offset.y = 0f;
            if (offset.sqrMagnitude < 0.000001f)
            {
                return Vector3.zero;
            }

            draggerVelocity.y = 0f;
            velocity.y = 0f;
            Vector3 wanted = Vector3.ClampMagnitude(draggerVelocity + (offset * ItemPullGain), ItemPullMaxSpeed);
            return Vector3.ClampMagnitude((wanted - velocity) / ItemPullResponse, ItemPullMaxAcceleration);
        }

        /// <summary>
        /// How far round from the way a dragged body on its feet faces the dragger may come before it turns after them,
        /// degrees: walking beside it leaves it be, walking round it brings it round.
        /// </summary>
        public const float PullTurnAngle = 75f;

        /// <summary>The same for a Downed body, measured from its head: much tighter, as an arm on the floor reaches little sideways.</summary>
        public const float DownedPullAngle = 25f;

        /// <summary>The same for a ragdoll, measured from its held end: looser, as the floor only lets it come round so fast.</summary>
        public const float LimpPullAngle = 45f;

        /// <summary>How quickly the body turns off what is past <see cref="PullTurnAngle"/>, per second.</summary>
        public const float PullTurnGain = 8f;

        /// <summary>The fastest a body on its controller turns after the pull, degrees per second.</summary>
        public const float PullTurnRate = 300f;

        /// <summary>
        /// The same asked of a ragdoll. It turns at about three quarters of this against the floor, enough to keep up with a
        /// walk round it.
        /// </summary>
        public const float LimpTurnRate = 330f;

        /// <summary>
        /// The yaw speed, degrees per second, a dragged body turns at: toward the dragger, by how much further than
        /// <paramref name="free"/> degrees its leading way (<paramref name="lead"/>: a standing body's front, a lying one's held
        /// end) points from <paramref name="toDragger"/>, no faster than <paramref name="maxRate"/>. Zero within the angle.
        /// </summary>
        public static float PullTurnSpeed(Vector3 lead, Vector3 toDragger, float free, float maxRate)
        {
            lead.y = 0f;
            toDragger.y = 0f;
            if (lead.sqrMagnitude < 0.0001f || toDragger.sqrMagnitude < 0.01f)
            {
                return 0f;
            }

            float angle = Vector3.SignedAngle(lead, toDragger, Vector3.up);
            float past = Mathf.Abs(angle) - free;
            return past <= 0f ? 0f : Mathf.Sign(angle) * Mathf.Min(past * PullTurnGain, maxRate);
        }

        /// <summary>Another limp limb takes over only once it is this much nearer the grip.</summary>
        public const float LimbSwitchMargin = 0.35f;

        /// <summary>
        /// The same for an arm the body holds out itself (standing or Downed): less than its shoulders are apart, so it offers
        /// the one on the dragger's side rather than reach across itself.
        /// </summary>
        public const float PosedSwitchMargin = 0.12f;

        /// <summary>An ankle is held only when it is this much nearer the grip than either wrist.</summary>
        public const float LegHoldPenalty = 0.2f;

        /// <summary>
        /// Where the dragger's hand and the dragged body's wrist meet: on the way to the body, beside the dragger on the
        /// dragging hand's side. On its feet, half way; on the floor, close to the dragger and low.
        /// </summary>
        public static Vector3 GripPoint(Vector3 draggerFeet, Vector3 draggerRight, Vector3 body, HandSide hand, bool lying)
        {
            Vector3 toward = body - draggerFeet;
            toward.y = 0f;
            float distance = toward.magnitude;
            Vector3 right = new Vector3(draggerRight.x, 0f, draggerRight.z).normalized;
            Vector3 side = right * (hand == HandSide.Left ? -1f : 1f);
            toward = distance > 0.01f ? toward / distance : side;
            float reach = lying ? Mathf.Min(LyingGripReach, distance) : distance * 0.5f;
            // Only the part of the side offset across the way to the body, so a body beside the dragger isn't pushed away.
            Vector3 across = side - (toward * Vector3.Dot(side, toward));
            return draggerFeet + (toward * reach) + (across * GripSideOffset)
                + (Vector3.up * (lying ? LyingGripHeight : StandingGripHeight));
        }

        /// <summary>
        /// Which of the dragged body's limbs is held: the one nearest the grip, from the first <paramref name="count"/> of
        /// <paramref name="distances"/> (left arm, right arm, left leg, right leg), a leg counting
        /// <see cref="LegHoldPenalty"/> further. <paramref name="current"/> (-1 for none yet) stays until another is
        /// <paramref name="margin"/> nearer.
        /// </summary>
        public static int ChooseLimb(float[] distances, int count, int current, float margin = LimbSwitchMargin)
        {
            int best = 0;
            float bestScore = float.MaxValue;
            for (int limb = 0; limb < count; limb++)
            {
                float score = distances[limb] + (limb >= 2 ? LegHoldPenalty : 0f) - (limb == current ? margin : 0f);
                if (score < bestScore)
                {
                    best = limb;
                    bestScore = score;
                }
            }

            return best;
        }

        /// <summary>
        /// Where the rope puts the target: on the line from the dragger to the target, <paramref name="restDistance"/>
        /// from the dragger, at the target's own height. A slack rope (target already closer) leaves it where it is, so
        /// the drag never pushes, and the target trails behind whatever way the dragger faces.
        /// </summary>
        public static Vector3 TetherPoint(Vector3 dragger, Vector3 target, float restDistance)
        {
            Vector3 planar = target - dragger;
            planar.y = 0f;
            float distance = planar.magnitude;
            if (distance <= restDistance || distance < 0.0001f)
            {
                return target;
            }

            Vector3 point = dragger + planar * (restDistance / distance);
            point.y = target.y;
            return point;
        }

        /// <summary>The rope length for a new drag; <paramref name="startDistance"/> is planar.</summary>
        public static float RestDistance(bool isBody, float startDistance) =>
            isBody ? BodyRestDistance : Mathf.Min(startDistance, FurnitureMaxRestDistance);

        /// <summary>
        /// Advances the break timer by <paramref name="seconds"/> at the current planar dragger-to-target
        /// <paramref name="distance"/>. Coming back within <paramref name="limit"/> (<see cref="BreakDistance"/> by default)
        /// resets it. True once it has been past it for <paramref name="limitSeconds"/> (<see cref="BreakSeconds"/>), which
        /// is how an item snags (<see cref="ItemBreakLag"/>, <see cref="ItemBreakSeconds"/>).
        /// </summary>
        public static bool TickBreak(ref float overSeconds, float distance, float seconds, float limit = BreakDistance,
            float limitSeconds = BreakSeconds)
        {
            if (distance <= limit)
            {
                overSeconds = 0f;
                return false;
            }

            overSeconds += seconds;
            return overSeconds >= limitSeconds;
        }

        /// <summary>
        /// The dragger is on its feet with a hand to drag with: a knockdown, handcuffs, being held itself or being shut away (a
        /// locker) end what it drags.
        /// </summary>
        public static bool CanDraggerAct(Transform dragger) =>
            (!dragger.TryGetComponent(out Ragdoll body) || body.Presentation == BodyPresentationState.Locomotion)
            && !BodyGrab.HandsBound(dragger) && !StowRegistry.IsHidden(dragger.gameObject);

        /// <summary>
        /// Any body can be dragged, standing, SSD, Downed, Critical or dead (Decision 86, owner 2026-11-30). A standing
        /// body whose player moves walks out of it (SS14: the pullee's move input ends the pull); one nobody drives (SSD,
        /// networking.md §2) never moves and stays dragged. Downed holds still on the rope (Decision 14), and Critical,
        /// dead and knocked-down bodies can't move at all. <paramref name="presentation"/> is the body's
        /// <c>Ragdoll.Presentation</c>; <paramref name="healthIntent"/> is what health wants it to be
        /// (<c>BodyPresentationIntent.FromSnapshot</c>), so a body health has just Downed doesn't slip out on its way down.
        /// One still <paramref name="gettingUp"/> (<c>Ragdoll.IsGettingUp</c>), whose presentation already says it stands, is
        /// dragged along until it does.
        /// </summary>
        public static bool MayBreakFree(BodyPresentationState presentation, BodyPresentationState healthIntent, bool gettingUp, bool moving) =>
            moving && !gettingUp && presentation == BodyPresentationState.Locomotion && healthIntent == BodyPresentationState.Locomotion;

        /// <summary>
        /// Whether <paramref name="target"/> (the hips) lies within <see cref="StartConeDegrees"/> of the dragger's
        /// facing, measured on the deck plane: hips on the floor sit well below the dragger's pivot. Anything within
        /// <see cref="StartConeFreeDistance"/> counts whichever way the dragger faces.
        /// </summary>
        public static bool IsInDragCone(Vector3 dragger, Vector3 forward, Vector3 target)
        {
            Vector3 toTarget = target - dragger;
            toTarget.y = 0f;
            forward.y = 0f;
            if (toTarget.sqrMagnitude < StartConeFreeDistance * StartConeFreeDistance)
            {
                // Underfoot or at your side: there's no direction to be out of.
                return true;
            }

            if (forward.sqrMagnitude < 0.0001f)
            {
                return false;
            }

            return Vector3.Angle(forward, toTarget) <= StartConeDegrees;
        }

        /// <summary>
        /// Whether a target's menu shows the drag entry for this source: start on a draggable target nobody drags, let go
        /// of your own drag, and nothing otherwise (no greyed entry), so someone else's drag offers nothing.
        /// </summary>
        public static DragOffer Offer(bool dragged, bool draggedBySource, bool targetDraggable)
        {
            if (dragged)
            {
                return draggedBySource ? DragOffer.Release : DragOffer.None;
            }

            return targetDraggable ? DragOffer.Start : DragOffer.None;
        }

        /// <summary>The hand that holds the rope is busy until you let go (Decision 10).</summary>
        public static bool IsHandReservedByDrag(bool dragging, HandSide dragHand, HandSide hand) =>
            dragging && dragHand == hand;

        /// <summary>The first end rule that applies, in a fixed order, or <see cref="DragEndReason.None"/> (Decision 13).</summary>
        public static DragEndReason EvaluateEnd(in DragEndInputs inputs)
        {
            if (inputs.Released)
            {
                return DragEndReason.Released;
            }

            if (inputs.TargetGone || inputs.DraggerGone)
            {
                return DragEndReason.Despawned;
            }

            if (!inputs.DraggerCanAct)
            {
                return DragEndReason.DraggerDown;
            }

            if (inputs.Snagged)
            {
                return DragEndReason.Snagged;
            }

            if (inputs.TargetBrokeFree)
            {
                return DragEndReason.BrokeFree;
            }

            if (inputs.DraggerFloating || inputs.TargetFloating)
            {
                return DragEndReason.Floating;
            }

            return DragEndReason.None;
        }

        /// <summary>
        /// How fast a dragged body may catch up with the tether, m/s: well over a 1.5 m/s walk, so it closes a gap quickly (2.5
        /// until 2026-12-14, owner: "the target should be more snappy").
        /// </summary>
        public const float CatchUpSpeed = 3.5f;

        /// <summary>
        /// One frame of a character-controller body (Downed) following the tether: planar, at most
        /// <paramref name="maxSpeed"/>, never past the tether.
        /// </summary>
        public static Vector3 MoverStep(Vector3 position, Vector3 tether, float maxSpeed, float seconds)
        {
            Vector3 toTether = tether - position;
            toTether.y = 0f;
            return Vector3.ClampMagnitude(toTether, maxSpeed * seconds);
        }

        /// <summary>
        /// The velocity a taut rope asks of a ragdoll (Critical or dead): planar, toward the tether, capped at
        /// <paramref name="maxSpeed"/>. False on a slack rope, which leaves the body to its own physics.
        /// </summary>
        public static bool TryGetRagdollPullVelocity(Vector3 hips, Vector3 tether, float maxSpeed, out Vector3 velocity)
        {
            Vector3 toTether = tether - hips;
            toTether.y = 0f;
            if (toTether.sqrMagnitude < 0.0025f)
            {
                velocity = Vector3.zero;
                return false;
            }

            velocity = Vector3.ClampMagnitude(toTether * RagdollPullGain, maxSpeed);
            return true;
        }

        /// <summary>Metres per second of pull per metre the hips lie off the tether.</summary>
        public const float RagdollPullGain = 8f;

        /// <summary>
        /// Furniture passes over what reaches no higher than this above the deck, m: a walker's step (the body's
        /// <c>CharacterController.stepOffset</c>), so it goes where its dragger walked. Connector ports, pumps, valves, filters.
        /// </summary>
        public const float StepOverHeight = 0.3f;

        /// <summary>A swept furniture move stops this far short of what it hit.</summary>
        public const float SweepSkin = 0.02f;

        /// <summary>
        /// What is left of a furniture move after its sweep stopped <paramref name="moved"/> into <paramref name="delta"/>, turned
        /// along the surface it hit (<paramref name="hitNormal"/>), so furniture pulled at an angle slides round a door frame instead
        /// of stopping dead on it, falling behind and snagging (2026-12-14). Planar; zero when there is nothing left or the surface
        /// faces the move head on.
        /// </summary>
        public static Vector3 SlideRemainder(Vector3 delta, Vector3 moved, Vector3 hitNormal)
        {
            Vector3 rest = delta - moved;
            rest.y = 0f;
            hitNormal.y = 0f;
            if (rest.sqrMagnitude < 1e-8f || hitNormal.sqrMagnitude < 1e-8f)
            {
                return Vector3.zero;
            }

            hitNormal.Normalize();
            float into = Vector3.Dot(rest, hitNormal);
            if (into < 0f)
            {
                rest -= hitNormal * into;
            }

            return rest.sqrMagnitude < 1e-8f ? Vector3.zero : rest;
        }

        /// <summary>
        /// The planar move a dragged piece of furniture makes this step: all of <paramref name="delta"/>, or up to
        /// <see cref="SweepSkin"/> short of the first thing its collider's sweep hit. Never backwards.
        /// </summary>
        public static Vector3 SweptStep(Vector3 delta, bool hit, float hitDistance)
        {
            delta.y = 0f;
            if (!hit)
            {
                return delta;
            }

            float length = delta.magnitude;
            if (length < 0.0001f)
            {
                return Vector3.zero;
            }

            return delta * (Mathf.Clamp(hitDistance - SweepSkin, 0f, length) / length);
        }

        /// <summary>
        /// Below this share of its length across the deck, the way out of an overlap points up or down: the thing lies under or
        /// over the swept box, and never stops a move across the deck (<see cref="OverlapStopsMove"/>). Squared: half the length.
        /// </summary>
        public const float OverlapAcrossShareSquared = 0.25f;

        /// <summary>A move this close to square to the way out of an overlap (cosine) runs along it, not into it.</summary>
        public const float OverlapAlongTolerance = 0.01f;

        /// <summary>
        /// Whether a furniture move <paramref name="delta"/> goes further into something its swept box already overlaps, so it
        /// stops there (<see cref="DeckSweep"/>): out of the overlap and along it are free. A cast reports what it starts inside
        /// at no distance, and skipping that let an office chair pass right under a table once a sitter had rolled it a few
        /// centimetres in (owner, 2026-12-16). <paramref name="away"/> points from the thing to the box's middle;
        /// <paramref name="normal"/> is its planar way out, which the slide turns the rest of the move along.
        /// </summary>
        public static bool OverlapStopsMove(Vector3 delta, Vector3 away, out Vector3 normal)
        {
            normal = new Vector3(away.x, 0f, away.z);
            delta.y = 0f;
            if (delta.sqrMagnitude < 1e-8f || normal.sqrMagnitude < 1e-8f
                || normal.sqrMagnitude < OverlapAcrossShareSquared * away.sqrMagnitude)
            {
                normal = Vector3.zero;
                return false;
            }

            normal.Normalize();
            return Vector3.Dot(delta.normalized, normal) < -OverlapAlongTolerance;
        }

        /// <summary>Whether <paramref name="target"/> lies within <see cref="MaxStartDistance"/> of <paramref name="dragger"/> on the deck plane.</summary>
        public static bool IsWithinStartDistance(Vector3 dragger, Vector3 target)
        {
            Vector3 offset = target - dragger;
            offset.y = 0f;
            return offset.sqrMagnitude <= MaxStartDistance * MaxStartDistance;
        }

        /// <summary>
        /// Whether a loose item can be taken on a rope: it lies in no hand or container, isn't fixed in place (a planted
        /// charge, a frozen disposal capsule: the server knows, a client can't tell) and nobody else drags it.
        /// </summary>
        public static bool MayDragItem(bool loose, bool fixedInPlace, bool draggedByAnother) =>
            loose && !fixedInPlace && !draggedByAnother;

        /// <summary>
        /// What a primary click does with the drag modifier held: nothing special without it; else, if the body drags
        /// something already (one drag per body), tighten the grip when the click is on the person it drags
        /// (<paramref name="onDraggedPerson"/>, main-hud.md §7) and let go anywhere else; else start the drag the cursor's
        /// target offers, else do nothing at all.
        /// </summary>
        public static DragClick ClassifyClick(bool modifierHeld, bool draggingNow, bool targetOffersDrag, bool onDraggedPerson = false)
        {
            if (!modifierHeld)
            {
                return DragClick.NotADragClick;
            }

            if (draggingNow)
            {
                return onDraggedPerson ? DragClick.Tighten : DragClick.Release;
            }

            return targetOffersDrag ? DragClick.Start : DragClick.Nothing;
        }
    }
}
