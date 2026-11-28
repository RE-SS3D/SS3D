using System.Collections.Generic;
using Coimbra;
using SS3D.Systems.Entities.Data;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// Throws in the viewer (Phase 3): both throws played on both bodies the way the game plays them. The body turns to
    /// the target when it stands or strafes (<c>HumanoidController.HoldFacing</c>), and walking in Peaceful the torso twists
    /// toward it instead. The twin's Upper Body layer comes up for the throw (<c>AnimationOrchestrator.BeginThrow</c>) and its
    /// torso twists as <c>HumanoidIkController</c> twists it. The thrown item leaves each hand at its release and flies to
    /// the target, and the viewer reports where each hand let go against the game's release point.
    /// </summary>
    public sealed partial class ProceduralAnimationViewer
    {
        /// <summary><c>AnimationOrchestrator.ThrowLayerWeightLerp</c>: the Upper Body layer's rate around a throw.</summary>
        private const float ThrowLayerWeightLerp = 12f;
        /// <summary><c>AnimationOrchestrator._upperBodyWeightLerp</c> on the Human.</summary>
        private const float UpperBodyWeightLerp = 6f;
        /// <summary><c>CombatInteractionNetwork</c>: a throw holds the facing until this long after the release.</summary>
        private const float ThrowFacingHoldAfterRelease = 0.15f;
        // HumanoidIkController's throw twist (its defaults on the Human); the twin has no IK controller in the viewer.
        private const float TwinThrowMaxTwist = 70f;
        private const float TwinThrowTwistSpineShare = 0.4f;
        private const float TwinThrowTwistBlendRate = 8f;
        private const float TwinThrowTwistSmoothing = 14f;
        /// <summary>Without an aim point a throw lands this far ahead of the feet, metres.</summary>
        private const float DefaultThrowDistance = 4f;
        /// <summary>A landed item lies this long before it goes.</summary>
        private const float LandedItemSeconds = 1f;

        [Tooltip("Thrown when the throwing hand is empty (Peaceful, fists). The game throws whatever the hand holds.")]
        [SerializeField] private GameObject _throwable;

        private Vector3 _throwTargetLane;
        /// <summary>The yaw the twin's torso twists toward: the last throw's or interaction's, from the feet to its target.</summary>
        private float _twistYaw;
        private bool _throwLeftHand;
        private bool _throwUsesWeapon;
        private float _throwRestoreAt = float.NegativeInfinity;
        private GameObject _proceduralThrown;
        private GameObject _twinThrown;
        private int _throwSequence;
        private int _twinThrowState;
        private float _throwLength;
        private float _throwRelease;
        private bool _proceduralReleasePending;
        private bool _twinReleasePending;
        private Vector3 _proceduralLastHand;
        private Vector3 _twinLastHand;
        private float _proceduralLastTime = float.NaN;
        private float _twinLastTime = float.NaN;
        private GameObject _proceduralWeaponCopy;
        private GameObject _twinWeaponCopy;
        private float _twinThrowLayerUntil = float.NegativeInfinity;
        private float _twinThrowTwistBlend;
        private float _twinThrowTwistApplied;
        private Transform _twinSpine;
        private Transform _twinChest;
        private readonly List<ThrownItem> _thrownItems = new();
        private string _releaseProcedural;
        private string _releaseTwin;

        /// <summary>Throws play in every stance: the held item, or <see cref="_throwable"/> from an empty hand.</summary>
        public bool CanThrow => _proceduralAnimator != null && _proceduralAnimator.Rig != null && !CapturingActions && !FullBodyInteractionPlaying
            && !Staggered;

        /// <summary>What a throw throws now: the held item, else the viewer's throwable.</summary>
        public GameObject ThrownItemPrefab => Weapon != null ? Weapon : _throwable;

        /// <summary>
        /// Where the procedural hand let go of the last throw, relative to its feet along the throw: x to the right, y up,
        /// z toward the target. NaN before the first release.
        /// </summary>
        public Vector3 ReleaseHandProcedural { get; private set; } = new(float.NaN, float.NaN, float.NaN);

        /// <summary>The same for the twin's hand.</summary>
        public Vector3 ReleaseHandTwin { get; private set; } = new(float.NaN, float.NaN, float.NaN);

        /// <summary>The game's release point for the last throw in the same frame (<see cref="ThrowRules.ReleasePoint"/>).</summary>
        public Vector3 ReleasePointGame => new(_throwLeftHand ? -ThrowRules.ReleaseSide : ThrowRules.ReleaseSide, ThrowRules.ReleaseHeight, ThrowRules.ReleaseForward);

        /// <summary>
        /// Throws on both bodies: <paramref name="variant"/>, or the one the game picks for the item (the grenade lob for a
        /// timed charge, else overhand). Lands on the aim point, or ahead of the feet without one.
        /// </summary>
        public void Throw(int variant = -1)
        {
            ThrowAt(ThrowTargetLane(), variant);
        }

        /// <summary>As <see cref="Throw"/>, landing on <paramref name="targetLane"/> (lane space: the same point in each lane).</summary>
        public void ThrowAt(Vector3 targetLane, int variant = -1)
        {
            GameObject item = ThrownItemPrefab;
            if (!CanThrow)
            {
                return;
            }

            if (variant < 0)
            {
                variant = ThrowVariantFor(item);
            }

            if (!ThrowAnimation.TryGetClip(variant, out ThrowAnimation.Clip clip))
            {
                return;
            }

            DropUnreleasedThrow();
            _throwLeftHand = _weaponInLeftHand;
            _throwTargetLane = targetLane;
            Vector3 heading = _throwTargetLane - _driver.Position;
            heading.y = 0f;
            _twistYaw = heading.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(heading).eulerAngles.y : _driver.Yaw;
            // As CombatInteractionNetwork.TryThrowAt: standing (or in combat, whose legs strafe) the body turns to the
            // target until just after the release; walking in Peaceful the legs keep the walk and the torso twists.
            if (heading.sqrMagnitude > 0.0001f && (!_driver.HasMovementInput || ModeOf(_stance).IsCombat()))
            {
                _driver.HoldFacing(_twistYaw, clip.ReleaseSeconds + ThrowFacingHoldAfterRelease);
            }

            TakeThrownItem(item);
            _actionKind = ProceduralAction.Throw;
            _actionVariant = (byte)variant;
            _actionWindup = 0f;
            _actionSequence++;
            _throwSequence = _actionSequence;
            _twinThrowState = Animator.StringToHash(clip.StateName);
            _throwLength = clip.LengthSeconds;
            _throwRelease = clip.ReleaseSeconds;
            _proceduralReleasePending = true;
            _twinReleasePending = _twin.activeSelf;
            _proceduralLastTime = float.NaN;
            _twinLastTime = float.NaN;
            _throwRestoreAt = Time.time + ThrowAnimation.PlaySeconds(variant);
            PlayTwinThrow(variant, clip);
        }

        /// <summary>As <c>CombatInteractionNetwork.ChooseThrowVariant</c>: the grenade lob for items that ask for it.</summary>
        private static int ThrowVariantFor(GameObject item)
        {
            if (item != null)
            {
                foreach (IThrowReleaseHandler handler in item.GetComponents<IThrowReleaseHandler>())
                {
                    if (handler.UsesGrenadeThrow)
                    {
                        return ThrowAnimation.Grenade;
                    }
                }
            }

            return ThrowAnimation.Overhand;
        }

        /// <summary>The aim point, or a point on the floor ahead of the feet, lane space.</summary>
        private Vector3 ThrowTargetLane()
        {
            if (_hasAim)
            {
                return _aimLane;
            }

            return _driver.Position + (Quaternion.Euler(0f, _driver.Yaw, 0f) * Vector3.forward * DefaultThrowDistance);
        }

        /// <summary>The item each throwing hand lets go of: the held weapon's copies, or a throwable put in the empty hands.</summary>
        private void TakeThrownItem(GameObject item)
        {
            _throwUsesWeapon = Weapon != null;
            if (_throwUsesWeapon)
            {
                _proceduralThrown = _proceduralWeaponCopy;
                _twinThrown = _twinWeaponCopy;
                return;
            }

            if (item == null)
            {
                return;
            }

            ProceduralRig rig = _proceduralAnimator.Rig;
            Transform proceduralHold = _throwLeftHand ? rig.HoldLeft : rig.HoldRight;
            if (proceduralHold != null)
            {
                _proceduralThrown = ViewerHeldItem.Attach(item, proceduralHold, _throwLeftHand, out _);
            }

            Transform twinHold = FindDeep(_twin.transform, _throwLeftHand ? HumanoidBoneNames.HoldLeft : HumanoidBoneNames.HoldRight);
            if (twinHold != null && _twin.activeSelf)
            {
                _twinThrown = ViewerHeldItem.Attach(item, twinHold, _throwLeftHand, out _);
            }
        }

        /// <summary>A throw cut short before its release (by another action): its item stays in the hand, or goes if it was only lent.</summary>
        private void DropUnreleasedThrow()
        {
            if (!_throwUsesWeapon)
            {
                if (_proceduralThrown != null)
                {
                    _proceduralThrown.Dispose(true);
                }

                if (_twinThrown != null)
                {
                    _twinThrown.Dispose(true);
                }
            }

            _proceduralThrown = null;
            _twinThrown = null;
            _proceduralReleasePending = false;
            _twinReleasePending = false;
        }

        /// <summary>As <c>AnimationOrchestrator.PlayAttackTrigger</c> for a throw: the variant, the layer held up, then the trigger.</summary>
        private void PlayTwinThrow(int variant, ThrowAnimation.Clip clip)
        {
            if (_twinAnimator == null || !_twin.activeSelf)
            {
                return;
            }

            SetTwinInt(Animations.Humanoid.AttackVariant, variant);
            _twinThrowLayerUntil = Time.time + ThrowAnimation.PlaySeconds(variant);
            _twinAnimator.ResetTrigger(Animations.Humanoid.Throw);
            _twinAnimator.SetTrigger(Animations.Humanoid.Throw);
            TimeTwinAction(Animator.StringToHash(clip.StateName), clip.ReleaseSeconds / clip.LengthSeconds);
        }

        /// <summary>Before the held items are rebuilt: moves the flying items, and puts the thrown item back once the throw is over.</summary>
        private void TickThrows()
        {
            float now = Time.time;
            for (int i = _thrownItems.Count - 1; i >= 0; i--)
            {
                ThrownItem thrown = _thrownItems[i];
                if (thrown.Item == null)
                {
                    _thrownItems.RemoveAt(i);
                    continue;
                }

                float t = Mathf.Min(now - thrown.Start, thrown.Flight);
                thrown.Item.transform.position = thrown.Origin + (thrown.Velocity * t) + (0.5f * t * t * Physics.gravity);
                if (now - thrown.Start > thrown.Flight + LandedItemSeconds)
                {
                    thrown.Item.Dispose(true);
                    _thrownItems.RemoveAt(i);
                }
            }

            // Negative infinity: no throw waits to put its item back.
            if (!float.IsNegativeInfinity(_throwRestoreAt) && now >= _throwRestoreAt)
            {
                _throwRestoreAt = float.NegativeInfinity;
                DropUnreleasedThrow();
                // The hands hold the stance's item again (the game would hold the next item, or nothing).
                _heldDirty = true;
            }
        }

        /// <summary>
        /// After both bodies are posed: twists the twin's torso, then lets go of each thrown item at its body's release, and
        /// notes where each hand was at the exact release time (between the frames around it: the hand moves fast there).
        /// </summary>
        private void TrackThrows()
        {
            TwistTwin();
            ProceduralRig rig = _proceduralAnimator.Rig;
            if (_proceduralReleasePending && _proceduralAnimator.ActionSequence == _throwSequence && _proceduralAnimator.ActionName != null)
            {
                Vector3 hand = HandAlongThrow(_procedural.transform, _throwLeftHand ? rig.HoldLeft : rig.HoldRight, ProceduralLaneX);
                float time = _proceduralAnimator.ActionTime;
                if (!float.IsNegativeInfinity(_proceduralAnimator.ActionMarkTime))
                {
                    _proceduralReleasePending = false;
                    ReleaseHandProcedural = AtRelease(_proceduralLastHand, _proceduralLastTime, hand, time);
                    _releaseProcedural = DescribeRelease("Procedural", ReleaseHandProcedural);
                    LetGo(ref _proceduralThrown, ProceduralLaneX, true);
                }
                else
                {
                    _proceduralLastHand = hand;
                    _proceduralLastTime = time;
                }
            }

            if (_twinReleasePending && TryGetTwinThrowTime(out float twinTime))
            {
                Transform hold = FindDeep(_twin.transform, _throwLeftHand ? HumanoidBoneNames.HoldLeft : HumanoidBoneNames.HoldRight);
                Vector3 hand = HandAlongThrow(_twin.transform, hold, TwinLaneX);
                if (twinTime >= _throwRelease)
                {
                    _twinReleasePending = false;
                    ReleaseHandTwin = AtRelease(_twinLastHand, _twinLastTime, hand, twinTime);
                    _releaseTwin = DescribeRelease("Twin", ReleaseHandTwin);
                    LetGo(ref _twinThrown, TwinLaneX, false);
                }
                else
                {
                    _twinLastHand = hand;
                    _twinLastTime = twinTime;
                }
            }
        }

        /// <summary>The twin's throw state's time, seconds, while it plays (or is being entered).</summary>
        private bool TryGetTwinThrowTime(out float time)
        {
            return TryGetTwinStateTime(UpperBodyLayer, _twinThrowState, _throwLength, out time);
        }

        /// <summary>The hand between the frame before the release and this one, at the release time.</summary>
        private Vector3 AtRelease(Vector3 lastHand, float lastTime, Vector3 hand, float time)
        {
            return AtMark(lastHand, lastTime, hand, time, _throwRelease);
        }

        /// <summary>A hand's hold point relative to the body's feet along the throw: x to the right, y up, z toward the target.</summary>
        private Vector3 HandAlongThrow(Transform body, Transform hold, float laneX)
        {
            Vector3 feet = body.position;
            Vector3 heading = _throwTargetLane + LaneOffset(laneX) - feet;
            heading.y = 0f;
            heading = heading.sqrMagnitude > 0.0001f ? heading.normalized : body.forward;
            Vector3 right = Vector3.Cross(Vector3.up, heading);
            Vector3 hand = hold != null ? hold.position - feet : Vector3.zero;
            return new Vector3(Vector3.Dot(hand, right), hand.y, Vector3.Dot(hand, heading));
        }

        /// <summary>
        /// Lets go of a thrown copy: it flies from where it is to the target in its lane as the game launches it
        /// (<see cref="ThrowRules.LaunchVelocity"/>).
        /// </summary>
        private void LetGo(ref GameObject thrown, float laneX, bool procedural)
        {
            GameObject item = thrown;
            thrown = null;
            if (item == null)
            {
                return;
            }

            Vector3 target = _throwTargetLane + LaneOffset(laneX);

            if (_throwUsesWeapon)
            {
                // The held copy is the weapon itself: it leaves the hand and the body's grips on it go.
                _heldCopies.Remove(item);
                if (procedural)
                {
                    _proceduralMuzzle = null;
                    _proceduralStrikePoint = null;
                    _proceduralWeaponCopy = null;
                    ClearHeldGrip();
                }
                else
                {
                    _twinStrikePoint = null;
                    _twinWeaponCopy = null;
                }
            }

            item.transform.SetParent(transform, true);
            Vector3 origin = item.transform.position;
            float flight = ThrowRules.FlightSeconds(origin, target);
            _thrownItems.Add(new ThrownItem
            {
                Item = item,
                Origin = origin,
                Velocity = ThrowRules.LaunchVelocity(origin, target, Physics.gravity, flight),
                Flight = flight,
                Start = Time.time,
            });
        }

        private string DescribeRelease(string body, Vector3 hand)
        {
            Vector3 game = ReleasePointGame;
            return $"{body} hand let go {hand.x:+0.00;-0.00} right, {hand.y:F2} up, {hand.z:+0.00;-0.00} ahead: "
                + $"{Vector3.Distance(hand, game) * 100f:F0} cm from the game's release point";
        }

        /// <summary>
        /// As <c>HumanoidIkController.ApplyThrowTwist</c> on the twin: while its Upper Body plays a throw or a reach, the spine
        /// and chest turn toward its yaw by whatever the body's facing leaves, up to 70°.
        /// </summary>
        private void TwistTwin()
        {
            if (_twinAnimator == null || !_twin.activeSelf || _twinAnimator.layerCount <= UpperBodyLayer)
            {
                return;
            }

            if (_twinSpine == null)
            {
                _twinSpine = FindDeep(_twin.transform, HumanoidBoneNames.Spine);
                _twinChest = FindDeep(_twin.transform, HumanoidBoneNames.Chest);
            }

            bool throwing = IsTwinUpperBodyIn(TwistStateHashes);
            _twinThrowTwistBlend = Mathf.MoveTowards(_twinThrowTwistBlend, throwing ? 1f : 0f, Time.deltaTime * TwinThrowTwistBlendRate);
            if (_twinThrowTwistBlend <= 0.001f || _twinSpine == null || _twinChest == null)
            {
                _twinThrowTwistApplied = 0f;
                return;
            }

            float target = ProceduralHumanoidAnimator.ThrowTwistTarget(_twin.transform.eulerAngles.y, _twistYaw, TwinThrowMaxTwist, _twinThrowTwistBlend);
            _twinThrowTwistApplied = Mathf.Lerp(_twinThrowTwistApplied, target, 1f - Mathf.Exp(-TwinThrowTwistSmoothing * Time.deltaTime));
            _twinSpine.rotation = Quaternion.AngleAxis(_twinThrowTwistApplied * TwinThrowTwistSpineShare, Vector3.up) * _twinSpine.rotation;
            _twinChest.rotation = Quaternion.AngleAxis(_twinThrowTwistApplied * (1f - TwinThrowTwistSpineShare), Vector3.up) * _twinChest.rotation;
        }

        /// <summary>The twin's throw twist this frame, degrees.</summary>
        public float TwinThrowTwist => _twinThrowTwistApplied;

        private bool IsTwinUpperBodyIn(int[] stateHashes)
        {
            int current = _twinAnimator.GetCurrentAnimatorStateInfo(UpperBodyLayer).shortNameHash;
            int next = _twinAnimator.IsInTransition(UpperBodyLayer) ? _twinAnimator.GetNextAnimatorStateInfo(UpperBodyLayer).shortNameHash : 0;
            return System.Array.IndexOf(stateHashes, current) >= 0 || System.Array.IndexOf(stateHashes, next) >= 0;
        }

        private void DrawThrows()
        {
            GameObject item = ThrownItemPrefab;
            GUI.enabled = CanThrow && !CheckingTiming;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Throw (T)"))
            {
                Throw();
            }

            for (int variant = 0; variant < ThrowAnimation.Variants.Length; variant++)
            {
                if (GUILayout.Button(ThrowNames[variant]))
                {
                    Throw(variant);
                }
            }

            GUILayout.EndHorizontal();
            GUI.enabled = true;
            string what = item != null ? item.name : "nothing (no throwable on the viewer)";
            GUILayout.Label($"Throws {what} {(_hasAim ? "at the aim point" : $"{DefaultThrowDistance:F0} m ahead")}.", SmallLabel());
            if (!string.IsNullOrEmpty(_releaseProcedural))
            {
                GUILayout.Label(_releaseProcedural, SmallLabel());
            }

            if (!string.IsNullOrEmpty(_releaseTwin))
            {
                GUILayout.Label(_releaseTwin, SmallLabel());
            }
        }

        private static readonly string[] ThrowNames = { "Overhand", "Grenade" };

        private sealed class ThrownItem
        {
            public GameObject Item;
            public Vector3 Origin;
            public Vector3 Velocity;
            public float Flight;
            public float Start;
        }
    }
}
