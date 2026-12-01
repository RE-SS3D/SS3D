using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>What the viewer's parts share about the scene: the two lanes, finding bones, colouring props and timing.</summary>
    internal static class ViewerScene
    {
        internal const float ProceduralLaneX = -1.5f;
        internal const float TwinLaneX = 1.5f;

        internal static HumanoidCombatMode ModeOf(ViewerStance stance) => stance switch
        {
            ViewerStance.Melee => HumanoidCombatMode.Melee,
            ViewerStance.Rifle or ViewerStance.Pistol => HumanoidCombatMode.Ranged,
            _ => HumanoidCombatMode.Peaceful,
        };

        internal static Vector3 LaneOffset(float laneX) => new(laneX, 0f, 0f);

        internal static Transform FindDeep(Transform parent, string childName)
        {
            if (parent.name == childName)
            {
                return parent;
            }

            for (int i = 0; i < parent.childCount; i++)
            {
                Transform found = FindDeep(parent.GetChild(i), childName);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        internal static void SetColor(Renderer target, Color color)
        {
            if (target == null)
            {
                return;
            }

            Material material = target.material;
            material.color = color;
            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", color);
            }
        }

        /// <summary>A point between the frame before a mark and this one, at the mark's time.</summary>
        internal static Vector3 AtMark(Vector3 lastPoint, float lastTime, Vector3 point, float time, float mark)
        {
            if (float.IsNaN(lastTime) || time <= lastTime)
            {
                return point;
            }

            return Vector3.Lerp(lastPoint, point, Mathf.Clamp01((mark - lastTime) / (time - lastTime)));
        }
    }
}
