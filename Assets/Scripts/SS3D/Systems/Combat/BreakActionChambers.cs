using System;
using SS3D.Systems.Health;

namespace SS3D.Systems.Combat
{
    /// <summary>What one barrel of a break-action gun holds. Packed into <see cref="BreakActionChambers"/>: append, never reorder.</summary>
    public enum ChamberState : byte
    {
        Empty = 0,
        Live = 1,
        Spent = 2,
    }

    /// <summary>
    /// A two-barrel break-action gun's action as one byte: open or shut, and what each barrel holds. Each trigger pull fires the
    /// first barrel with a live shell; breaking it open throws out the spent shells and keeps the live ones; a shell goes into the
    /// first empty barrel, one at a time, while it is open; it fires only shut. Pure, so the rules are tested without a network
    /// (<c>BreakActionChambersTests</c>); <c>BreakActionShotgun</c> syncs <see cref="Packed"/>.
    /// </summary>
    public readonly struct BreakActionChambers : IEquatable<BreakActionChambers>
    {
        /// <summary>Barrels, and so shells, in the gun.</summary>
        public const int Barrels = 2;

        private const int BitsPerBarrel = 2;
        private const int BarrelMask = 0x3;
        private const byte OpenBit = 1 << (Barrels * BitsPerBarrel);

        private readonly byte _packed;

        public BreakActionChambers(byte packed)
        {
            _packed = packed;
        }

        /// <summary>Shut with a live shell in each barrel: how the gun spawns.</summary>
        public static BreakActionChambers Loaded => new BreakActionChambers().With(0, ChamberState.Live).With(1, ChamberState.Live);

        /// <summary>The state as the byte the gun syncs.</summary>
        public byte Packed => _packed;

        public bool IsOpen => (_packed & OpenBit) != 0;

        /// <summary>Shots the trigger can fire now: the live shells while it is shut, none while it is open.</summary>
        public int ReadyRounds => IsOpen ? 0 : Count(ChamberState.Live);

        /// <summary>It is open with a barrel free for a shell.</summary>
        public bool CanLoad => IsOpen && Count(ChamberState.Empty) > 0;

        public ChamberState this[int barrel]
        {
            get
            {
                if (barrel < 0 || barrel >= Barrels)
                {
                    throw new ArgumentOutOfRangeException(nameof(barrel));
                }

                return (ChamberState)((_packed >> (barrel * BitsPerBarrel)) & BarrelMask);
            }
        }

        public int Count(ChamberState state)
        {
            int count = 0;
            for (int barrel = 0; barrel < Barrels; barrel++)
            {
                if (this[barrel] == state)
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>The same action with <paramref name="barrel"/> holding <paramref name="state"/>.</summary>
        public BreakActionChambers With(int barrel, ChamberState state)
        {
            if (barrel < 0 || barrel >= Barrels)
            {
                throw new ArgumentOutOfRangeException(nameof(barrel));
            }

            int shift = barrel * BitsPerBarrel;
            int cleared = _packed & ~(BarrelMask << shift);
            return new BreakActionChambers((byte)(cleared | (((int)state & BarrelMask) << shift)));
        }

        /// <summary>
        /// A trigger pull: shut with a live shell, the first live barrel fires and its shell is spent. False (and
        /// <paramref name="barrel"/> -1) when open or with no live shell: a dry click.
        /// </summary>
        public bool TryFire(out BreakActionChambers next, out int barrel)
        {
            next = this;
            barrel = -1;
            if (IsOpen)
            {
                return false;
            }

            for (int i = 0; i < Barrels; i++)
            {
                if (this[i] == ChamberState.Live)
                {
                    next = With(i, ChamberState.Spent);
                    barrel = i;
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Breaks it open: every spent shell is thrown out (its barrel empties) and live ones stay. <paramref name="ejected"/> has bit
        /// <c>1 &lt;&lt; barrel</c> set for each barrel thrown out. Already open: unchanged, nothing thrown out.
        /// </summary>
        public BreakActionChambers Open(out int ejected)
        {
            ejected = 0;
            if (IsOpen)
            {
                return this;
            }

            BreakActionChambers next = new((byte)(_packed | OpenBit));
            for (int barrel = 0; barrel < Barrels; barrel++)
            {
                if (this[barrel] == ChamberState.Spent)
                {
                    next = next.With(barrel, ChamberState.Empty);
                    ejected |= 1 << barrel;
                }
            }

            return next;
        }

        /// <summary>Shuts it, whatever is in the barrels.</summary>
        public BreakActionChambers Close() => new((byte)(_packed & ~OpenBit));

        /// <summary>A shell into the first empty barrel while it is open; false when shut or full.</summary>
        public bool TryLoad(out BreakActionChambers next, out int barrel)
        {
            next = this;
            barrel = -1;
            if (!IsOpen)
            {
                return false;
            }

            for (int i = 0; i < Barrels; i++)
            {
                if (this[i] == ChamberState.Empty)
                {
                    next = With(i, ChamberState.Live);
                    barrel = i;
                    return true;
                }
            }

            return false;
        }

        public bool Equals(BreakActionChambers other) => _packed == other._packed;

        public override bool Equals(object obj) => obj is BreakActionChambers other && Equals(other);

        public override int GetHashCode() => _packed;

        public override string ToString() => (IsOpen ? "open" : "shut") + " [" + this[0] + ", " + this[1] + "]";
    }

    /// <summary>
    /// What the debug double-barrel shotgun's hit does besides its damage (<c>ShotgunBlast</c>): the limb it hits comes off, and
    /// any hit on a body may gib it. Pure, so the rules are tested without a body.
    /// </summary>
    public static class ShotgunBlastRules
    {
        /// <summary>The zone hit comes off: a head, arm or leg. The chest and groin only take the damage.</summary>
        public static bool SeversZone(BodyZone zone) => HealthSimulation.IsSeverableZone(zone);

        /// <summary>A roll in [0, 1) gibs the target when it is under <paramref name="chance"/> (0 never, 1 always).</summary>
        public static bool RollsGib(float roll, float chance) => chance > 0f && roll < chance;
    }
}
