using UnityEngine;

namespace SS3D.Rendering.URP
{
    /// <summary>
    /// The most of everything a stretch of the atmos atlas holds that a fullscreen atmos pass can draw, and from it which
    /// passes can change a pixel there. The limits mirror the early-outs in AtmosCommon.hlsl: lower them if the shaders
    /// start reacting sooner, or the effect silently never draws.
    /// </summary>
    public struct AtmosVisualPeaks
    {
        /// <summary>Least fire, and least profile strength, the shaders react to.</summary>
        public const float Visible = 0.001f;

        // ATMOS_POOL_VISIBLE_AMOUNT: a gas lying on the floor shows from here.
        private const float VisiblePool = 0.004f;

        // Fog of this density is under a quarter of an 8-bit step over the longest ray through the slab: breath in a
        // room a hair over one atmosphere, which used to march every pixel for nothing.
        private const float VisibleFog = 0.0005f;

        // AtmosTrySampleDistortion: heat counts this much beside the fog.
        private const float HeatWeight = 0.35f;

        /// <summary>Most of a drifting gas (1 = the molecules of a standard atmosphere).</summary>
        public float OpenGas;

        /// <summary>Most of a gas that lies on the floor, in the same measure.</summary>
        public float PooledGas;

        /// <summary>Most overpressure times how strongly the mix shows; over the fog scale it is the fog's density.</summary>
        public float Fog;

        /// <summary><see cref="Fog"/> times <see cref="Heat"/>, at the cell where that is most.</summary>
        public float HotFog;

        /// <summary>Most heat: 0 at room temperature, 1 where plasma lights.</summary>
        public float Heat;

        public bool Fire;

        /// <summary>Enough steam or tobacco smoke to show.</summary>
        public bool Haze;

        /// <summary>Burning, or hot enough to glow with something in the air that does.</summary>
        public bool Glows;

        /// <summary>For an atlas nothing is known about: every pass draws.</summary>
        public static AtmosVisualPeaks Unknown => new()
        {
            OpenGas = float.MaxValue, PooledGas = float.MaxValue, Fog = float.MaxValue, HotFog = float.MaxValue, Heat = 1f,
            Fire = true, Haze = true, Glows = true,
        };

        /// <summary>Whether gas, steam or smoke shows (AtmosScatter.shader).</summary>
        /// <param name="amountStart">The renderer's scatter amount start: less of a drifting gas is clear.</param>
        /// <param name="fogScale">Overpressure, in atmospheres, at which fog is full.</param>
        public readonly bool Scatters(float amountStart, float fogScale) =>
            Haze || OpenGas > amountStart || PooledGas > VisiblePool || Fog > VisibleFog * fogScale;

        /// <summary>Whether heat or fire bends the picture (AtmosDistortion.shader).</summary>
        /// <param name="fogScale">Overpressure, in atmospheres, at which fog is full.</param>
        public readonly bool Distorts(float fogScale) =>
            Fire || (HotFog / fogScale) + (HeatWeight * Heat * Heat) > Visible;

        public void Include(in AtmosVisualPeaks other)
        {
            OpenGas = Mathf.Max(OpenGas, other.OpenGas);
            PooledGas = Mathf.Max(PooledGas, other.PooledGas);
            Fog = Mathf.Max(Fog, other.Fog);
            HotFog = Mathf.Max(HotFog, other.HotFog);
            Heat = Mathf.Max(Heat, other.Heat);
            Fire |= other.Fire;
            Haze |= other.Haze;
            Glows |= other.Glows;
        }
    }
}
