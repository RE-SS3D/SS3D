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
    /// torso twists as <c>HumanoidIkController</c> twists it (<see cref="ViewerTwinTwist"/>). The thrown item leaves each hand at its release and flies to
    /// the target, and the viewer reports where each hand let go against the game's release point.
    /// </summary>
    public sealed class ViewerThrows
    {
        /// <summary><c>CombatInteractionNetwork</c>: a throw holds the facing until this long after the release.</summary>
        private const float ThrowFacingHoldAfterRelease = 0.15f;
        /// <summary>Without an aim point a throw lands this far ahead of the feet, metres.</summary>
        private const float DefaultThrowDistance = 4f;
        /// <summary>A landed item lies this long before it goes.</summary>
        private const float LandedItemSeconds = 1f;
        private static readonly string[] ThrowNames = { "Overhand", "Grenade" };

        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerThrows(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        private Vector3 _throwTargetLane;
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
        private float _twinThrowLayerUntil = float.NegativeInfinity;
        private readonly List<ThrownItem> _thrownItems = new();
        private string _releaseProcedural;
        private string _releaseTwin;

        /// <summary>The last throw's target, lane space.</summary>
        internal Vector3 TargetLane => _throwTargetLane;

        /// <summary>A throw is under way: its item is not back in the hand yet.</summary>
        internal bool InProgress => !float.IsNegativeInfinity(_throwRestoreAt);

        /// <summary>Until when a throw holds the twin's Upper Body layer up.</summary>
        internal float TwinLayerUntil => _twinThrowLayerUntil;

        internal void ResetTwin()
        {
            _twinThrowLayerUntil = float.NegativeInfinity;
        }

        /// <summary>Throws play in every stance: the held item, or the viewer's throwable from an empty hand.</summary>
        public bool CanThrow => _viewer.ProceduralAnimator != null && _viewer.ProceduralAnimator.Rig != null && !_viewer.ActionCapture.IsCapturing && !_viewer.Interactions.FullBodyInteractionPlaying
            && !_viewer.Hits.Staggered;

        /// <summary>The item a Peaceful throw lets go of instead of the viewer's throwable: what the Item holds mode has in the hands.</summary>
        internal GameObject HeldInHands { get; set; }

        /// <summary>What a throw throws now: the held item, else what the Item holds mode holds, else the viewer's throwable.</summary>
        public GameObject ThrownItemPrefab => _viewer.Loadout.Weapon != null ? _viewer.Loadout.Weapon : HeldInHands != null ? HeldInHands : _viewer.Throwable;

        /// <summary>The hand that threw last (or throws next) is the left.</summary>
        internal bool ThrowingLeft => _throwLeftHand;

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
            _throwLeftHand = _viewer.Loadout.WeaponInLeftHand;
            _throwTargetLane = targetLane;
            Vector3 heading = _throwTargetLane - _viewer.Driver.Position;
            heading.y = 0f;
            _viewer.TwinTwist.Yaw = heading.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(heading).eulerAngles.y : _viewer.Driver.Yaw;
            // As CombatInteractionNetwork.TryThrowAt: standing (or in combat, whose legs strafe) the body turns to the
            // target until just after the release; walking in Peaceful the legs keep the walk and the torso twists.
            if (heading.sqrMagnitude > 0.0001f && (!_viewer.Driver.HasMovementInput || ViewerScene.ModeOf(_viewer.Stance).IsCombat()))
            {
                _viewer.Driver.HoldFacing(_viewer.TwinTwist.Yaw, clip.ReleaseSeconds + ThrowFacingHoldAfterRelease);
            }

            TakeThrownItem(item);
            _throwSequence = _viewer.Actions.Begin(ProceduralAction.Throw, (byte)variant, 0f);
            _twinThrowState = Animator.StringToHash(clip.StateName);
            _throwLength = clip.LengthSeconds;
            _throwRelease = clip.ReleaseSeconds;
            _proceduralReleasePending = true;
            _twinReleasePending = _viewer.Twin.Body.activeSelf;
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
            if (_viewer.Aim.HasAim)
            {
                return _viewer.Aim.LanePoint;
            }

            return _viewer.Driver.Position + (Quaternion.Euler(0f, _viewer.Driver.Yaw, 0f) * Vector3.forward * DefaultThrowDistance);
        }

        /// <summary>The item each throwing hand lets go of: the held weapon's copies, or a throwable put in the empty hands.</summary>
        private void TakeThrownItem(GameObject item)
        {
            _throwUsesWeapon = _viewer.Loadout.Weapon != null;
            if (_throwUsesWeapon)
            {
                _proceduralThrown = _viewer.Loadout.ProceduralWeaponCopy;
                _twinThrown = _viewer.Loadout.TwinWeaponCopy;
                return;
            }

            if (item == null)
            {
                return;
            }

            ProceduralRig rig = _viewer.ProceduralAnimator.Rig;
            Transform proceduralHold = _throwLeftHand ? rig.HoldLeft : rig.HoldRight;
            if (proceduralHold != null)
            {
                // An item with a throw grip of its own leaves the hand from it, as the Item holds mode shows it.
                _proceduralThrown = ViewerHeldItem.Attach(item, proceduralHold, _throwLeftHand, _viewer.Workbench.Holds.Posing.ThrowGripFor(item, _throwLeftHand), out _, out _);
            }

            Transform twinHold = ViewerScene.FindDeep(_viewer.Twin.Body.transform, _throwLeftHand ? HumanoidBoneNames.HoldLeft : HumanoidBoneNames.HoldRight);
            if (twinHold != null && _viewer.Twin.Body.activeSelf)
            {
                _twinThrown = ViewerHeldItem.Attach(item, twinHold, _throwLeftHand, out _);
            }
        }

        /// <summary>A throw cut short before its release (by another action): its item stays in the hand, or goes if it was only lent.</summary>
        internal void DropUnreleasedThrow()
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
            if (_viewer.Twin.Animator == null || !_viewer.Twin.Body.activeSelf)
            {
                return;
            }

            _viewer.Twin.SetInt(Animations.Humanoid.AttackVariant, variant);
            _twinThrowLayerUntil = Time.time + ThrowAnimation.PlaySeconds(variant);
            _viewer.Twin.Animator.ResetTrigger(Animations.Humanoid.Throw);
            _viewer.Twin.Animator.SetTrigger(Animations.Humanoid.Throw);
            _viewer.TwinMarks.TimeAction(Animator.StringToHash(clip.StateName), clip.ReleaseSeconds / clip.LengthSeconds);
        }

        /// <summary>Before the held items are rebuilt: moves the flying items, and puts the thrown item back once the throw is over.</summary>
        internal void Tick()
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
                _viewer.Loadout.MarkDirty();
            }
        }

        /// <summary>
        /// After both bodies are posed: twists the twin's torso, then lets go of each thrown item at its body's release, and
        /// notes where each hand was at the exact release time (between the frames around it: the hand moves fast there).
        /// </summary>
        internal void Track()
        {
            _viewer.TwinTwist.Apply();
            ProceduralRig rig = _viewer.ProceduralAnimator.Rig;
            if (_proceduralReleasePending && _viewer.ProceduralAnimator.ActionSequence == _throwSequence && _viewer.ProceduralAnimator.ActionName != null)
            {
                Vector3 hand = HandAlongThrow(_viewer.Procedural.transform, _throwLeftHand ? rig.HoldLeft : rig.HoldRight, ViewerScene.ProceduralLaneX);
                float time = _viewer.ProceduralAnimator.ActionTime;
                if (!float.IsNegativeInfinity(_viewer.ProceduralAnimator.ActionMarkTime))
                {
                    _proceduralReleasePending = false;
                    ReleaseHandProcedural = AtRelease(_proceduralLastHand, _proceduralLastTime, hand, time);
                    _releaseProcedural = DescribeRelease("Procedural", ReleaseHandProcedural);
                    LetGo(ref _proceduralThrown, ViewerScene.ProceduralLaneX, true);
                }
                else
                {
                    _proceduralLastHand = hand;
                    _proceduralLastTime = time;
                }
            }

            if (_twinReleasePending && TryGetTwinThrowTime(out float twinTime))
            {
                Transform hold = ViewerScene.FindDeep(_viewer.Twin.Body.transform, _throwLeftHand ? HumanoidBoneNames.HoldLeft : HumanoidBoneNames.HoldRight);
                Vector3 hand = HandAlongThrow(_viewer.Twin.Body.transform, hold, ViewerScene.TwinLaneX);
                if (twinTime >= _throwRelease)
                {
                    _twinReleasePending = false;
                    ReleaseHandTwin = AtRelease(_twinLastHand, _twinLastTime, hand, twinTime);
                    _releaseTwin = DescribeRelease("Twin", ReleaseHandTwin);
                    LetGo(ref _twinThrown, ViewerScene.TwinLaneX, false);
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
            return _viewer.Twin.TryGetStateTime(ViewerTwin.UpperBodyLayer, _twinThrowState, _throwLength, out time);
        }

        /// <summary>The hand between the frame before the release and this one, at the release time.</summary>
        private Vector3 AtRelease(Vector3 lastHand, float lastTime, Vector3 hand, float time)
        {
            return ViewerScene.AtMark(lastHand, lastTime, hand, time, _throwRelease);
        }

        /// <summary>A hand's hold point relative to the body's feet along the throw: x to the right, y up, z toward the target.</summary>
        private Vector3 HandAlongThrow(Transform body, Transform hold, float laneX)
        {
            Vector3 feet = body.position;
            Vector3 heading = _throwTargetLane + ViewerScene.LaneOffset(laneX) - feet;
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

            Vector3 target = _throwTargetLane + ViewerScene.LaneOffset(laneX);

            if (_throwUsesWeapon)
            {
                _viewer.Loadout.Release(item, procedural);
            }

            item.transform.SetParent(_viewer.transform, true);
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

        internal void DrawSection()
        {
            GameObject item = ThrownItemPrefab;
            GUI.enabled = CanThrow && !_viewer.TimingCheck.IsRunning;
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
            GUILayout.Label($"Throws {what} {(_viewer.Aim.HasAim ? "at the aim point" : $"{DefaultThrowDistance:F0} m ahead")}.", ViewerGui.SmallLabel());
            if (!string.IsNullOrEmpty(_releaseProcedural))
            {
                GUILayout.Label(_releaseProcedural, ViewerGui.SmallLabel());
            }

            if (!string.IsNullOrEmpty(_releaseTwin))
            {
                GUILayout.Label(_releaseTwin, ViewerGui.SmallLabel());
            }
        }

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
