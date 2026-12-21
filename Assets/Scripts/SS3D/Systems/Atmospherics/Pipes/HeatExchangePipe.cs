#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// Marks a Surface pipe as a heat-exchange pipe (atmospherics.md §6): its network trades heat
    /// with the room or space it runs through. Every other pipe is insulated.
    /// It glows while the gas in it is hot (<see cref="HeatGlow"/>); the server sets how much (<see cref="HeatGlowPublisher"/>).
    /// </summary>
    public sealed class HeatExchangePipe : NetworkBehaviour
    {
        /// <summary>Dark to full glow in two seconds, /tg/'s fade.</summary>
        private const float LevelsPerSecond = HeatGlow.MaxLevel / 2f;

        private static readonly List<MeshRenderer> Renderers = new();

        private readonly SyncVar<byte> _glow = new();

        private Material _cold;
        private float _shown;

        /// <summary>How much it glows, 0 to <see cref="HeatGlow.MaxLevel"/>, as the server last said.</summary>
        public byte Glow => _glow.Value;

        /// <summary>The glow it draws now, on its way to <see cref="Glow"/>.</summary>
        public byte ShownGlow => (byte)Mathf.RoundToInt(_shown);

        /// <summary>Server: false when the pipe isn't spawned yet, so it has to be told again.</summary>
        public bool ServerSetGlow(byte level)
        {
            if (!IsServerInitialized)
                return false;

            _glow.Value = level;
            return true;
        }

        public override void OnStartClient()
        {
            base.OnStartClient();

            // A pipe that comes into view is as hot as it is; only a change fades.
            _shown = _glow.Value;
            enabled = !Draw();
        }

        private void Awake()
        {
            _cold = TryGetComponent(out MeshRenderer own) ? own.sharedMaterial : null;
            _glow.OnChange += HandleGlowChanged;
            enabled = false;
        }

        private void OnDestroy() => _glow.OnChange -= HandleGlowChanged;

        // Runs only while the glow changes.
        private void Update()
        {
            _shown = Mathf.MoveTowards(_shown, _glow.Value, LevelsPerSecond * Time.deltaTime);
            if (Draw() && Mathf.Approximately(_shown, _glow.Value))
                enabled = false;
        }

        private void HandleGlowChanged(byte previous, byte next, bool asServer)
        {
            if (!asServer)
                enabled = true;
        }

        /// <summary>
        /// Puts the glow on the pipe and, once it burst, on its torn ends. False while something else (the map editor's
        /// dimmed layers) has its own material on it, which puts back what it found when it is done.
        /// </summary>
        private bool Draw()
        {
            Material wanted = HeatGlow.MaterialFor(_cold, ShownGlow);
            bool drawn = true;
            GetComponentsInChildren(true, Renderers);
            foreach (MeshRenderer renderer in Renderers)
            {
                Material current = renderer.sharedMaterial;
                if (current == wanted)
                    continue;

                if (HeatGlow.IsOf(_cold, current))
                    renderer.sharedMaterial = wanted;
                else
                    drawn = false;
            }

            Renderers.Clear();
            return drawn;
        }
    }
}
