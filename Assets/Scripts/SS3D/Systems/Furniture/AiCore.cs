using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Comms;
using SS3D.Systems.Electricity;
using SS3D.Systems.Examine;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>What an <see cref="AiCore"/> shows on its screens, in the order of its face materials; the AI picks one.</summary>
    public enum AiCoreFace : byte
    {
        Calm,
        Pleased,
        Sly,
        Angry,
        Surprised,
        Bored,
        /// <summary>No AI lives in it this round: dark screens.</summary>
        None,
    }

    /// <summary>
    /// The machine the station AI lives in (ai-cyborgs.md §2). It runs on its room's power, and without that on a battery.
    /// With the battery empty or its casing smashed it is dark, and the AI with it. Its screens show the face the AI chose,
    /// dimmer as the battery drains.
    /// </summary>
    [RequireComponent(typeof(PlacedTileObject))]
    [RequireComponent(typeof(BasicPowerConsumer))]
    public sealed class AiCore : NetworkBehaviour, IDeviceMouth, IExamineContentProvider, IInteractionTarget, IGameObjectProvider
    {
        /// <summary>How long a full battery lasts; /tg/'s lasts 400 s (<c>ai/life.dm</c>), a long time to hold a room.</summary>
        public const float BatterySeconds = 180f;
        public const float RechargeSeconds = 180f;

        public const string OnBatteryKey = "examine.ai_core.on_battery";
        public const string OnBatteryFallback = "It runs on its battery.";
        public const string BatteryLowKey = "examine.ai_core.battery_low";
        public const string BatteryLowFallback = "Its battery is nearly empty.";
        public const string DarkKey = "examine.ai_core.dark";
        public const string DarkFallback = "Its battery is empty. Nobody is in there now.";

        /// <summary>The speed and pitch of its voice as the battery runs out.</summary>
        private const float SlowestVoice = 0.6f;
        private const float LowCharge = 0.3f;
        private const float DimmestScreen = 0.25f;
        private const float MouthHeight = 1.25f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [SerializeField] private BasicPowerConsumer _powerConsumer;
        [SerializeField] private Renderer _renderer;
        [SerializeField] private int _screenSlot;
        [SerializeField] private Material[] _faces;
        [SerializeField] private Material _darkScreen;
        [SerializeField] private Light _glow;

        private readonly SyncVar<byte> _percent = new(100);
        private readonly SyncVar<AiCoreFace> _face = new(AiCoreFace.None);

        private PlacedTileObject _placed;
        private IBreakable _casing;
        private MaterialPropertyBlock _block;
        private Material _shown;
        private float _charge = 1f;
        private float _brightness = -1f;
        private float _glowIntensity;
        private bool _isSpeaking;

        public GameObject GameObject => gameObject;

        /// <summary>Server: the AI that lives in it this round; null when none does, and on clients.</summary>
        public IAiCoreResident Resident { get; set; }

        /// <summary>An AI lives in it and can be reached, as every client knows.</summary>
        public bool IsInhabited => IsRunning && Face != AiCoreFace.None;

        public Vector3 Mouth => transform.position + (Vector3.up * MouthHeight);

        public PlacedTileObject Placed => _placed != null ? _placed : _placed = GetComponent<PlacedTileObject>();

        public bool HasPower => PowerGate.IsPowered(_powerConsumer, NullConsumerPolicy.Deny);

        public bool IsBroken => _casing != null && _casing.IsBroken;

        /// <summary>0 to 1.</summary>
        public float Charge => _percent.Value / 100f;

        /// <summary>The AI in it can think, hear and act.</summary>
        public bool IsRunning => !IsBroken && (HasPower || _percent.Value > 0);

        public AiCoreFace Face => _face.Value;

        /// <summary>How fast and high its voice is, 1 for its own; it drops as the battery does.</summary>
        public float VoiceTempo => HasPower ? 1f : Mathf.Lerp(SlowestVoice, 1f, Charge);

        private void Awake()
        {
            TryGetComponent(out _casing);
            _glowIntensity = _glow.intensity;
        }

        private void OnEnable()
        {
            SceneRegistry<AiCore>.Register(this);
            SceneRegistry<IDeviceMouth>.Register(this);
        }

        private void OnDisable()
        {
            SceneRegistry<AiCore>.Unregister(this);
            SceneRegistry<IDeviceMouth>.Unregister(this);
        }

        private void Update()
        {
            if (IsServerInitialized) ServerSetCharge(ChargeAfter(_charge, HasPower, Time.deltaTime));
            if (IsClientInitialized) Show();
        }

        /// <summary>The battery's charge, 0 to 1, some seconds on.</summary>
        public static float ChargeAfter(float charge, bool hasPower, float seconds) =>
            Mathf.Clamp01(charge + (hasPower ? seconds / RechargeSeconds : -seconds / BatterySeconds));

        /// <summary>Server: how full its battery is, 0 to 1.</summary>
        public void ServerSetCharge(float charge)
        {
            if (this.RefuseOnClient()) return;
            _charge = Mathf.Clamp01(charge);
            // Up, so that it reads empty only when it is.
            byte percent = (byte)Mathf.CeilToInt(_charge * 100f);
            if (percent != _percent.Value) _percent.Value = percent;
        }

        /// <summary>Server: the face its screens show while it runs; <see cref="AiCoreFace.None"/> when no AI lives in it.</summary>
        public void ServerSetFace(AiCoreFace face)
        {
            if (this.RefuseOnClient()) return;
            _face.Value = face;
        }

        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => new IInteraction[] { new AiCoreResetInteraction(this) };

        public void BeginSpeaking(Vector3? toward) => _isSpeaking = true;

        public void EndSpeaking() => _isSpeaking = false;

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (HasPower || IsBroken || Face == AiCoreFace.None) return;
            sections.Add(new ExamineSection(!IsRunning ? ExamineText.Get(DarkKey, DarkFallback)
                : Charge < LowCharge ? ExamineText.Get(BatteryLowKey, BatteryLowFallback)
                : ExamineText.Get(OnBatteryKey, OnBatteryFallback)));
        }

        private void Show()
        {
            bool isLit = IsRunning && (int)Face < _faces.Length;
            Material screen = isLit ? _faces[(int)Face] : _darkScreen;
            if (screen != _shown)
            {
                _shown = screen;
                Material[] materials = _renderer.sharedMaterials;
                materials[_screenSlot] = screen;
                _renderer.sharedMaterials = materials;
                _brightness = -1f;
            }

            float brightness = !isLit ? 0f : HasPower ? 1f : Mathf.Lerp(DimmestScreen, 1f, Charge);
            // Its light moves with its voice.
            if (_isSpeaking) brightness *= Mathf.Lerp(0.75f, 1.25f, Mathf.PerlinNoise(Time.time * 9f, 0.5f));
            if (Mathf.Approximately(brightness, _brightness)) return;
            _brightness = brightness;
            _glow.enabled = isLit;
            _glow.intensity = _glowIntensity * brightness;
            _block ??= new MaterialPropertyBlock();
            _block.SetColor(BaseColorId, screen.GetColor(BaseColorId) * (isLit ? brightness : 1f));
            _renderer.SetPropertyBlock(_block, _screenSlot);
        }
    }
}
