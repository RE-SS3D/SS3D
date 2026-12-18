using SS3D.Systems.Atmospherics;
using System;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// The air a disposal unit has drawn in, and that a flush carries down the pipes (/tg/ a bin's <c>air_contents</c>): moles
    /// of each gas slot at one temperature.
    /// </summary>
    public sealed class DisposalAir
    {
        private readonly float[] _moles = new float[AtmosConstants.MaxGasTypes];

        public float Kelvin { get; private set; } = AtmosConstants.StandardTemperature;

        public float Moles { get; private set; }

        public float this[int gas] => _moles[gas];

        /// <summary>Its pressure filling <paramref name="litres"/>, kPa.</summary>
        public float PressureKpa(float litres) => Moles * AtmosConstants.GasConstant * Kelvin / litres;

        /// <summary>Adds <paramref name="moles"/> of a gas at <paramref name="kelvin"/>, mixing the temperatures by moles.</summary>
        public void Add(int gas, float moles, float kelvin)
        {
            if (moles <= 0f)
            {
                return;
            }

            float total = Moles + moles;
            Kelvin = ((Moles * Kelvin) + (moles * kelvin)) / total;
            _moles[gas] += moles;
            Moles = total;
        }

        /// <summary>Takes in all of <paramref name="other"/>, which is left empty.</summary>
        public void Add(DisposalAir other)
        {
            for (int gas = 0; gas < _moles.Length; gas++)
            {
                Add(gas, other._moles[gas], other.Kelvin);
            }

            other.Clear();
        }

        /// <summary>Everything in it, leaving it empty.</summary>
        public DisposalAir TakeAll()
        {
            DisposalAir taken = new() { Kelvin = Kelvin, Moles = Moles };
            Array.Copy(_moles, taken._moles, _moles.Length);
            Clear();
            return taken;
        }

        public void Clear()
        {
            Array.Clear(_moles, 0, _moles.Length);
            Moles = 0f;
            Kelvin = AtmosConstants.StandardTemperature;
        }
    }
}
