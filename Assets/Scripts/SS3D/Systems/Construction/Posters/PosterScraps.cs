using FishNet;
using FishNet.Object.Synchronizing;
using SS3D.Core.Behaviours;
using UnityEngine;

namespace SS3D.Systems.Construction.Posters
{
    /// <summary>
    /// The scraps a ripped-down poster leaves on the floor, showing its print (construction.md §9c). Everything else about
    /// them is floor litter: the prefab also carries Cleaning's FloorLitter, so a mop takes them up. The ripped posters hold
    /// the prefab; <c>PosterPrefabRecipe</c> builds it from the owner's mesh in SS3D-Art's <c>Posters.blend</c>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PosterScraps : NetworkActor
    {
        private readonly SyncVar<string> _torn = new();

        private Material _ownMaterial;

        /// <summary>The poster these were torn from: its tile asset name, <see cref="PosterHangRules.DefaultKind"/> when unset.</summary>
        public string Torn => string.IsNullOrEmpty(_torn.Value) ? PosterHangRules.DefaultKind : _torn.Value;

        /// <summary>Server: leaves <paramref name="prefab"/>, torn from <paramref name="tornKind"/>, on the floor at <paramref name="feet"/>.</summary>
        public static void ServerLeave(PosterScraps prefab, string tornKind, Vector3 feet)
        {
            if (prefab == null || !InstanceFinder.IsServerStarted)
            {
                return;
            }

            PosterScraps left = Instantiate(prefab, feet, Quaternion.Euler(0f, Random.value * 360f, 0f));
            left._torn.Value = tornKind;
            InstanceFinder.ServerManager.Spawn(left.gameObject);
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            ShowPrint();
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _torn.OnChange += HandleTornChanged;
        }

        private void HandleTornChanged(string previous, string next, bool asServer)
        {
            if (!asServer)
            {
                ShowPrint();
            }
        }

        private void ShowPrint()
        {
            if (!TryGetComponent(out MeshRenderer scraps))
            {
                return;
            }

            if (_ownMaterial == null)
            {
                _ownMaterial = scraps.sharedMaterial;
            }

            RolledPoster.DrawPrint(scraps, Torn, _ownMaterial);
        }
    }
}
