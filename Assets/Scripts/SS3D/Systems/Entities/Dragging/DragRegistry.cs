#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Attributes;

namespace SS3D.Systems.Entities.Dragging
{
    /// <summary>
    /// Who drags what, on every peer: fed by each drag target's replicated drag events, so a remote client knows
    /// its own body is dragging without a second SyncVar on the dragger (plan Decision 24's pattern). Keys are the
    /// dragger's <c>NetworkObject</c> and values the target behaviour; plain objects keep it testable.
    /// </summary>
    public static class DragRegistry
    {
        private static readonly Dictionary<object, object> TargetByDragger = new();

        /// <summary>Any drag started or ended on this peer (the HUD's reserved badge listens).</summary>
        // Subscribers: the HUD while it is bound to the local player; all live within a session.
        [SessionScoped]
        public static event System.Action Changed;

        /// <summary>Its subscribers are the session's and take their handlers off when they go; one left is a leak.</summary>
        [SessionReset(StateScope.Session)]
        private static int DropSessionHandlers()
        {
            int found = Changed?.GetInvocationList().Length ?? 0;
            Changed = null;
            return found;
        }

        /// <summary>A target's dragger changed from <paramref name="previous"/> to <paramref name="next"/> (either may be null).</summary>
        public static void OnDraggerChanged(object target, object previous, object next)
        {
            if (previous != null && TargetByDragger.TryGetValue(previous, out object held) && ReferenceEquals(held, target))
            {
                TargetByDragger.Remove(previous);
            }

            if (next != null)
            {
                TargetByDragger[next] = target;
            }

            Changed?.Invoke();
        }

        /// <summary>Everything being dragged right now (airlocks hold open for them, Decision 15).</summary>
        public static Dictionary<object, object>.ValueCollection Targets => TargetByDragger.Values;

        public static bool TryGetTarget(object dragger, out object target)
        {
            target = null;
            return dragger != null && TargetByDragger.TryGetValue(dragger, out target) && target != null;
        }

        /// <summary>The target went away (despawn): drop any drag of it.</summary>
        public static void Forget(object target)
        {
            object found = null;
            foreach (KeyValuePair<object, object> pair in TargetByDragger)
            {
                if (ReferenceEquals(pair.Value, target))
                {
                    found = pair.Key;
                    break;
                }
            }

            if (found != null)
            {
                TargetByDragger.Remove(found);
                Changed?.Invoke();
            }
        }

        /// <summary>Tests and domain reloads.</summary>
        public static void Clear() => TargetByDragger.Clear();
    }
}
