using Coimbra;
using UnityEngine;

namespace SS3D.UI.Shell.Hud
{
    /// <summary>
    /// The in-round HUD's layout knobs: one scale for the whole HUD, one per element, compact storage panels, and how
    /// far apart <see cref="HudLayout"/> keeps the static elements. Edit in Project Settings › SS3D › UI › HUD; in Play
    /// every change shows on the next frame. An element's size is the global scale times its own, on top of the player's
    /// UI Scale. Without the asset (a test, a stripped build) the defaults below apply.
    /// </summary>
    [ProjectSettings("SS3D/UI", "HUD")]
    public sealed class HudSettings : ScriptableSettings
    {
        public const int MinPercent = 50;
        public const int MaxPercent = 150;

        [Header("Scale (%)")]
        [Tooltip("Multiplies every element below.")]
        [Range(MinPercent, MaxPercent)]
        [SerializeField]
        private int _global = 100;

        [Tooltip("The two hands, with the belt, ID, back, pocket and EVA switches beside them.")]
        [Range(MinPercent, MaxPercent)]
        [SerializeField]
        private int _hands = 100;

        [Tooltip("The worn-gear grid, bottom left.")]
        [Range(MinPercent, MaxPercent)]
        [SerializeField]
        private int _equipment = 100;

        [Tooltip("The help/harm toggle, bottom right.")]
        [Range(MinPercent, MaxPercent)]
        [SerializeField]
        private int _intent = 100;

        [Tooltip("Health, body and internals down the right edge.")]
        [Range(MinPercent, MaxPercent)]
        [SerializeField]
        private int _vitals = 100;

        [Tooltip("The alert icons, top right.")]
        [Range(MinPercent, MaxPercent)]
        [SerializeField]
        private int _alerts = 100;

        [Tooltip("The ability bar over the hands.")]
        [Range(MinPercent, MaxPercent)]
        [SerializeField]
        private int _abilityBar = 100;

        [Tooltip("Radio cards on the left and the station announcement banner.")]
        [Range(MinPercent, MaxPercent)]
        [SerializeField]
        private int _radioFeed = 100;

        [Tooltip("The OOC tab and its column.")]
        [Range(MinPercent, MaxPercent)]
        [SerializeField]
        private int _oocColumn = 100;

        [Tooltip("Open storage panels.")]
        [Range(MinPercent, MaxPercent)]
        [SerializeField]
        private int _storagePanels = 100;

        [Header("Storage panels")]
        [Tooltip("The grid alone: no name, weight bar or close button; a slot's open button opens and closes its panel.")]
        [SerializeField]
        private bool _compactStoragePanels;

        [Header("Overlaps")]
        [Tooltip("Moves the static elements apart when they would overlap: the equipment, vitals, ability bar and OOC tab " +
            "up, the alerts left; an open storage panel moves up off any of them (not off another panel). The hands and the " +
            "help/harm toggle never move; radio cards are left alone.")]
        [SerializeField]
        private bool _pushApartOverlaps = true;

        [Tooltip("Space kept between pushed-apart elements, in HUD pixels.")]
        [Range(0, 40)]
        [SerializeField]
        private int _overlapGap = 8;

        private static HudSettings Cached;
        private static HudSettings Defaults;
        private static int LastLookupFrame = -1;

        /// <summary>The settings asset, or the defaults until it is loaded (looked up at most once a frame).</summary>
        public static HudSettings Current
        {
            get
            {
                if (Cached == null && LastLookupFrame != Time.frameCount)
                {
                    LastLookupFrame = Time.frameCount;
                    Cached = GetOrFind<HudSettings>();
                }

                if (Cached != null)
                {
                    return Cached;
                }

                if (Defaults == null)
                {
                    Defaults = CreateInstance<HudSettings>();
                    Defaults.hideFlags = HideFlags.HideAndDontSave;
                }

                return Defaults;
            }
        }

        public bool CompactStoragePanels => _compactStoragePanels;

        public bool PushApartOverlaps => _pushApartOverlaps;

        public float OverlapGap => _overlapGap;

        /// <summary>The element's drawn scale: the global percentage times its own, as a factor (1 = as designed).</summary>
        public float ScaleOf(HudElement element) => Factor(_global) * Factor(PercentOf(element));

        private int PercentOf(HudElement element)
        {
            return element switch
            {
                HudElement.Hands => _hands,
                HudElement.Equipment => _equipment,
                HudElement.Intent => _intent,
                HudElement.Vitals => _vitals,
                HudElement.Alerts => _alerts,
                HudElement.AbilityBar => _abilityBar,
                HudElement.RadioFeed => _radioFeed,
                HudElement.OocColumn => _oocColumn,
                HudElement.StoragePanels => _storagePanels,
                _ => 100,
            };
        }

        private static float Factor(int percent) => Mathf.Clamp(percent, MinPercent, MaxPercent) / 100f;
    }
}
