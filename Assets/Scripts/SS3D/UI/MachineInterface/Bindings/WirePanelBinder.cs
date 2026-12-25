using System;
using System.Text;
using SS3D.UI.MachineInterface.Components;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Bindings
{
    /// <summary>
    /// The wire panel (UI bible card "wire-panel"): the machine's name and state, the wire bay, its status lamps, what's
    /// in your hand and whether you're insulated, and a message line. The bay sends cut / mend / pulse / pluck; the server
    /// answers with the next snapshot. Lamps rebuild only when their signature changes (snapshots arrive at 5 Hz).
    /// </summary>
    public sealed class WirePanelBinder : IMachineInterfaceBinder
    {
        public event Action CloseRequested;
        public event Action<byte, bool> BoolControlChanged;
        public event Action<byte, float> NumericControlChanged;
        public event Action<byte, int> ActionControlChanged;

        private const float FlashSeconds = 0.36f;
        private const float FlashPeak = 0.55f;

        private readonly VisualElement _root;
        private readonly Label _name;
        private readonly Label _sub;
        private readonly VisualElement _known;
        private readonly Label _knownText;
        private readonly WireBay _bay;
        private readonly VisualElement _lamps;
        private readonly VisualElement _toolHand;
        private readonly VisualElement _toolCutters;
        private readonly VisualElement _toolMultitool;
        private readonly Label _toolOther;
        private readonly VisualElement _gloves;
        private readonly Label _say;
        private readonly VisualElement _flash;
        private readonly Button _close;
        private IVisualElementScheduledItem _flashTicker;
        private float _flashStart = -1f;
        private string _lampSignature = string.Empty;
        private int _seenSay = -1;
        private int _seenZap = -1;
        private bool _bound;

        public WirePanelBinder(VisualElement root)
        {
            _root = root.Q<VisualElement>("wire-panel") ?? root;
            _name = _root.Q<Label>("name");
            _sub = _root.Q<Label>("sub");
            _known = _root.Q<VisualElement>("known");
            _knownText = _root.Q<Label>("known-text");
            _bay = _root.Q<WireBay>("bay");
            _lamps = _root.Q<VisualElement>("lamps");
            _toolHand = _root.Q<VisualElement>("tool-hand");
            _toolCutters = _root.Q<VisualElement>("tool-cutters");
            _toolMultitool = _root.Q<VisualElement>("tool-multitool");
            _toolOther = _root.Q<Label>("tool-other");
            _gloves = _root.Q<VisualElement>("gloves");
            _say = _root.Q<Label>("say");
            _flash = _root.Q<VisualElement>("flash");
            _close = _root.Q<Button>("close");

            if (_close != null)
            {
                _close.clicked += HandleClose;
            }

            if (_bay != null)
            {
                _bay.ActionRequested += HandleBayAction;
                _bay.Note += ShowNote;
            }
        }

        public void Bind(IMachineInterfaceViewModel viewModel)
        {
            if (viewModel is not WirePanelViewModel model)
            {
                return;
            }

            bool first = !_bound;
            _bound = true;
            SetText(_name, model.Title);
            SetText(_sub, string.IsNullOrEmpty(model.StateLine) ? model.Subtitle : $"{model.Subtitle} · {model.StateLine}");

            if (_known != null)
            {
                _known.style.display = string.IsNullOrEmpty(model.KnownReason) ? DisplayStyle.None : DisplayStyle.Flex;
                SetText(_knownText, model.KnownReason);
            }

            _root.EnableInClassList("is-live", model.Live);
            _root.EnableInClassList("wire-panel--vending", model.Kind == 1);
            _root.EnableInClassList("wire-panel--apc", model.Kind == 2);
            _bay?.SetWires(model.Wires, model.HeldTool);
            BindLamps(model);
            BindTools(model);

            // The first snapshot sets the baseline: an old message or shock isn't replayed when the panel opens again.
            if (first)
            {
                _seenSay = model.SaySequence;
                _seenZap = model.ZapSequence;
                SetText(_say, "Pick a wire. Wirecutters snip, a multitool pulses, and a loose end drags back onto its node.");
                return;
            }

            if (model.SaySequence != _seenSay)
            {
                _seenSay = model.SaySequence;
                ShowNote(model.SayText);
            }

            if (model.ZapSequence != _seenZap)
            {
                _seenZap = model.ZapSequence;
                _bay?.PlayZap(model.ZapWire, model.ZapAt);
                if (model.ZapHurt)
                {
                    Flash();
                }
            }
        }

        public void Disconnect()
        {
            if (_close != null)
            {
                _close.clicked -= HandleClose;
            }

            if (_bay != null)
            {
                _bay.ActionRequested -= HandleBayAction;
                _bay.Note -= ShowNote;
            }

            _flashTicker?.Pause();
        }

        private void BindLamps(WirePanelViewModel model)
        {
            if (_lamps == null)
            {
                return;
            }

            StringBuilder signature = new();
            foreach (WirePanelLampViewData lamp in model.Lamps)
            {
                signature.Append(lamp.Label).Append('=').Append(lamp.Tone).Append(';');
            }

            string next = signature.ToString();
            if (next == _lampSignature)
            {
                return;
            }

            bool firstBuild = _lampSignature.Length == 0;
            string[] previous = _lampSignature.Split(';');
            _lampSignature = next;
            _lamps.Clear();
            for (int i = 0; i < model.Lamps.Count; i++)
            {
                WirePanelLampViewData lamp = model.Lamps[i];
                VisualElement row = new();
                row.AddToClassList("wire-panel__light");
                row.AddToClassList(ToneClass(lamp.Tone));
                VisualElement bulb = new();
                bulb.AddToClassList("wire-panel__lamp");
                VisualElement core = new();
                core.AddToClassList("wire-panel__lamp-core");
                bulb.Add(core);
                Label label = new(lamp.Label);
                label.AddToClassList("wire-panel__lamp-label");
                label.AddToClassList("font-body");
                row.Add(bulb);
                row.Add(label);
                _lamps.Add(row);

                // A lamp that just changed flickers once (the bible's n-flick).
                if (!firstBuild && (i >= previous.Length || previous[i] != $"{lamp.Label}={lamp.Tone}"))
                {
                    Flicker(bulb);
                }
            }
        }

        private void BindTools(WirePanelViewModel model)
        {
            // Only what's actually in hand shows: the hand when it's empty, the tool when there is one.
            ShowOnly(_toolHand, model.HeldTool == WirePanelTool.Hand);
            ShowOnly(_toolCutters, model.HeldTool == WirePanelTool.Wirecutters);
            ShowOnly(_toolMultitool, model.HeldTool == WirePanelTool.Multitool);
            ShowOnly(_toolOther, model.HeldTool == WirePanelTool.Other);

            _gloves?.EnableInClassList("is-on", model.Insulated);
        }

        private static void ShowOnly(VisualElement element, bool shown)
        {
            if (element == null)
            {
                return;
            }

            element.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            element.EnableInClassList("is-on", shown);
        }

        private static string ToneClass(byte tone) => tone switch
        {
            1 => "wire-panel__light--ok",
            2 => "wire-panel__light--warn",
            3 => "wire-panel__light--danger",
            _ => "wire-panel__light--off",
        };

        private static void Flicker(VisualElement bulb)
        {
            int steps = 0;
            bulb.schedule.Execute(() =>
            {
                steps++;
                bulb.style.opacity = steps % 2 == 1 ? 0.25f : 1f;
            }).Every(80).Until(() => steps >= 4);
        }

        private void ShowNote(string text)
        {
            if (!string.IsNullOrEmpty(text))
            {
                SetText(_say, text);
            }
        }

        /// <summary>A shock that got through: the whole panel flashes red and fades (the port of the bible's n-zap-flash).</summary>
        private void Flash()
        {
            if (_flash == null)
            {
                return;
            }

            _flashStart = Time.realtimeSinceStartup;
            _flash.style.opacity = FlashPeak;
            _flashTicker ??= _flash.schedule.Execute(() =>
            {
                float t = (Time.realtimeSinceStartup - _flashStart) / FlashSeconds;
                _flash.style.opacity = t < 0.15f ? FlashPeak : Mathf.Max(0f, FlashPeak * (1f - ((t - 0.15f) / 0.85f)));
                if (t >= 1f)
                {
                    _flashTicker.Pause();
                }
            }).Every(16);
            _flashTicker.Resume();
        }

        private void HandleBayAction(byte controlId, int value)
        {
            ActionControlChanged?.Invoke(controlId, value);
        }

        private void HandleClose()
        {
            CloseRequested?.Invoke();
        }

        private static void SetText(Label label, string text)
        {
            if (label != null)
            {
                label.text = text ?? string.Empty;
            }
        }
    }
}
