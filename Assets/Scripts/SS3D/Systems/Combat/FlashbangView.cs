using Coimbra;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// Client: a primed flashbang glows red as far as it will knock people down, as /tg/'s does, and goes off in one white
    /// light that dies away. What it does to a player's own eyes is <see cref="SensesView"/>'s.
    /// </summary>
    public sealed class FlashbangView : MonoBehaviour
    {
        private const float GlowIntensity = 5f;
        private const float BangLightRange = 9f;
        private const float BangLightIntensity = 40f;
        private const float BangSeconds = 0.35f;

        private static readonly Color GlowColor = new(1f, 0.08f, 0.05f);
        private static readonly Color BangColor = new(1f, 0.98f, 0.94f);

        private Flashbang _grenade;
        private Item _item;
        private Light _light;
        private float _bangLeft;

        /// <summary>The glow of <paramref name="grenade"/>, for as long as it exists.</summary>
        public static void Attach(Flashbang grenade, Item item)
        {
            if (!MuzzleFlashVfx.IsSupported || grenade.GetComponentInChildren<FlashbangView>() != null)
            {
                return;
            }

            FlashbangView view = Build("Flashbang glow", GlowColor, FlashbangRules.KnockdownRange);
            view.transform.SetParent(grenade.transform, false);
            view._grenade = grenade;
            view._item = item;
            view._light.enabled = false;
        }

        /// <summary>The bang's light at <paramref name="at"/>. None for a player who asked for dark flashes.</summary>
        public static void Bang(Vector3 at)
        {
            if (!MuzzleFlashVfx.IsSupported || SensesView.WantsDarkFlashes)
            {
                return;
            }

            FlashbangView view = Build("Flashbang", BangColor, BangLightRange);
            view.transform.position = at;
            view._light.intensity = BangLightIntensity;
            view._bangLeft = BangSeconds;
        }

        private static FlashbangView Build(string name, Color color, float range)
        {
            GameObject host = new(name);
            FlashbangView view = host.AddComponent<FlashbangView>();
            view._light = host.AddComponent<Light>();
            view._light.type = LightType.Point;
            view._light.shadows = LightShadows.None;
            view._light.color = color;
            view._light.range = range;
            view._light.intensity = GlowIntensity;
            return view;
        }

        private void Update()
        {
            if (_grenade != null)
            {
                // In a bag it shows nothing.
                _light.enabled = _grenade.Primed && (_item.AppliedHolder == null || !_item.AppliedHolder.HideItems);
                return;
            }

            _bangLeft -= Time.deltaTime;
            if (_bangLeft <= 0f)
            {
                gameObject.Dispose(true);
                return;
            }

            float left = _bangLeft / BangSeconds;
            _light.intensity = BangLightIntensity * left * left;
        }
    }
}
