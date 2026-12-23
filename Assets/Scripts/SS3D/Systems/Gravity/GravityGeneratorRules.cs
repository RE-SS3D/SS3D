using UnityEngine;

namespace SS3D.Systems.Gravity
{
    /// <summary>Which way the generator's charge is moving (/tg/ <c>charging_state</c>).</summary>
    public enum GravityChargeState : byte
    {
        /// <summary>/tg/ <c>POWER_IDLE</c>: held at full and producing gravity, or run down and off.</summary>
        Idle = 0,

        /// <summary>/tg/ <c>POWER_UP</c>: powered with the breaker on, filling towards full.</summary>
        Charging = 1,

        /// <summary>/tg/ <c>POWER_DOWN</c>: breaker off or no power, running down towards empty.</summary>
        Discharging = 2,
    }

    /// <summary>What one step of the generator's machine process did (<see cref="GravityGeneratorRules.Step"/>).</summary>
    public enum GravityStep : byte
    {
        /// <summary>Idle: nothing moves.</summary>
        None = 0,

        /// <summary>The charge moved by <see cref="GravityGeneratorRules.ChargeStep"/>.</summary>
        Moved = 1,

        /// <summary>Full while charging: it now produces gravity (/tg/ <c>enable()</c>).</summary>
        Enabled = 2,

        /// <summary>Empty while discharging: it no longer does (/tg/ <c>disable()</c>).</summary>
        Disabled = 3,
    }

    /// <summary>
    /// The gravity generator's state (/tg/ <c>/obj/machinery/gravity_generator/main</c>'s vars): whether it produces
    /// gravity, its breaker, which way its charge moves and the charge itself, 0 to 100.
    /// </summary>
    public struct GravityGeneratorState
    {
        /// <summary>/tg/ <c>on</c>: it produces gravity.</summary>
        public bool On;

        /// <summary>/tg/ <c>breaker</c>: the panel's power switch.</summary>
        public bool Breaker;

        public GravityChargeState Charging;

        /// <summary>/tg/ <c>charge_count</c>, 0 to <see cref="GravityGeneratorRules.FullCharge"/>.</summary>
        public int Charge;

        /// <summary>A mapped station generator: on, breaker up, fully charged (/tg/ <c>main/station</c>).</summary>
        public static GravityGeneratorState Running => new()
        {
            On = true, Breaker = true, Charging = GravityChargeState.Idle, Charge = GravityGeneratorRules.FullCharge,
        };

        /// <summary>One mapped switched off: breaker down, empty (/tg/ <c>main/off</c>).</summary>
        public static GravityGeneratorState Off => new()
        {
            On = false, Breaker = false, Charging = GravityChargeState.Idle, Charge = 0,
        };
    }

    /// <summary>
    /// /tg/ <c>gravitygenerator.dm</c> as pure functions (design gravity.md). The machine process runs every
    /// <see cref="ProcessSeconds"/>: charging adds <see cref="ChargeStep"/> a step and discharging takes it away, so a full
    /// spin-up or run-down takes 100 s. Gravity comes on only once the charge reaches full and goes off only once it
    /// reaches empty, so losing power or flipping the breaker gives the station 100 s before it floats.
    /// </summary>
    public static class GravityGeneratorRules
    {
        /// <summary>/tg/ <c>SSmachines</c> wait: the generator's <c>process()</c> runs every 2 s.</summary>
        public const float ProcessSeconds = 2f;

        public const int FullCharge = 100;

        /// <summary>Charge up to which /tg/ draws no core overlay.</summary>
        public const int CoreDarkBelow = 20;

        /// <summary>/tg/: <c>charge_count += 2</c> or <c>-= 2</c> each process.</summary>
        public const int ChargeStep = 2;

        /// <summary>/tg/: <c>empulse.ogg</c> when the charge is a multiple of 4, three times in four.</summary>
        public const int PulseEvery = 4;

        public const float PulseChance = 0.75f;

        /// <summary>
        /// Draw while it produces gravity, kW: /tg/ <c>active_power_usage = BASE_MACHINE_ACTIVE_CONSUMPTION * 3</c>,
        /// 1 kW × 3, on the environment channel. Charging, discharging and off it draws nothing (<c>idle_power_usage = 0</c>).
        /// </summary>
        public const float ActiveDrawKw = 3f;

        /// <summary>
        /// /tg/ <c>gravity_field = new(src, 2, TRUE, 6)</c>: while on, tiles within 2 of the generator have gravity 6.
        /// Here they are the tiles within 2 of the footprint's centre tile, a 5 × 5 square.
        /// </summary>
        public const int FieldRangeTiles = 2;

        /// <summary>How far above or below the generator's floor the heavy field reaches, metres.</summary>
        public const float FieldHeight = 2.5f;

        /// <summary>The field's gravity, in standard gravities.</summary>
        public const float FieldGravity = 6f;

        /// <summary>/tg/ <c>GRAVITY_DAMAGE_THRESHOLD</c>: brute starts at 3 g.</summary>
        public const float DamageThreshold = 3f;

        /// <summary>/tg/ <c>GRAVITY_DAMAGE_SCALING</c>: brute per second per g past the threshold.</summary>
        public const float DamageScaling = 0.5f;

        /// <summary>/tg/ <c>GRAVITY_DAMAGE_MAXIMUM</c>: the most brute a second.</summary>
        public const float DamageMaximum = 1.5f;

        /// <summary>
        /// Share of its speed a body keeps in the field. /tg/ adds <c>gravity - 1</c> (5) to the move delay, which leaves a
        /// running body about a sixth of its speed and a walking one under half; one factor for both here.
        /// </summary>
        public const float FieldSpeedFactor = 0.3f;

        /// <summary>/tg/ <c>set_power()</c>: charge up while powered with the breaker on, else run down.</summary>
        public static void SetPower(ref GravityGeneratorState state, bool powered)
        {
            state.Charging = powered && state.Breaker ? GravityChargeState.Charging : GravityChargeState.Discharging;
        }

        /// <summary>The panel's power switch: set the breaker, then <see cref="SetPower"/> (/tg/ <c>gentoggle</c>).</summary>
        public static void SetBreaker(ref GravityGeneratorState state, bool breaker, bool powered)
        {
            state.Breaker = breaker;
            SetPower(ref state, powered);
        }

        /// <summary>/tg/ <c>process()</c>: one machine step.</summary>
        public static GravityStep Step(ref GravityGeneratorState state)
        {
            switch (state.Charging)
            {
                case GravityChargeState.Charging when state.Charge >= FullCharge:
                    state.Charging = GravityChargeState.Idle;
                    state.On = true;
                    return GravityStep.Enabled;
                case GravityChargeState.Discharging when state.Charge <= 0:
                    state.Charging = GravityChargeState.Idle;
                    state.On = false;
                    return GravityStep.Disabled;
                case GravityChargeState.Charging:
                    state.Charge = Mathf.Min(state.Charge + ChargeStep, FullCharge);
                    return GravityStep.Moved;
                case GravityChargeState.Discharging:
                    state.Charge = Mathf.Max(state.Charge - ChargeStep, 0);
                    return GravityStep.Moved;
                default:
                    return GravityStep.None;
            }
        }

        /// <summary>Whether this step's charge sounds a pulse (/tg/ <c>charge_count % 4 == 0 &amp;&amp; prob(75)</c>).</summary>
        public static bool PulseDue(int charge, float roll01) => charge % PulseEvery == 0 && roll01 < PulseChance;

        /// <summary>
        /// How built the core looks for a charge, 0 to 1: dark to 20, as /tg/ draws no core overlay there, then growing
        /// through its <c>startup</c>, <c>idle</c> and <c>activating</c> overlays to <c>activated</c>, full at 100.
        /// </summary>
        public static float CoreLevel(float charge) =>
            charge <= CoreDarkBelow ? 0f : charge >= FullCharge ? 1f : (charge - CoreDarkBelow) / (FullCharge - CoreDarkBelow);

        /// <summary>
        /// How much of a core ring's arc is drawn at a <see cref="CoreLevel"/>, ring 0 the outermost. Each starts a quarter
        /// of the way after the one outside it and takes half the climb: the outer ring is whole at 60 % charge, the inner
        /// one starts there and closes at 100 %, /tg/'s ring forming over <c>activating</c> and whole at <c>activated</c>.
        /// </summary>
        public static float RingFill(float level, int ring)
        {
            float fill = (level - ring * 0.25f) / 0.5f;
            return fill <= 0f ? 0f : fill >= 1f ? 1f : fill;
        }

        /// <summary>/tg/ <c>get_status()</c>: the machine's lights are lit while it is on or its charge is moving.</summary>
        public static bool LightsOn(in GravityGeneratorState state) => state.On || state.Charging != GravityChargeState.Idle;

        /// <summary>
        /// Whether the station has gravity: every generator it has must be off for it to float. A map with no generator
        /// keeps its gravity, so test rooms and maps made before the generator don't float (design gravity.md §2), unless
        /// the <c>gravity</c> command turned it off (<paramref name="withoutGenerators"/>).
        /// </summary>
        public static bool StationHasGravity(int generators, int producing, bool withoutGenerators = true) =>
            generators == 0 ? withoutGenerators : producing > 0;

        /// <summary>
        /// The <c>gravity</c> command's state for a generator, at once: on is full, breaker up and giving gravity; off is
        /// empty with the breaker down. Then <see cref="SetPower"/>, so one with no power runs down from full as usual.
        /// </summary>
        public static GravityGeneratorState Forced(bool on, bool powered)
        {
            GravityGeneratorState state = on ? GravityGeneratorState.Running : GravityGeneratorState.Off;
            SetPower(ref state, powered);
            return state;
        }

        /// <summary>
        /// /tg/ <c>handle_high_gravity()</c>: brute a second at <paramref name="gravity"/> g, nothing below
        /// <see cref="DamageThreshold"/>.
        /// </summary>
        public static float BrutePerSecond(float gravity) =>
            gravity < DamageThreshold ? 0f : Mathf.Min(DamageScaling * (gravity - DamageThreshold), DamageMaximum);

        /// <summary>Whether <paramref name="point"/> is in the heavy field of a generator centred on <paramref name="centre"/>.</summary>
        public static bool InField(Vector3 centre, Vector3 point)
        {
            float reach = FieldRangeTiles + 0.5f;
            return Mathf.Abs(point.x - centre.x) <= reach
                && Mathf.Abs(point.z - centre.z) <= reach
                && Mathf.Abs(point.y - centre.y) <= FieldHeight;
        }
    }
}
