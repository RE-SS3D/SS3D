using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Interactions.Extensions
{
    public static class InteractionTargetExtensions
    {

        /// <summary>
        /// The target's GameObject, or null when it has none or it was destroyed (<see cref="GameObjectProviderExtensions"/>).
        /// </summary>
        public static GameObject GetGameObject(this IInteractionTarget target)
        {
            return (target as IGameObjectProvider).GetGameObjectOrNull();
        }

        public static T GetComponent<T>(this IInteractionTarget target) where T : class
        {
            GameObject gameObject = target.GetGameObject();
            return gameObject != null ? gameObject.GetComponent<T>() : null;
        }

		/// <summary>
		/// Get a component T in parent of a IInteraction target.
		/// </summary>
		public static T GetComponentInParent<T>(this IInteractionTarget target) where T : class
		{
			GameObject go = target.GetGameObject();
			while (go != null)
			{
				var component = go.gameObject.GetComponent<T>();
				if (component != null)
				{
					return component;
				}
				Transform parent = go.transform.parent;
				go = parent != null ? parent.gameObject : null;
			}

			return null;
		}
	}
}