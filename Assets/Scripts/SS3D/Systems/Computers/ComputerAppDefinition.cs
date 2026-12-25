using SS3D.Systems.IdAccess;
using UnityEngine;

namespace SS3D.Systems.Computers
{
    /// <summary>
    /// One app as data (pda.md §3): its name, icon, size, who may get it, and which devices come with it. The code is two
    /// halves found by <see cref="Id"/>: a <see cref="ComputerApp"/> on the server and a view in the window. An app is added
    /// by putting an asset of this in a <c>Resources/ComputerApps</c> folder and writing the halves; nothing lists it.
    /// </summary>
    [CreateAssetMenu(menuName = "SS3D/Computers/App", fileName = "App")]
    public sealed class ComputerAppDefinition : ScriptableObject
    {
        public const float DefaultWatts = 2f;

        [Header("What it is")]
        [SerializeField]
        [Tooltip("Never changes: the code's two halves and saved devices know the app by it.")]
        private string _id;

        [SerializeField]
        private string _displayName;

        [SerializeField]
        [Tooltip("A shorter name for under the icon. Empty: the full name.")]
        private string _homeName;

        [SerializeField]
        [TextArea]
        private string _description;

        [SerializeField]
        [Tooltip("What it keeps on the device and loses when removed, such as: notes. Empty: nothing.")]
        private string _keeps;

        [SerializeField]
        [Tooltip("White on transparent; the theme colours it.")]
        private Texture2D _icon;

        [SerializeField]
        private ComputerAppCategory _category = ComputerAppCategory.DeviceTools;

        [Header("Which devices")]
        [SerializeField]
        [Tooltip("The devices it works on.")]
        private ComputerKinds _runsOn = ComputerKinds.Pda | ComputerKinds.Computer;

        [SerializeField]
        [Tooltip("The devices that have it from the start. None: it has to be installed.")]
        private ComputerKinds _comesWith = ComputerKinds.None;

        [SerializeField]
        [Tooltip("Part of the system: it can't be removed.")]
        private bool _isSystem;

        [Header("Getting and running it")]
        [SerializeField]
        [Tooltip("The Software Hub offers it.")]
        private bool _inStore = true;

        [SerializeField, Min(0)]
        [Tooltip("The storage it takes. A PDA holds 64.")]
        private int _size;

        [SerializeField]
        [Tooltip("AccessLevel bits: a card with any of these may download it. 0: anyone.")]
        private ulong _downloadAccessBits; // a ulong: Unity can't save a ulong-backed enum

        [SerializeField]
        [Tooltip("AccessLevel bits: a card with any of these may open it, every time. 0: anyone.")]
        private ulong _runAccessBits;

        [SerializeField]
        [Tooltip("It needs a signal to work.")]
        private bool _needsNetwork;

        [SerializeField, Min(0f)]
        [Tooltip("What it draws while open.")]
        private float _watts = DefaultWatts;

        [Header("On the home page")]
        [SerializeField]
        [Tooltip("Keeps a place of its own.")]
        private bool _hasHomePlace;

        [SerializeField]
        [Tooltip("That place: a column and a row, from the top left.")]
        private Vector2Int _homePlace;

        public string Id => _id;

        public string DisplayName => _displayName;

        public string HomeName => string.IsNullOrEmpty(_homeName) ? _displayName : _homeName;

        public string Description => _description;

        /// <summary>What removing it deletes; empty when nothing.</summary>
        public string Keeps => _keeps;

        public Texture2D Icon => _icon;

        public ComputerAppCategory Category => _category;

        public ComputerKinds RunsOn => _runsOn;

        public ComputerKinds ComesWith => _comesWith;

        public bool IsSystem => _isSystem;

        public bool InStore => _inStore;

        public int Size => _size;

        public AccessLevel DownloadAccess => (AccessLevel)_downloadAccessBits;

        public AccessLevel RunAccess => (AccessLevel)_runAccessBits;

        public bool NeedsNetwork => _needsNetwork;

        public float Watts => _watts;

        /// <summary>Its own place on the home page; null when it takes the first free one.</summary>
        public Vector2Int? HomePlace => _hasHomePlace ? _homePlace : null;
    }
}
