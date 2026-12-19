using System;
using FishNet;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Assembly;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Construction.Posters
{
    /// <summary>
    /// What a bare hand leaves of a poster (/tg/ <c>/obj/structure/sign/poster/ripped</c>): ragged strips at the edges that
    /// still show the torn poster's print, taking up the wall face until wirecutters clear them (construction.md §9c). It
    /// can't be ripped again. Two wall mounts, one for each poster shape (<see cref="VerticalTileName"/>,
    /// <see cref="HorizontalTileName"/>); <c>PosterPrefabRecipe</c> builds them from the owner's meshes of the same names in
    /// SS3D-Art's <c>Posters.blend</c>, and each wall poster names its own (<see cref="WallPoster.RippedTile"/>).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlacedTileObject))]
    public sealed class RippedPoster : NetworkActor, IInteractionTarget, IGameObjectProvider, IPersistentSetup
    {
        /// <summary>What a portrait poster leaves, and the default.</summary>
        public const string VerticalTileName = "PosterVerticalRipped";

        /// <summary>What a landscape poster leaves.</summary>
        public const string HorizontalTileName = "PosterHorizontalRipped";

        private readonly SyncVar<string> _torn = new();

        private PlacedTileObject _placed;

        private Material _ownMaterial;

        /// <summary>The poster this was torn from: its tile asset name, <see cref="PosterHangRules.DefaultKind"/> when unset.</summary>
        public string Torn => string.IsNullOrEmpty(_torn.Value) ? PosterHangRules.DefaultKind : _torn.Value;

        private PlacedTileObject Placed => _placed != null ? _placed : _placed = GetComponent<PlacedTileObject>();

        /// <summary>
        /// Server: puts the ripped poster <paramref name="tileName"/>, torn from <paramref name="tornKind"/>, on
        /// <paramref name="face"/> of the wall at <paramref name="wallWorld"/>, where that poster just was. False when the tile
        /// system or the asset isn't there.
        /// </summary>
        public static bool ServerPlace(Vector3 wallWorld, Direction face, string tornKind, string tileName)
        {
            if (!InstanceFinder.IsServerStarted || !SubSystems.TryGet(out TileSubSystem tiles)
                || tiles.GetAsset(tileName) is not TileObjectSo ripped)
            {
                return false;
            }

            PlaceResult placed = tiles.Construction.TryPlaceTile(ripped, wallWorld, face, replaceExisting: false);
            if (!placed.Success || placed.Instance == null || !placed.Instance.TryGetComponent(out RippedPoster remnant))
            {
                return false;
            }

            remnant.ServerSetTorn(tornKind);
            return true;
        }

        /// <summary>Server: which poster's print the strips show. The default kind is stored as unset, so a save stays sparse.</summary>
        public void ServerSetTorn(string kind)
        {
            // FishNet's [Server] does nothing in builds; a save restores this before the object spawns, when FishNet hasn't
            // initialized it and NetworkObject is still null, so only a client-only copy is refused.
            if (NetworkObject != null && NetworkObject.IsClientOnlyInitialized)
            {
                return;
            }

            _torn.Value = string.IsNullOrEmpty(kind) || kind == PosterHangRules.DefaultKind ? string.Empty : kind;
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _torn.OnChange += HandleTornChanged;
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            ShowPrint();
        }

        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => new IInteraction[]
        {
            new ClearInteraction(this),
        };

        string IPersistentSetup.SetupKey => "poster.torn";

        string IPersistentSetup.CaptureSetup() =>
            string.IsNullOrEmpty(_torn.Value) ? null : JsonUtility.ToJson(new TornSetup { kind = _torn.Value });

        void IPersistentSetup.RestoreSetup(string json) =>
            ServerSetTorn(string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<TornSetup>(json).kind);

        private void HandleTornChanged(string previous, string next, bool asServer) => ShowPrint();

        /// <summary>
        /// Draws the torn poster's material on the strips. Every poster's print is laid out on the same 0–1 UVs as the
        /// vertical one the mesh was cut from; a horizontal print shows squeezed, which nobody reads on a torn edge.
        /// </summary>
        private void ShowPrint()
        {
            MeshRenderer strips = GetComponentInChildren<MeshRenderer>();
            if (strips == null)
            {
                return;
            }

            if (_ownMaterial == null)
            {
                _ownMaterial = strips.sharedMaterial;
            }

            GameObject torn = RolledPoster.PrefabOfKind(Torn);
            MeshRenderer print = torn != null ? torn.GetComponentInChildren<MeshRenderer>() : null;
            strips.sharedMaterial = print != null && print.sharedMaterial != null ? print.sharedMaterial : _ownMaterial;
        }

        [Serializable]
        private struct TornSetup
        {
            public string kind;
        }

        /// <summary>Wirecutters clear the remnants away, leaving nothing (/tg/ <c>wirecutter_act</c> on a ruined poster, instant).</summary>
        private sealed class ClearInteraction : IToolInteraction
        {
            private readonly RippedPoster _remnant;

            public ClearInteraction(RippedPoster remnant) => _remnant = remnant;

            public int Priority => 40;

            public string GetName(InteractionEvent interactionEvent) => "Clear poster remnants";

            public string GetGenericName() => "PosterClearRemnants";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Discard;

            public bool CanInteract(InteractionEvent interactionEvent)
            {
                Hand hand = PosterMount.HandOf(interactionEvent);
                return _remnant != null && hand != null && interactionEvent.Source is Item held && held == hand.ItemInHand
                    && AssemblyToolCheck.MatchesTool(held, AssemblyToolKind.Wirecutters)
                    && PosterMount.InFront(_remnant.Placed, interactionEvent, out _) && InteractionExtensions.RangeCheck(interactionEvent);
            }

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (!InstanceFinder.IsServerStarted || !CanInteract(interactionEvent))
                {
                    return false;
                }

                Vector3 wall = _remnant.transform.position;
                if (PosterMount.ServerClear(_remnant.Placed))
                {
                    AssemblyToolAudio.ServerPlayWirecutters(wall);
                }

                return false;
            }
        }
    }
}
