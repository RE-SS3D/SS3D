using System;
using UnityEngine;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// Authoring-time visual response for a gas in the GPU atmospherics passes.
    /// </summary>
    [Serializable]
    public struct GasVisualProfile
    {
        public Color ScatterColor;
        public float ScatterStrength;
        public Color EmissionColor;
        public float EmissionIntensity;
        public float DistortionScale;
        public float TurbulenceScale;

        /// <summary>
        /// 1 = a heavy gas: its haze lies on the floor as a layer that rises toward the ceiling as more of it collects
        /// (plasma). 0 = it fills the room's height evenly.
        /// </summary>
        public float GroundPool;

        public static GasVisualProfile Invisible =>
            new()
            {
                ScatterColor = Color.clear,
                ScatterStrength = 0f,
                EmissionColor = Color.clear,
                EmissionIntensity = 0f,
                DistortionScale = 0f,
                TurbulenceScale = 0f,
                GroundPool = 0f,
            };
    }
}
