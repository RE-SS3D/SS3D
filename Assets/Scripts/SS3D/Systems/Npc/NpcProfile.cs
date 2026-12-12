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

        public NavMode NavMode = NavMode.Flyer;

        [Header("Health")]
        public float MaxHealth = 40f;
        public float MaxStamina = 100f;

        [Header("Movement (m/s, m)")]
        public float CruiseSpeed = 2.5f;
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
        [Header("Senses (tiles)")]
        public float VisionRange = 7f;
        public float LeashRange = 14f;
        public float WanderRadius = 6f;

        [Header("Bite (s, m)")]
        public float BiteCooldown = 1.5f;
        public float BiteWindup = 0.3f;
        public float BiteReach = 1.3f;

        [Header("Sound")]
        [Tooltip("Sounds database id played when it notices someone (the carp's gnash). Empty: silent.")]
        public string AggroSoundId;

        public NpcBrainSettings BrainSettings => new()
        {
            VisionRange = VisionRange,
            LeashRange = LeashRange,
            WanderRadius = WanderRadius,
            BiteReach = BiteReach,
            FleeBelow = FleeBelow,
        };
    }
}
