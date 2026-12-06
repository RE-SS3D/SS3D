using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Interactions.Extensions
{
    /// <summary>
    /// Destroy-safe access to <see cref="IGameObjectProvider.GameObject"/>. UI that outlives its world object (a radial
    /// menu or examine overlay still showing a despawned target) holds the provider as an interface, and the interface
    /// null check misses a destroyed Unity object: reading <c>gameObject</c> off it throws, and a cached reference is a
    /// destroyed GameObject that throws on <c>GetComponent</c>. These return a real null instead.
    /// </summary>
    public static class GameObjectProviderExtensions
    {
        /// <summary>
        /// The provider's GameObject, or null when the provider or its GameObject was destroyed (or the provider is null).
        /// </summary>
        public static GameObject GetGameObjectOrNull(this IGameObjectProvider provider)
        {
            if (provider == null || (provider is Object unityObject && unityObject == null))
            {
                return null;
            }

            GameObject gameObject = provider.GameObject;
            return gameObject != null ? gameObject : null;
        }

        /// <summary>
        /// True when <paramref name="participant"/> (an interaction source or target) was a world object that has since
        /// been destroyed. Null is not destroyed: an interaction without a target is valid.
        /// </summary>
        public static bool IsDestroyedParticipant(object participant)
        {
            return participant switch
            {
                Object unityObject => unityObject == null,
                IGameObjectProvider provider => provider.GetGameObjectOrNull() == null,
                _ => false,
            };
        }
    }
}
