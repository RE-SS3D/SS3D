using System.Collections.Generic;
using SS3D.Interactions;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Bridges health, inventory, and drag systems into the body state machine.
    /// </summary>
    [RequireComponent(typeof(HumanoidBodyStateMachine))]
    public class HumanoidBodyStateBridge : MonoBehaviour
    {
        private const float LimpThreshold = 0.3f;
        private const float WaveEmoteLegThreshold = 0.75f;
        private const float WaveEmoteCooldownSeconds = 48f;

        [SerializeField] private HumanoidBodyStateMachine _bodyStateMachine;
        [SerializeField] private HumanoidLivingController _livingController;
        [SerializeField] private HumanHealthController _healthController;
        [SerializeField] private Hands _hands;

        private float _nextHurtEmoteTime;

        /// <summary>The hand that was selected last frame: choosing the other one changes what is wielded, and the stance with it.</summary>
        private Hand _lastSelectedHand;

        /// <summary>
        /// An item came or went from a hand this frame: the stance is resolved once the frame's moves have landed (see
        /// <see cref="HandleItemChanged"/>).
        /// </summary>
        private bool _handContentsChanged;

        private void Awake()
        {
            _nextHurtEmoteTime = Time.time + WaveEmoteCooldownSeconds * 0.5f;

            if (_bodyStateMachine == null)
            {
                _bodyStateMachine = GetComponent<HumanoidBodyStateMachine>();
            }

            if (_livingController == null)
            {
                _livingController = GetComponent<HumanoidLivingController>();
            }

            if (_healthController == null)
            {
                _healthController = GetComponent<HumanHealthController>();
            }

            if (_hands == null)
            {
                _hands = GetComponent<Hands>();
            }
        }

        private void Start()
        {
            Subscribe();
            UpdateArmHold();
        }

        private void OnDestroy()
        {
            Unsubscribe();
        }

        private void Subscribe()
        {
            if (_hands != null)
            {
                foreach (Hand hand in _hands.PlayerHands)
                {
                    hand.Container.OnItemAttached += HandleItemChanged;
                    hand.Container.OnItemDetached += HandleItemChanged;
                }
            }
        }

        private void Unsubscribe()
        {
            if (_hands != null)
            {
                foreach (Hand hand in _hands.PlayerHands)
                {
                    hand.Container.OnItemAttached -= HandleItemChanged;
                    hand.Container.OnItemDetached -= HandleItemChanged;
                }
            }
        }

        private void Update()
        {
            if (_handContentsChanged)
            {
                _handContentsChanged = false;
                // Again: a client may hear of a deleted item before its hand's list drops it.
                UpdateArmHold();
                RefreshCombatStanceFromInventory();
            }

            if (ShouldSuppressBodyPresentation())
            {
                return;
            }

            UpdateLimp();
            UpdateInjuredArms();
            UpdateWieldedHand();
            UpdateMirrorUpperBody();
            UpdateDragging();
        }

        /// <summary>
        /// Limp/drag writes keep feeding the animator via BodyStateMachine even while Ragdoll has
        /// disabled AnimationOrchestrator — that re-poses a walk cycle on a collapsed body.
        /// Presentation is owned by <see cref="Ragdoll"/>; do not re-derive from Health here.
        /// </summary>
        private bool ShouldSuppressBodyPresentation()
        {
            return TryGetComponent(out Ragdoll ragdoll)
                && ragdoll.Presentation.IsRagdolled();
        }

        /// <summary>
        /// The arm hold follows at once; the stance waits for this frame's moves to land. A gun moved to the other hand (the two-hand
        /// grip puts it in its grip hand and selects that hand) leaves the selected hand empty for a moment, and resolving the stance
        /// then took it for an aimed gun that went and lowered the aim (2026-12-09).
        /// </summary>
        private void HandleItemChanged(object sender, Item item)
        {
            UpdateArmHold();
            _handContentsChanged = true;
        }

        /// <summary>
        /// Melee vs Ranged from the wielded combat item. Prefers a gun held with both hands (from its
        /// hand, whichever hand is selected); falls back to selected-hand item /
        /// ranged trait name match for unwired content.
        /// </summary>
        public HumanoidCombatMode ResolveCombatStance()
        {
            if (_hands == null)
            {
                return HumanoidCombatMode.Melee;
            }

            Item item = TwoHandedWeaponRules.ResolvePresentationItem(_hands);
            if (item == null)
            {
                return HumanoidCombatMode.Melee;
            }

            if (item.TryGetComponent(out RangedItemExtension _))
            {
                return HumanoidCombatMode.Ranged;
            }

            foreach (Trait trait in item.Traits)
            {
                if (trait == null || string.IsNullOrEmpty(trait.Name))
                {
                    continue;
                }

                string name = trait.Name;
                if (name.Contains("Ranged", System.StringComparison.OrdinalIgnoreCase)
                    || name.Contains("Gun", System.StringComparison.OrdinalIgnoreCase)
                    || name.Contains("Firearm", System.StringComparison.OrdinalIgnoreCase)
                    || name.Contains("Rifle", System.StringComparison.OrdinalIgnoreCase))
                {
                    return HumanoidCombatMode.Ranged;
                }
            }

            return HumanoidCombatMode.Melee;
        }

        private void RefreshCombatStanceFromInventory()
        {
            if (_bodyStateMachine == null || !_bodyStateMachine.CombatMode.IsCombat())
            {
                return;
            }

            // ServerRpc — only the owning client should request a stance change.
            if (!_bodyStateMachine.IsOwner)
            {
                return;
            }

            // Outside Harm the only stance is an aimed tool's, which OwnerIntent raises and lowers itself.
            if (TryGetComponent(out InteractionController controller) && controller.CurrentIntent != IntentType.Harm)
            {
                return;
            }

            // An aimed gun that goes lowers the aim; a gun that comes stays lowered until it is aimed (InteractionController's
            // aim hold).
            HumanoidCombatMode stance = ResolveCombatStance().HarmStance(_bodyStateMachine.CombatMode == HumanoidCombatMode.Ranged);
            if (stance != _bodyStateMachine.CombatMode)
            {
                _bodyStateMachine.CmdSetCombatMode(stance);
            }
        }

        private void UpdateArmHold()
        {
            if (_hands == null || _bodyStateMachine == null)
            {
                return;
            }

            Item item = TwoHandedWeaponRules.ResolvePresentationItem(_hands);
            _bodyStateMachine.SetArmHold(item != null ? ArmHoldFor(item.Traits) : ArmHoldPose.Default);
        }

        /// <summary>
        /// How the arms hold an item with these traits: raised ready as a weapon when one of them is a weapon trait, else as a
        /// plain item (a melee item without one gets the unarmed guard). Shared with the Item holds mode, so it holds an item
        /// as the game does.
        /// </summary>
        public static ArmHoldPose ArmHoldFor(IEnumerable<Trait> traits)
        {
            if (traits != null)
            {
                foreach (Trait trait in traits)
                {
                    if (trait != null && trait.Name.Contains("Weapon", System.StringComparison.OrdinalIgnoreCase))
                    {
                        return ArmHoldPose.Weapon;
                    }
                }
            }

            return ArmHoldPose.Item;
        }

        /// <summary>
        /// Choosing the other hand changes which item is wielded without an item moving, so no container event says so: a gun in
        /// the hand just left is not wielded any more (the body goes back to fists in Harm intent, which stays on), and one in the
        /// hand just chosen is. The arm hold and the combat stance follow it, as they do an item that comes or goes.
        /// </summary>
        private void UpdateWieldedHand()
        {
            Hand selected = _hands != null ? _hands.SelectedHand : null;
            if (selected == _lastSelectedHand)
            {
                return;
            }

            _lastSelectedHand = selected;
            UpdateArmHold();
            RefreshCombatStanceFromInventory();
        }

        private void UpdateMirrorUpperBody()
        {
            if (_bodyStateMachine == null || _hands == null)
            {
                return;
            }

            _bodyStateMachine.SetMirrorUpperBody(TwoHandedWeaponRules.ShouldMirrorUpperBody(_hands));
            // A tool aimed as a gun is held as one (its RangedItemExtension's hold style); lowered, it is carried as any item, by its
            // own carry pose, where a gun lowered keeps its gun hold.
            bool loweredTool = _bodyStateMachine.CombatMode != HumanoidCombatMode.Ranged
                && TwoHandedWeaponRules.TryGetWieldedRangedItem(_hands, out _, out RangedItemExtension held)
                && held is not RangedWeaponItemExtension;
            bool offHandBusy = false;
            bool pistol = !loweredTool && TwoHandedWeaponRules.IsPistolHold(_hands, out offHandBusy);
            _bodyStateMachine.SetRangedHold(pistol, offHandBusy, !loweredTool && TwoHandedWeaponRules.IsAimedOneHanded(_hands));
        }

        private void UpdateLimp()
        {
            if (_bodyStateMachine == null)
            {
                return;
            }

            // Foot/leg injury slows and limps the gait. The legacy FeetController/FootBodyPart
            // path was removed in the health rewrite; per-leg damage now comes from the zone model.
            float leftDamage = _healthController != null ? _healthController.GetZoneBruteFraction(BodyZone.LeftLeg) : 0f;
            float rightDamage = _healthController != null ? _healthController.GetZoneBruteFraction(BodyZone.RightLeg) : 0f;
            float maxLeg = Mathf.Max(leftDamage, rightDamage);
            // High shock stumbles on the same blend (health.md §7 onlooker table).
            float stumble = _healthController != null ? ShockSimulation.StumbleIntensity(_healthController.Snapshot.Shock) : 0f;

            LimpSide side = LimpSide.None;
            if (leftDamage > LimpThreshold && leftDamage > rightDamage)
            {
                side = LimpSide.Left;
            }
            else if (rightDamage > LimpThreshold)
            {
                side = LimpSide.Right;
            }

            _bodyStateMachine.SetLimpSide(side);
            _bodyStateMachine.SetInjuredLeg(Mathf.Max(maxLeg, stumble));
            TickRareHurtEmote(maxLeg);
        }

        /// <summary>
        /// While severely limping and nearly idle, occasionally fire Emote (Injured Wave on animator).
        /// </summary>
        private void TickRareHurtEmote(float maxLeg)
        {
            if (_bodyStateMachine == null || maxLeg < WaveEmoteLegThreshold)
            {
                return;
            }

            if (_bodyStateMachine.Snapshot.MovementSpeed > 0.15f)
            {
                return;
            }

            if (Time.time < _nextHurtEmoteTime)
            {
                return;
            }

            _nextHurtEmoteTime = Time.time + WaveEmoteCooldownSeconds;
            // Owner prediction + server auth via existing trigger RPC path.
            if (_bodyStateMachine.IsOwner)
            {
                _bodyStateMachine.CmdFireTrigger(AnimationTriggerId.Emote, 0, 0);
            }
        }

        private void UpdateInjuredArms()
        {
            if (_bodyStateMachine == null)
            {
                return;
            }

            float left = _healthController != null ? _healthController.GetZoneBruteFraction(BodyZone.LeftArm) : 0f;
            float right = _healthController != null ? _healthController.GetZoneBruteFraction(BodyZone.RightArm) : 0f;
            _bodyStateMachine.SetInjuredArms(left, right);
        }

        private void UpdateDragging()
        {
            if (_livingController != null && _bodyStateMachine != null)
            {
                _bodyStateMachine.SetDragging(_livingController.IsDragging);
            }
        }
    }
}
