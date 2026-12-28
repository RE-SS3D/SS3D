using UnityEngine;

namespace SS3D.Systems.Hunger
{
    /// <summary>Food with something in it besides nutrition: a plant's produce and its reagents. On the food's root.</summary>
    public interface IBiteListener
    {
        /// <summary>Server: <paramref name="eater"/> takes a bite, one of the <paramref name="bitesLeft"/> that were left.</summary>
        void ServerBitten(GameObject eater, int bitesLeft);
    }
}
