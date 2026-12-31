using System.Runtime.CompilerServices;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Audio;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// What a body's feet do on a wet floor (cleaning.md §2, §3). The server listens to the gait: a foot that lands in a pool
    /// picks some up, and one that lands on a dry floor after that leaves a print. What is on the soles belongs to the shoes,
    /// so it goes with them when they come off. The server also slips a body that runs onto a wet floor. Every client draws
    /// the dirt on the shoes or bare feet (<see cref="SoleDirtView"/>), and the body wet up to how deep it waded
    /// (<see cref="WetLegsView"/>). On <c>Human.prefab</c> through
    /// <c>FootstepContentSetup.WireHuman</c>.
    /// </summary>
    [DefaultExecutionOrder(20000)]
    public sealed class BodySoles : NetworkBehaviour
    {
        // Dried this far, a pool no longer comes off on a foot.
        private const float TooDry = 0.6f;

        /// <summary>What is on each pair of shoes; the body's own feet have theirs in <see cref="_feet"/>.</summary>
        private static readonly ConditionalWeakTable<ClothSoot, SolePair> Shoes = new();

        [Tooltip("Metres from the ankle to the middle of the sole.")]
        [SerializeField] private float _soleAhead = 0.03f;

        [Tooltip("Metres long a shoe's print is.")]
        [SerializeField] private float _shoeLength = 0.3f;

        [Tooltip("Metres long a bare foot's print is.")]
        [SerializeField] private float _footLength = 0.25f;

        private readonly SyncVar<ulong> _feetDirt = new(new SyncTypeSettings(0.2f));
        private readonly SolePair _feet = new();

        private HumanoidLivingController _body;
        private HumanoidBodyStateMachine _bodyState;
        private Ragdoll _ragdoll;
        private ClothesDisplayer _clothes;
        private EvaGearController _evaGear;
        private ProceduralGameBody _gameBody;
        private ProceduralHumanoidAnimator _gait;
        private SoleDirtView _view;
        private WetLegsView _wet;
        private Vector2Int? _slippedOn;

        private void Awake()
        {
            _body = GetComponent<HumanoidLivingController>();
            _bodyState = GetComponent<HumanoidBodyStateMachine>();
            _ragdoll = GetComponent<Ragdoll>();
            _clothes = GetComponent<ClothesDisplayer>();
            _evaGear = GetComponent<EvaGearController>();
            // The bones still stand as the prefab has them, flat on their soles.
            _view = new SoleDirtView(transform);
            _wet = new WetLegsView(transform);
        }

        // Every client stirs the floor liquid round the body as it wades.
        private void OnEnable() => FloorLiquidStir.Add(transform);

        private void OnDisable()
        {
            Follow(null);
            FloorLiquidStir.Remove(transform);
        }

        private void Update()
        {
            if (!IsServerInitialized)
            {
                return;
            }

            FollowGait();
            SlipOnWetFloor();
        }

        private void LateUpdate()
        {
            if (IsClientInitialized)
            {
                _view.Draw(_feetDirt.Value, _clothes);
                _wet.Draw(Time.deltaTime);
            }
        }

        /// <summary>The procedural body can come, go or be turned off at any time.</summary>
        private void FollowGait()
        {
            if (_gameBody == null && !TryGetComponent(out _gameBody))
            {
                return;
            }

            ProceduralHumanoidAnimator gait = _gameBody.isActiveAndEnabled ? _gameBody.Procedural : null;
            Follow(gait != null && gait.isActiveAndEnabled ? gait : null);
        }

        private void Follow(ProceduralHumanoidAnimator gait)
        {
            if (gait == _gait)
            {
                return;
            }

            if (_gait != null)
            {
                _gait.FootLanded -= HandleFootLanded;
            }

            _gait = gait;
            if (_gait != null)
            {
                _gait.FootLanded += HandleFootLanded;
            }
        }

        private void HandleFootLanded(FootState foot)
        {
            FloorLiquidKinds kinds = FloorLiquidKinds.Current;
            if (!(foot.IsGaitStep || foot.LandedStumble) || kinds == null || !IsOnItsFeet() || ClimbRules.IsOffFloor(foot.PlantPoint.y)
                || !SubSystems.TryGet(out FloorLiquidSubSystem liquids))
            {
                return;
            }

            bool isLeft = foot.Side < 0f;
            ClothSoot shoe = ServerFootwear(isLeft);
            SolePair pair = shoe != null ? Shoes.GetOrCreateValue(shoe) : _feet;
            ref Sole sole = ref pair[isLeft];
            Vector3 at = foot.PlantPoint + Quaternion.Euler(0f, foot.PlantYaw, 0f) * Vector3.forward * _soleAhead;
            if (liquids.ServerTryUnderfoot(at, out FloorLiquidMix pool, out float dryness) && dryness < TooDry)
            {
                sole.TreadIn(pool, kinds.Traits);
                PublishDirt(shoe, pair.PackDirt(kinds));
            }
            else if (sole.TryPrint(out FloorLiquidMix print, out float strength))
            {
                liquids.ServerMark(at, foot.PlantYaw, PrintOf(shoe != null, isLeft), shoe != null ? _shoeLength : _footLength, strength, print);
            }
        }

        private static FloorMarkShape PrintOf(bool isShod, bool isLeft)
        {
            if (isShod)
            {
                return isLeft ? FloorMarkShape.ShoeLeft : FloorMarkShape.ShoeRight;
            }

            return isLeft ? FloorMarkShape.FootLeft : FloorMarkShape.FootRight;
        }

        private void PublishDirt(ClothSoot shoe, ulong dirt)
        {
            if (shoe != null)
            {
                shoe.ServerPublishSoles(dirt);
            }
            else
            {
                _feetDirt.Value = dirt;
            }
        }

        /// <summary>What covers a foot: a sealed suit over everything, else its shoe; null for a bare foot.</summary>
        private ClothSoot ServerFootwear(bool isLeft)
        {
            ClothSoot shoe = null;
            bool isSealed = _evaGear != null && _evaGear.WearsSealedSuit;
            foreach ((ClothType type, Item item) in _clothes.ServerShownClothes())
            {
                bool isShoe = type == (isLeft ? ClothType.ShoeLeft : ClothType.ShoeRight);
                if (item == null || !(isShoe || (isSealed && type == ClothType.ExoSuit)) || !item.TryGetComponent(out ClothSoot cloth))
                {
                    continue;
                }

                if (!isShoe)
                {
                    return cloth;
                }

                shoe = cloth;
            }

            return shoe;
        }

        /// <summary>
        /// Slips the body if the liquid under it does at this speed. It can't slip on the same tile again before it has left
        /// it, as with a peel, so a body that gets up in a spill isn't floored again by its first step.
        /// </summary>
        private void SlipOnWetFloor()
        {
            Vector3 feet = transform.position;
            Vector2Int tile = new(Mathf.RoundToInt(feet.x), Mathf.RoundToInt(feet.z));
            if (_slippedOn == tile || ClimbRules.IsOffFloor(feet.y))
            {
                return;
            }

            _slippedOn = null;
            Vector3 velocity = _body.StepVelocity;
            velocity.y = 0f;
            float speed = velocity.magnitude;

            // Cleaner foam slips as a peel does: walking is no protection, only galoshes are (cleaning.md §3).
            if (speed >= CleanerFoamRules.SlipSpeed && CleanerFoam.Covers(feet) && !HoldsOn(FloorLiquidSlip.Water))
            {
                if (IsOnItsFeet() && SlipLaunch.ServerSlip(_ragdoll, velocity))
                {
                    Slipped(tile, feet, ActionMessageKeys.SlippedOnFoam);
                }

                return;
            }

            FloorLiquidKinds kinds = FloorLiquidKinds.Current;

            // Too slow for the slipperiest there is: no need to look at the floor.
            if (kinds == null || !WetFloor.Slips(FloorLiquidSlip.Ice, speed, _body.WalkSpeed)
                || !SubSystems.TryGet(out FloorLiquidSubSystem liquids))
            {
                return;
            }

            // A pool underfoot, or the film a mop left on the tile.
            if (!liquids.ServerTryUnderfoot(feet, out FloorLiquidMix wet, out float dryness) && !liquids.ServerTryFilm(feet, out wet))
            {
                return;
            }

            float frozen = FloorLiquidHazards.Server != null ? FloorLiquidHazards.Server.FrozenShareAt(feet) : 0f;
            FloorLiquidSlip slip = WetFloor.SlipOf(kinds.Traits, wet, dryness, frozen);
            if (!WetFloor.Slips(slip, speed, _body.WalkSpeed) || HoldsOn(slip)
                || !MaySlip(IsOnItsFeet(), SeatRegistry.TryGetVehicle(gameObject, out _), slip) || !SlipLaunch.ServerSlip(_ragdoll, velocity, StyleOf(slip)))
            {
                return;
            }

            Slipped(tile, feet, ActionMessageKeys.SlippedOnFloor);
        }

        /// <summary>The body went down on <paramref name="tile"/>: heard, and told to those near.</summary>
        private void Slipped(Vector2Int tile, Vector3 feet, string line)
        {
            _slippedOn = tile;
            Slippery.PlaySlip(feet, NetworkObject);
            if (SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Narrate(line, NetworkObject, null, null, ActionVisibility.Public);
            }
        }

        /// <summary>Server: washes the bare feet, if they are bare; shoes are washed as what they are (<see cref="ServerWashShoes"/>).</summary>
        internal void ServerWash()
        {
            if (ServerFootwear(true) == null && ServerFootwear(false) == null)
            {
                _feet[true] = default;
                _feet[false] = default;
                _feetDirt.Value = 0UL;
            }
        }

        /// <summary>Server: the soles of <paramref name="shoes"/> print nothing more and lose their dirt.</summary>
        internal static void ServerWashShoes(ClothSoot shoes)
        {
            if (Shoes.TryGetValue(shoes, out SolePair soles))
            {
                soles[true] = default;
                soles[false] = default;
            }

            shoes.ServerPublishSoles(0UL);
        }

        /// <summary>
        /// Whether what the body wears on its feet holds on a floor that slips like <paramref name="slip"/>. Foam and a peel ask
        /// as water: galoshes hold on those three, not on lube or ice (cleaning.md §3).
        /// </summary>
        /// <remarks>A rider's vehicle holds as galoshes do (/tg/ <c>pimpin_ride.dm</c>).</remarks>
        internal bool HoldsOn(FloorLiquidSlip slip)
        {
            if (Galoshes.HoldOn(slip) && SeatRegistry.TryGetVehicle(gameObject, out _))
            {
                return true;
            }

            ClothSoot shoe = Galoshes.HoldOn(slip) ? ServerFootwear(true) : null;
            return shoe != null && shoe.TryGetComponent(out Galoshes _);
        }

        /// <summary>
        /// Whether a floor this slippery takes the feet from under a body: one on its own, or one riding a vehicle, which only
        /// lube and ice throw off, as if in galoshes (cleaning.md §4a, /tg/ <c>GALOSHES_DONT_HELP</c>).
        /// </summary>
        internal static bool MaySlip(bool isOnItsFeet, bool rides, FloorLiquidSlip slip) => isOnItsFeet || (rides && !Galoshes.HoldOn(slip));

        /// <summary>Lube always sends the body flying.</summary>
        private static SlipStyle StyleOf(FloorLiquidSlip slip) => slip >= FloorLiquidSlip.Lube
            ? SlipLaunch.PickStyle(1f, Random.value, Random.value, Random.value, Random.value)
            : SlipLaunch.PickStyle();

        private bool IsOnItsFeet()
        {
            bool isDown = _ragdoll != null && (_ragdoll.IsKnockedDown || _ragdoll.IsDowned);
            return _bodyState == null ? !isDown : FootstepAudio.IsOnItsFeet(isDown, _bodyState.Snapshot);
        }
    }
}
