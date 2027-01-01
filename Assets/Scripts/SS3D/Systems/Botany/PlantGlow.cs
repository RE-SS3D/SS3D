using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Botany
{
    /// <summary>The light a glowing plant or its produce gives off (botany.md §6), farther with potency.</summary>
    public static class PlantGlow
    {
        private const string LightName = "Glow";

        /// <summary>Lights <paramref name="parent"/> as <paramref name="traits"/> say, or puts its light out. An <paramref name="item"/>'s is dark while it is stored out of sight.</summary>
        public static void Show(Transform parent, PlantTrait traits, int potency, Vector3 at, Item item = null)
        {
            Transform existing = parent.Find(LightName);
            if ((traits & PlantTraits.Glows) == 0)
            {
                if (existing != null)
                {
                    existing.gameObject.SetActive(false);
                }

                return;
            }

            if (existing == null)
            {
                existing = new GameObject(LightName, typeof(Light)).transform;
                existing.SetParent(parent, false);
                if (item != null)
                {
                    existing.gameObject.AddComponent<ItemGlow>().Follow(item);
                }
            }

            existing.gameObject.SetActive(true);
            existing.localPosition = at;
            Light light = existing.GetComponent<Light>();
            light.type = LightType.Point;
            light.shadows = LightShadows.None;
            light.color = ColourOf(traits);
            light.range = RangeOf(potency);
            light.intensity = (traits & PlantTrait.ShadowGlow) != 0 ? 0.4f : 1.2f;
        }

        /// <summary>/tg/'s <c>1.4 + potency × 0.03</c> tiles.</summary>
        public static float RangeOf(int potency) => 1.4f + (potency * 0.03f);

        private static Color ColourOf(PlantTrait traits) =>
            (traits & PlantTrait.YellowGlow) != 0 ? new Color(1f, 0.9f, 0.4f)
            : (traits & PlantTrait.GreenGlow) != 0 ? new Color(0.35f, 1f, 0.35f)
            : (traits & PlantTrait.ShadowGlow) != 0 ? new Color(0.5f, 0.25f, 0.8f)
            : new Color(0.6f, 1f, 0.75f);
    }
}
