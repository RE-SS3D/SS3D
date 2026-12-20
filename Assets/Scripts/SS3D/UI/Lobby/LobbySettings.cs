#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using Coimbra;
using UnityEngine;

namespace SS3D.UI.Lobby
{
    /// <summary>
    /// The lobby shell's layout knobs (also the round's Escape menu, which is the same shell): one scale for the whole
    /// shell and one per part. Edit in Project Settings › SS3D › UI › Lobby; in Play every change shows on the next frame.
    /// A part's size is the global scale times its own, on top of the player's UI Scale. The sidebar and the panel keep
    /// their places against the screen's edges and the character stage fills what they leave (<see cref="LobbyScaler"/>).
    /// Without the asset (a test, a stripped build) the defaults below apply.
    /// </summary>
    [ProjectSettings("SS3D/UI", "Lobby")]
    public sealed class LobbySettings : ScriptableSettings
    {
        public const int MinPercent = 50;
        public const int MaxPercent = 150;

        [Header("Scale (%)")]
        [Tooltip("Multiplies every part below: the whole lobby, as the player's UI Scale does.")]
        [Range(MinPercent, MaxPercent)]
        [SerializeField]
        private int _global = 100;

        [Tooltip("The left column: round, Ready and Observe, music, Report a bug and Quit.")]
        [Range(MinPercent, MaxPercent)]
        [SerializeField]
        private int _sidebar = 100;

        [Tooltip("The character in the middle: the name plate and Switch / Edit character (the model fills the room left).")]
        [Range(MinPercent, MaxPercent)]
        [SerializeField]
        private int _stage = 100;

        [Tooltip("The panel on the right: Info, Chat, Players, Settings and the admin tabs.")]
        [Range(MinPercent, MaxPercent)]
        [SerializeField]
        private int _panel = 100;

        [Tooltip("The Join picker's card, mid-round.")]
        [Range(MinPercent, MaxPercent)]
        [SerializeField]
        private int _joinPicker = 100;

        private static LobbySettings Cached;
        private static LobbySettings Defaults;
        private static int LastLookupFrame = -1;

        /// <summary>The settings asset, or the defaults until it is loaded (looked up at most once a frame).</summary>
        public static LobbySettings Current
        {
            get
            {
                if (Cached == null && LastLookupFrame != Time.frameCount)
                {
                    LastLookupFrame = Time.frameCount;
                    Cached = GetOrFind<LobbySettings>();
                }

                if (Cached != null)
                {
                    return Cached;
                }

                if (Defaults == null)
                {
                    Defaults = CreateInstance<LobbySettings>();
                    Defaults.hideFlags = HideFlags.HideAndDontSave;
                }

                return Defaults;
            }
        }

        /// <summary>The whole shell's scale as a factor (1 = as designed), drawn on the shell itself.</summary>
        public float Global => Factor(_global);

        /// <summary>A part's own scale as a factor, inside the shell's (so on screen it is times <see cref="Global"/>).</summary>
        public float Sidebar => Factor(_sidebar);

        public float Stage => Factor(_stage);

        public float Panel => Factor(_panel);

        public float JoinPicker => Factor(_joinPicker);

        private static float Factor(int percent) => Mathf.Clamp(percent, MinPercent, MaxPercent) / 100f;
    }
}
