using SS3D.Data.AssetDatabases;
using SS3D.Systems.Combat;
using SS3D.Systems.Navigation;
using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// One kind of NPC's numbers (npcs.md). The defaults are the space carp's: health and speeds from SS14
    /// <c>BaseMobCarp</c>, sight and bite cooldown from /tg/ <c>carp.dm</c>, the rest first guesses for playtests.
    /// </summary>
    [CreateAssetMenu(menuName = "SS3D/NPC/NPC Profile", fileName = "NpcProfile")]
    public sealed class NpcProfile : ScriptableObject
    {
        [Tooltip("Name used in lines, examine and logs.")]
        public string DisplayName = "space carp";

        [Tooltip("DisplayName is a proper name (Ian): lines say \"pets Ian\", not \"pets the Ian\".")]
        public bool ProperName;

        public NavMode NavMode = NavMode.Flyer;

        [Tooltip("Hostile hunts people (carp); Pet potters and runs off when hurt (Ian); Timid scurries from anyone near (npcs.md §8).")]
        public NpcTemperament Temperament = NpcTemperament.Hostile;

        [Tooltip("Others go round it, and it holds an airlock open while in the doorway. A rat isn't: people walk over it.")]
        public bool Solid = true;

        [Tooltip("While it hunts, it bites through closed doors and windows (npcs.md §5). Walkers don't.")]
        public bool BreaksObstacles = true;

        [Tooltip("It counts toward NpcSubSystem.MaxLiving. Hostiles do; pets and vermin are uncapped until measured.")]
        public bool CountsTowardCap = true;

        [Tooltip("It counts toward NpcSubSystem.MaxLivingBots: a bot that works with nobody near.")]
        public bool CountsTowardBotCap;

        [Tooltip("The Items entry its corpse turns into after the Death clip (a dead rat). None: the corpse stays, as a carp's.")]
        public ObjectAssetReference CorpseItem;

        [Header("Health")]
        public float MaxHealth = 40f;
        public float MaxStamina = 100f;

        [Tooltip("How much of a hit's brute and burn it takes (/tg/ damage_coeff).")]
        public float BruteTaken = 1f;
        public float BurnTaken = 1f;

        [Tooltip("Stamina damage and knockdowns stun it. Off for a machine (bots.md §2).")]
        public bool Stuns = true;

        [Header("Movement (m/s, m)")]
        public float CruiseSpeed = 2.5f;

        [Tooltip("Hurrying: chasing for a hostile, running off for a pet or a rat.")]
        public float ChaseSpeed = 3.5f;
        public float HoverHeight = 1.1f;

        [Tooltip("Hover height while biting someone lying Downed.")]
        public float LowHoverHeight = 0.5f;

        [Tooltip("Height (m) its corpse rests at, belly up, so its back fin doesn't sink into the floor.")]
        public float CorpseHeight = 0.3f;

        public float BodyRadius = 0.4f;

        [Header("Recovery")]
        [Tooltip("At or below this share of its health it breaks off and swims away, until it's whole again (/tg/ ai_flee_while_injured).")]
        public float FleeBelow = 0.5f;
        [Tooltip("Seconds without being hurt before it starts to heal (/tg/ regenerator).")]
        public float RegenDelay = 6f;
        [Tooltip("Health back a second while it heals: /tg/'s 2 of a carp's 25, scaled to this pool.")]
        public float RegenPerSecond = 3.2f;

        [Header("Air")]
        [Tooltip("Brute a second while its tile's air is dangerous (AirHazard Danger): /tg/ unsuitable_atmos_damage, scaled. 0: immune, as a carp.")]
        public float AtmosDamagePerSecond;

        [Header("Senses (tiles)")]
        public float VisionRange = 7f;
        public float LeashRange = 14f;
        public float WanderRadius = 6f;

        [Header("Pottering (pets and vermin; s, chance a second)")]
        public float MinIdleSeconds = NpcBrainSettings.DefaultMinIdleSeconds;
        public float MaxIdleSeconds = NpcBrainSettings.DefaultMaxIdleSeconds;

        [Tooltip("Chance a second it takes one step to a free neighbouring tile (/tg/ idle_dog).")]
        public float StepChancePerSecond = 0.05f;

        [Tooltip("Chance a second it chases its tail (/tg/ idle_dog).")]
        public float SpinChancePerSecond = 0.02f;

        [Header("Bite (s, m)")]
        public float BiteCooldown = 1.5f;
        public float BiteWindup = 0.3f;
        public float BiteReach = 1.3f;

        [Tooltip("The bite's damage, through the same path as a knife. Only the damage fields are read: it swings itself.")]
        public MeleeWeaponProfile Bite = MeleeWeaponProfile.CarpBite;

        [Tooltip("Where its bite lands on a person, by weight. The carp's: chest and limbs, never the head (npcs.md §5).")]
        public NpcBiteZoneWeight[] BiteZones = NpcBiteZones.CarpSpread();

        [Tooltip("Where it lands on someone lying Downed, by weight (a hostile rat reaches past the legs). Empty: as BiteZones.")]
        public NpcBiteZoneWeight[] DownedBiteZones = System.Array.Empty<NpcBiteZoneWeight>();

        [Header("Sound (Sounds database ids; one at random)")]
        [Tooltip("Played when it notices someone (the carp's gnash). Empty: silent.")]
        public string[] AggroSoundIds = System.Array.Empty<string>();

        [Tooltip("Idle bark, now and then (Ian). Its pitched-up copy is the yelp when hurt. Empty: silent.")]
        public string[] BarkSoundIds = System.Array.Empty<string>();

        [Tooltip("The happy bark a pat often gets. Empty: none.")]
        public string[] HappySoundIds = System.Array.Empty<string>();

        [Tooltip("A rat's squeak when stepped over, hurt or killed. Empty: none.")]
        public string[] SqueakSoundIds = System.Array.Empty<string>();

        [Tooltip("Chance a second it barks while idle (/tg/ BB_SPEAK_CHANCE 1).")]
        public float BarkChancePerSecond = 0.01f;

        public NpcBrainSettings BrainSettings => new()
        {
            VisionRange = VisionRange,
            LeashRange = LeashRange,
            WanderRadius = WanderRadius,
            BiteReach = BiteReach,
            FleeBelow = FleeBelow,
            Temperament = Temperament,
            MinIdleSeconds = MinIdleSeconds,
            MaxIdleSeconds = MaxIdleSeconds,
            StepChancePerSecond = StepChancePerSecond,
            SpinChancePerSecond = SpinChancePerSecond,
            BarkChancePerSecond = BarkSoundIds.Length == 0 ? 0f : BarkChancePerSecond,
        };
    }
}
