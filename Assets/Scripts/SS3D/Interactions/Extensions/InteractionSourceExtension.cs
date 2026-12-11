using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Interactions.Extensions
{
    public static class InteractionSourceExtension
    {
        public static IInteractionSource GetRootSource(this IInteractionSource source)
        {
            IInteractionSource current = source;
            while (current.Source != null)
            {
                current = current.Source;
            }

            return current;
        }

        public static T GetComponent<T>(this IInteractionSource source) where T : class
        {
            GameObject gameObject = (source as IGameObjectProvider).GetGameObjectOrNull();
            return gameObject != null ? gameObject.GetComponent<T>() : null;
        }

		public static T GetComponentInParent<T>(this IInteractionSource source) where T : class
		{
			GameObject gameObject = (source as IGameObjectProvider).GetGameObjectOrNull();
			return gameObject != null ? gameObject.GetComponentInParent<T>() : null;
		}

		/// <summary>
		/// A component on whoever does the interaction, or above it: looked for from the root source (the hand), not
		/// from what the hand holds, which can carry one of its own. A severed head is a <c>Human</c> (its brain keeps
		/// the mind), so <c>GetComponentInParent&lt;Entity&gt;</c> from a held head finds the head.
		/// </summary>
		public static T GetActorComponent<T>(this IInteractionSource source) where T : class
		{
			return source != null ? source.GetRootSource().GetComponentInParent<T>() : null;
		}

		public static T GetComponentInTree<T>(this IInteractionSource source) where T: class
        {
            return GetComponentInTree<T>(source, out IGameObjectProvider _);
        }
        
        public static T GetComponentInTree<T>(this IInteractionSource source, out IGameObjectProvider provider) where T: class
        {
            IInteractionSource current = source;
            while (current != null)
            {
                GameObject gameObject = (current as IGameObjectProvider).GetGameObjectOrNull();
                if (gameObject != null)
                {
                    T component = gameObject.GetComponent<T>();
                    if (component != null)
                    {
                        provider = (IGameObjectProvider)current;
                        return component;
                    }
                }
                current = current.Source;
            }

            provider = null;
            return null;
        }

        public static RangeLimit GetRange(this IInteractionSource source)
        {
            IInteractionRangeLimit limit = source.GetComponentInTree<IInteractionRangeLimit>();
            return limit?.GetInteractionRange() ?? RangeLimit.Max;
        }

        // public static Hands GetHands(this IInteractionSource source)
        // {
        //     return source.GetComponentInTree<Hands>();
        // }
        //
        // public static Entity GetEntity(this IInteractionSource source)
        // {
        //     return source.GetRootSource().GetComponent<Entity>();
        // }
    }    
}