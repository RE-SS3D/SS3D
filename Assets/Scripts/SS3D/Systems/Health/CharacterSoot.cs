using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using SS3D.Systems.Combat;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Fire soot on a person (<see cref="CharacterSootRules"/>). The server builds each worn garment's soot from the air
    /// around the wearer and napalm on their zones, and its blood stains from the wearer's bleeding wounds
    /// (<see cref="ClothStainRules"/>), and stores both on the garment (<see cref="ClothSoot"/>); the body's
    /// soot comes from the synced per-zone burn. Every client draws both (<see cref="CharacterSootView"/>), and with them
    /// the body's limb damage from the synced zones (<see cref="LimbDamageLook"/>) and the blood of any gib that went off
    /// near the person (<see cref="AddBlood"/>).
    /// </summary>
    public sealed class CharacterSoot : MonoBehaviour
    {
        private const float ServerTickSeconds = 0.5f;

        [SerializeField]
        private HumanHealthController _health;

        [SerializeField]
        private ClothesDisplayer _clothes;

        private readonly float[] _napalmSeconds = new float[HealthConstants.ZoneCount];
        private readonly HashSet<Item> _tickedItems = new();
        private CharacterSootView _view;
        private float _serverTimer;

        /// <summary>Server: napalm burned <paramref name="zone"/> of this body for <paramref name="seconds"/>.</summary>
        public static void ServerExposeZone(HumanHealthController health, BodyZone zone, float seconds)
        {
            int index = (int)zone;
            if (health == null || index < 0 || index >= HealthConstants.ZoneCount || !health.TryGetComponent(out CharacterSoot soot))
                return;

            soot._napalmSeconds[index] += seconds;
        }

        /// <summary>Client: whether a gib has sprayed this body (the performance run counts them).</summary>
        public bool Bloodied => _view != null && _view.Bloodied;

        /// <summary>
        /// Client: a gib at <paramref name="centre"/> sprayed this person (<see cref="GibSpatter"/>). The blood stays on
        /// the side of each limb that faced it: on the body until it goes, and on each garment it wears, which keeps it
        /// (<see cref="ClothSoot.Blood"/>). Only the look: nothing is synced.
        /// </summary>
        public void AddBlood(Vector3 centre, float reach)
        {
            _view ??= new CharacterSootView(transform);
            _view.AddBurst(centre, reach, _clothes);
        }

        /// <summary>Client: washes every gib's blood off this person and the clothes that show on them.</summary>
        public void WashBlood() => _view?.WashBlood(_clothes);

        /// <summary>Client: washes a gib's blood off the bare hands.</summary>
        public void WashHands() => _view?.WashHands();

        private void Awake() => PlayerLoopHelper.AddAction(PlayerLoopTiming.PostLateUpdate, new SootDraw(this));

        private void Reset()
        {
            _health = GetComponent<HumanHealthController>();
            _clothes = GetComponent<ClothesDisplayer>();
        }

        private void Update()
        {
            if (_health == null || _clothes == null || !_health.IsServerInitialized)
                return;

            _serverTimer += Time.deltaTime;
            if (_serverTimer < ServerTickSeconds)
                return;

            ServerTick(_serverTimer);
            _serverTimer = 0f;
        }

        private void DrawFrame()
        {
            if (_health == null || _clothes == null || !_health.IsClientInitialized)
                return;

            _view ??= new CharacterSootView(transform);
            using (GibProfiling.Soot.Auto())
            {
                _view.Draw(_health.Snapshot, _health.DebugDetail, _clothes);
            }
        }

        private void ServerTick(float seconds)
        {
            HealthEnvironmentState environment = _health.Snapshot.Environment;
            float burnIntensity = environment.HasSample ? environment.BurnIntensity : 0f;
            float kelvin = environment.HasSample ? environment.TemperatureKelvin : 0f;

            HealthDebugDetail wounds = _health.DebugDetail;
            bool isDead = _health.Snapshot.State == HealthState.Dead;
            BodyZoneMask suit = SuitCover();
            BodyZoneMask bleeding = BleedingOut(wounds);

            _tickedItems.Clear();
            foreach ((ClothType type, Item item) in _clothes.ServerShownClothes())
            {
                // A pair of shoes or gloves shows on two body parts: soot it once.
                if (item == null || !_tickedItems.Add(item) || !item.TryGetComponent(out ClothSoot soot))
                    continue;

                CharacterSootRules.Accumulate(soot.ServerLevels, burnIntensity, kelvin, seconds, _napalmSeconds);
                soot.ServerPublish(CharacterSootRules.Pack(soot.ServerLevels));

                BodyZoneMask stained = ClothStainRules.Zones(type, suit) & bleeding;
                if (stained != BodyZoneMask.None)
                {
                    ClothStainRules.Soak(soot.ServerStains, wounds, stained, isDead, seconds);
                    soot.ServerPublishStains(CharacterSootRules.Pack(soot.ServerStains));
                }
            }

            Array.Clear(_napalmSeconds, 0, _napalmSeconds.Length);
        }

        /// <summary>The zones an outer suit covers, none without one.</summary>
        private BodyZoneMask SuitCover()
        {
            Item suit = _clothes.ServerShownCloth(ClothType.ExoSuit);
            if (suit == null)
                return BodyZoneMask.None;

            return ClothStainRules.SuitCover(suit.TryGetComponent(out ArmorItemExtension armor) ? armor.Profile.CoveredZones : BodyZoneMask.None);
        }

        /// <summary>The zones bleeding onto the clothes: an intact sealed suit keeps its zones' blood in.</summary>
        private BodyZoneMask BleedingOut(in HealthDebugDetail wounds)
        {
            BodyZoneMask bleeding = BodyZoneMask.None;
            for (int i = 0; i < HealthConstants.ZoneCount; i++)
            {
                if (wounds.GetZone((BodyZone)i).BleedingRate > 0f)
                    bleeding |= (BodyZoneMask)(1 << i);
            }

            return bleeding != BodyZoneMask.None && TryGetComponent(out WoundVfx blood) ? bleeding & ~blood.ReadKeptInZones() : bleeding;
        }

        private void OnDestroy() => _view?.Clear();

        /// <summary>
        /// Draws at the start of PostLateUpdate, after every LateUpdate that moves the body (prediction, IK, hold poses,
        /// sway). Read in LateUpdate, the bone frames could be a step behind the skinned pose, so the soot slid along a
        /// running limb, the same timing bug as the speech chips.
        /// </summary>
        private sealed class SootDraw : IPlayerLoopItem
        {
            private readonly CharacterSoot _soot;

            public SootDraw(CharacterSoot soot) => _soot = soot;

            public bool MoveNext()
            {
                if (_soot == null)
                    return false;

                try
                {
                    if (_soot.isActiveAndEnabled)
                        _soot.DrawFrame();
                }
                catch (Exception exception)
                {
                    // UniTask drops an item that throws: log it and keep drawing.
                    Debug.LogException(exception, _soot);
                }

                return true;
            }
        }
    }
}
