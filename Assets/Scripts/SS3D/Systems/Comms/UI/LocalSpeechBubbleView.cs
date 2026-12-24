#pragma warning disable SS3D0014 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt N1)
using System.Collections.Generic;
using SS3D.Systems.IdAccess;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Comms.UI
{
    /// <summary>
    /// UI Toolkit view for floating local-speech subtitle chips, the crowd-cap overflow chip and the T-compose draft.
    /// Ported from the UI bible's speech card (gameplay/skin.css, "Speech chips"): change the card first, then
    /// LocalSpeechBubble.uss. A finished chip is <see cref="LocalSpeechBubbleChip"/>; this view owns the pool, the
    /// overflow chip and the draft.
    /// </summary>
    public sealed class LocalSpeechBubbleView
    {
        // The draft's text sizes: Chakra Petch at 0.85 of the sizes it had in the old face (21 / 16 / 23 px). Keep in step
        // with LocalSpeechBubble.uss (the chips' lines). An out-of-character box types at 17 px (the bible's n-oocdraft__text).
        private const float DraftSpeakSize = 17.85f;
        private const float DraftWhisperSize = 13.6f;
        private const float DraftShoutSize = 19.55f;
        private const float DraftOocSize = 17f;

        // Horizontal padding plus the left edge: 9 + 9 + 3 px; the out-of-character box 13 + 13 + 2 + 2 px (USS).
        private const float DraftPadX = 21f;
        private const float OocDraftPadX = 30f;
        private const float OocDraftMaxWidth = 520f;

        // The out-of-character box reads left to right: [icon][tag] [text]. Sizes as in USS (icon 15 px, 4 px gap, 10 px gap).
        private const float OocIconWidth = 15f;
        private const float OocIconGap = 4f;
        private const float OocTagGap = 10f;

        private const string OocDraftClass = "comms-draft--ooc";
        private const string DraftIconClassPrefix = "comms-draft__tag-icon--";

        /// <summary>How long a freshly opened draft takes to lay out, with a few frames to spare.</summary>
        private const long DraftLayoutMilliseconds = 80;

        private static readonly OocChannel[] OocChannels =
        {
            OocChannel.Ooc,
            OocChannel.Looc,
            OocChannel.Admin,
            OocChannel.Dead,
            OocChannel.Help,
        };

        private static readonly string[] OocChannelClasses = BuildOocChannelClasses();

        private static readonly string[] DraftModeClasses =
        {
            "comms-draft--speak",
            "comms-draft--whisper",
            "comms-draft--shout",
        };

        private readonly StyleSheet _bubbleStyleSheet;
        private readonly List<LocalSpeechBubbleChip> _chipPool = new();

        private VisualElement _overlayRoot;
        private VisualElement _overflowChip;
        private Label _overflowLabel;

        private readonly VoiceTypingChip _voiceChip = new();
        private VisualElement _draftChip;
        private VisualElement _draftHint;
        private VisualElement _draftIcon;
        private Label _draftName;
        private Label _draftMeasure;
        private TextField _draftField;
        private SpeechMode _draftMode = SpeechMode.Speak;
        private string _draftIconKind;
        private bool _draftShown;
        private bool _draftOoc;
        private bool _retainDraftFocus;
        private float _draftAnchorLeft;
        private float _draftAnchorBottom;
        private float _draftChipWidth;

        public LocalSpeechBubbleView(StyleSheet bubbleStyleSheet)
        {
            _bubbleStyleSheet = bubbleStyleSheet;
        }

        public TextField DraftField => _draftField;
        public bool IsDraftVisible => _draftChip != null && _draftChip.resolvedStyle.display != DisplayStyle.None;

        public void Attach(VisualElement overlayRoot)
        {
            _overlayRoot = overlayRoot;
            _overlayRoot.style.flexGrow = 1;
            _overlayRoot.pickingMode = PickingMode.Ignore;

            if (_bubbleStyleSheet != null)
            {
                _overlayRoot.styleSheets.Add(_bubbleStyleSheet);
            }

            BuildDraftChip();

            _overflowChip = new VisualElement();
            _overflowChip.AddToClassList("comms-overflow-chip");
            _overflowChip.pickingMode = PickingMode.Ignore;
            _overflowChip.style.display = DisplayStyle.None;

            _overflowLabel = new Label { enableRichText = false };
            _overflowLabel.AddToClassList("font-body");
            _overflowLabel.AddToClassList("comms-overflow-chip__label");
            _overflowChip.Add(_overflowLabel);

            _overlayRoot.Add(_overflowChip);
        }

        public void Detach()
        {
            foreach (LocalSpeechBubbleChip chip in _chipPool)
            {
                chip.Root.RemoveFromHierarchy();
            }

            _chipPool.Clear();

            _draftChip?.RemoveFromHierarchy();
            if (_draftField != null)
            {
                _draftField.UnregisterValueChangedCallback(OnDraftValueChanged);
            }

            _draftChip = null;
            _draftHint = null;
            _draftIcon = null;
            _draftName = null;
            _draftMeasure = null;
            _draftField = null;
            _draftIconKind = null;
            _draftShown = false;
            _draftOoc = false;
            _retainDraftFocus = false;

            _overflowChip?.RemoveFromHierarchy();
            _overflowChip = null;
            _overflowLabel = null;
            _overlayRoot = null;
        }

        /// <summary>
        /// Positions and fills a pooled subtitle. Screen coords are bottom-left origin.
        /// <paramref name="stackAge"/> is 0 for the newest line, 1+ for older stacked lines.
        /// <paramref name="speakerDepartment"/> colours the name and the edge under the chip (none keeps the grey);
        /// <paramref name="actorName"/> is the name an action line opens with, which takes the same colour.
        /// <paramref name="gesture"/> is an action line that is body language (the point): it wears the speech chip's look
        /// rather than the quiet italic action look, and leads with <paramref name="gestureIcon"/> when there is one. It is
        /// drawn 30% smaller (<c>comms-subtitle--gesture</c>: a scale about the bottom centre, so the layout maths hold).
        /// <paramref name="popped"/> is how far a line that took the place of the typing dots has popped in, 0 to 1.
        /// </summary>
        public void ShowBubble(
            int poolIndex,
            float left,
            float bottom,
            string speakerName,
            string displayText,
            SpeechMode mode,
            AudibilityTier tier,
            float opacity,
            int stackAge,
            Department speakerDepartment = Department.None,
            string actorName = null,
            bool gesture = false,
            VectorImage gestureIcon = null,
            float popped = 1f)
        {
            GetOrCreateChip(poolIndex).Show(
                left, bottom, speakerName, displayText, mode, tier, opacity, stackAge, speakerDepartment, actorName, gesture, gestureIcon, popped);
        }

        public void HideBubblesFrom(int fromIndex)
        {
            for (int i = fromIndex; i < _chipPool.Count; i++)
            {
                _chipPool[i].Hide();
            }
        }

        /// <summary>The voice typing chip over the local player's head, tagged with where the line goes; a null level hides it.</summary>
        public void ShowVoice(Vector2? head, float? level, OocChannel? ooc, CommsChannel radio)
        {
            _voiceChip.SetChannel(ooc.HasValue ? OocChatFormat.Tag(ooc.Value) : radio != null ? radio.ResolveRadioHeader() : "Local",
                ooc.HasValue ? DraftOocColour(ooc.Value) : radio != null ? radio.Color : null);
            _voiceChip.Show(_overlayRoot, head, level);
        }

        public void ShowOverflowChip(int hiddenCount)
        {
            if (_overflowChip == null)
            {
                return;
            }

            _overflowChip.style.display = DisplayStyle.Flex;
            _overflowLabel.text = $"+{hiddenCount} more talking nearby";
        }

        public void HideOverflowChip()
        {
            if (_overflowChip != null)
            {
                _overflowChip.style.display = DisplayStyle.None;
            }
        }

        /// <summary>
        /// Positions the live draft chip at the same screen anchor a finished line would use.
        /// Always shows channel chrome: Local, radio header, ALL-STATION for announcements, or an
        /// out-of-character tag (OOC, LOOC, DEAD, ADMIN) with the whole box in that channel's colour, dimmed while
        /// <paramref name="oocMuted"/>. A radio's name and edge take <paramref name="radioColour"/>, the feed's colour for it.
        /// </summary>
        public void ShowDraft(
            float left,
            float bottom,
            string speakerName,
            SpeechMode mode,
            string channelHeader = null,
            bool isAnnouncement = false,
            OocChannel? ooc = null,
            string oocHeader = null,
            bool oocMuted = false,
            Color? radioColour = null)
        {
            if (_draftChip == null)
            {
                return;
            }

            _ = speakerName;

            bool justOpened = !_draftShown;
            _draftShown = true;
            _draftChip.style.display = DisplayStyle.Flex;
            _draftAnchorLeft = left;
            _draftAnchorBottom = bottom;

            if (ooc.HasValue)
            {
                isAnnouncement = false;
                channelHeader = (oocHeader ?? OocChatFormat.Tag(ooc.Value)).ToUpperInvariant();
            }

            bool isChannelled = isAnnouncement || !string.IsNullOrEmpty(channelHeader);
            string nameText = isAnnouncement
                ? (string.IsNullOrEmpty(channelHeader) ? "ALL-STATION" : channelHeader.ToUpperInvariant())
                : isChannelled
                    ? channelHeader
                    : "Local";

            SpeechMode effectiveMode = isAnnouncement
                ? SpeechMode.Announcement
                : isChannelled
                    ? SpeechMode.Speak
                    : mode;

            // Before the type styles: an out-of-character box types at its own size.
            bool oocChanged = ooc.HasValue != _draftOoc;
            _draftOoc = ooc.HasValue;
            _draftChip.EnableInClassList(OocDraftClass, _draftOoc);

            if (justOpened || oocChanged || _draftMode != effectiveMode)
            {
                ApplyDraftModeClass(effectiveMode);
            }

            ApplyDraftChannelChrome(nameText, isRadio: isChannelled && !isAnnouncement && !ooc.HasValue, isAnnouncement, radioColour);
            ApplyDraftOocChrome(ooc, oocHeader, oocMuted, radioColour);
            FitDraftChipWidth();
        }

        /// <summary>The key hints under the compose box, shown unless the player turned them off (Settings, Display).</summary>
        public void SetHintShown(bool shown)
        {
            if (_draftHint != null) _draftHint.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
        }

        public void HideDraft()
        {
            if (_draftChip == null)
            {
                return;
            }

            _retainDraftFocus = false;
            _draftShown = false;
            _draftChip.style.display = DisplayStyle.None;
            if (_draftField != null)
            {
                _draftField.value = string.Empty;
                _draftField.Blur();
            }
        }

        /// <summary>
        /// While true, world clicks that blur the field immediately restore focus so TextEntry
        /// cannot leave the player unable to type or move.
        /// </summary>
        public void SetRetainDraftFocus(bool retain)
        {
            _retainDraftFocus = retain;
        }

        public void FocusDraft()
        {
            if (_draftField == null)
            {
                return;
            }

            // Delay past the T press that opened compose so it isn't typed into the field.
            _draftField.schedule.Execute(() =>
            {
                if (_draftField == null || !_draftShown)
                {
                    return;
                }

                _draftField.Focus();
                int len = _draftField.value?.Length ?? 0;
                _draftField.SelectRange(len, len);
                FitDraftChipWidth();
            }).ExecuteLater(1);
        }

        /// <summary>
        /// Puts ready-made text in a draft that has only just opened. It waits for the box to lay out: a caret put at the
        /// end of a long line while the box is still one narrow line scrolls the text out of view, and the wrap that
        /// follows doesn't scroll it back.
        /// </summary>
        public void FillDraft(string text)
        {
            _draftField?.schedule.Execute(() =>
            {
                if (_draftField == null || !_draftShown)
                {
                    return;
                }

                _draftField.value = text;
                _draftField.SelectRange(text.Length, text.Length);
            }).ExecuteLater(DraftLayoutMilliseconds);
        }

        private static string[] BuildOocChannelClasses()
        {
            string[] classes = new string[OocChannels.Length];
            for (int i = 0; i < OocChannels.Length; i++)
            {
                classes[i] = "comms-draft--ooc-" + OocChatFormat.ClassSuffix(OocChannels[i]);
            }

            return classes;
        }

        /// <summary>
        /// Out of character, the whole box takes the channel's colour (comms.md §7): typing in the wrong world is the
        /// mistake worth designing against. The colours are the OOC column's and the lobby Chat tab's. The tag leads the
        /// text on one row (the bible's n-oocdraft), with the channel's icon.
        /// </summary>
        private void ApplyDraftOocChrome(OocChannel? ooc, string oocHeader, bool muted, Color? radioColour)
        {
            for (int i = 0; i < OocChannels.Length; i++)
            {
                _draftChip.EnableInClassList(OocChannelClasses[i], ooc == OocChannels[i]);
            }

            _draftChip.EnableInClassList("comms-draft--channelled", ooc.HasValue || _draftChip.ClassListContains("comms-draft--channelled"));
            _draftIcon.style.display = ooc.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
            if (!ooc.HasValue)
            {
                _draftChip.style.borderLeftColor = radioColour.HasValue ? new StyleColor(radioColour.Value) : new StyleColor(StyleKeyword.Null);
                _draftChip.style.borderRightColor = StyleKeyword.Null;
                _draftChip.style.borderTopColor = StyleKeyword.Null;
                _draftChip.style.borderBottomColor = StyleKeyword.Null;
                return;
            }

            Color colour = muted ? OocMutedColour : DraftOocColour(ooc.Value);
            SetDraftIcon(muted ? "muted" : ooc.Value == OocChannel.Help && oocHeader != null ? "pm" : OocChatFormat.ClassSuffix(ooc.Value));
            _draftIcon.style.unityBackgroundImageTintColor = colour;

            // Forced in code like the channel header (USS loses to the field's defaults here).
            _draftName.style.color = colour;
            _draftName.style.fontSize = 12f;
            _draftName.style.minHeight = 0;
            _draftName.style.marginBottom = 0;
            _draftName.style.unityTextAlign = TextAnchor.MiddleLeft;
            _draftChip.style.borderLeftColor = colour;
            _draftChip.style.borderRightColor = colour;
            _draftChip.style.borderTopColor = colour;
            _draftChip.style.borderBottomColor = colour;
        }

        private void SetDraftIcon(string kind)
        {
            if (kind == _draftIconKind)
            {
                return;
            }

            if (_draftIconKind != null)
            {
                _draftIcon.RemoveFromClassList(DraftIconClassPrefix + _draftIconKind);
            }

            _draftIcon.AddToClassList(DraftIconClassPrefix + kind);
            _draftIconKind = kind;
        }

        private static Color OocMutedColour => new(1f, 1f, 1f, 0.55f);

        private static Color DraftOocColour(OocChannel channel) => channel switch
        {
            OocChannel.Looc => new Color(86f / 255f, 178f / 255f, 1f),
            OocChannel.Admin or OocChannel.Help => new Color(1f, 188f / 255f, 64f / 255f),
            OocChannel.Dead => new Color(142f / 255f, 160f / 255f, 1f),
            _ => new Color(242f / 255f, 242f / 255f, 240f / 255f),
        };

        /// <summary>
        /// Force channel header styles in code — USS alone is easy to lose under
        /// TextField defaults, and the field's negative margin used to cover the name.
        /// </summary>
        private void ApplyDraftChannelChrome(string header, bool isRadio, bool isAnnouncement, Color? radioColour)
        {
            if (_draftName == null)
            {
                return;
            }

            _draftName.text = header;
            _draftName.style.display = DisplayStyle.Flex;
            _draftName.style.visibility = Visibility.Visible;
            _draftName.style.opacity = 1f;
            _draftName.style.flexGrow = 0;
            _draftName.style.flexShrink = 0;
            _draftName.style.minHeight = 14f;
            _draftName.style.marginTop = 0;
            _draftName.style.marginBottom = 2f;
            _draftName.style.paddingTop = 0;
            _draftName.style.paddingBottom = 0;
            _draftName.style.fontSize = isRadio || isAnnouncement ? 11f : 12f;
            _draftName.style.letterSpacing = isAnnouncement ? 2f : 1f;
            _draftName.style.unityTextAlign = TextAnchor.MiddleCenter;

            // The tokens: --ui-warn for an announcement, --ui-text-dim for local; a radio has its channel's colour (else --ui-info).
            _draftName.style.color = isAnnouncement
                ? new Color(1f, 188f / 255f, 64f / 255f, 1f)
                : isRadio
                    ? radioColour ?? new Color(86f / 255f, 178f / 255f, 1f, 1f)
                    : new Color(1f, 1f, 1f, 0.55f);

            _draftName.EnableInClassList("comms-draft__name--radio", isRadio);
            _draftName.EnableInClassList("comms-draft__name--announce", isAnnouncement);

            _draftChip.EnableInClassList("comms-draft--radio", isRadio);
            _draftChip.EnableInClassList("comms-draft--announce", isAnnouncement);
            _draftChip.EnableInClassList("comms-draft--channelled", isRadio || isAnnouncement);

            if (_draftField != null)
            {
                _draftField.style.marginTop = 0;
            }
        }

        /// <summary>
        /// Head-anchored position without USS translate:-50%. UITK keeps a stale translate
        /// transform while draft width changes every keystroke (worldBound left sticks; center drifts).
        /// </summary>
        private void ApplyDraftScreenPosition()
        {
            if (_draftChip == null)
            {
                return;
            }

            _draftChip.style.translate = new Translate(0, 0);
            float width = _draftChipWidth > 0f ? _draftChipWidth : _draftChip.resolvedStyle.width;
            if (float.IsNaN(width) || width < 0f)
            {
                width = 0f;
            }

            _draftChip.style.left = _draftAnchorLeft - (width * 0.5f);
            _draftChip.style.bottom = _draftAnchorBottom;
        }

        private void BuildDraftChip()
        {
            _draftChip = new VisualElement();
            _draftChip.AddToClassList("comms-draft");
            _draftChip.AddToClassList("comms-draft--speak");
            _draftChip.pickingMode = PickingMode.Position;
            _draftChip.style.position = Position.Absolute;
            _draftChip.style.display = DisplayStyle.None;
            _draftChip.style.flexGrow = 0;
            _draftChip.style.flexShrink = 0;
            _draftChip.style.translate = new Translate(0, 0);

            // The tag: the channel's name, and out of character its icon before it.
            VisualElement tag = new() { pickingMode = PickingMode.Ignore };
            tag.AddToClassList("comms-draft__tag");
            _draftIcon = new VisualElement { pickingMode = PickingMode.Ignore };
            _draftIcon.AddToClassList("comms-draft__tag-icon");
            _draftIcon.style.display = DisplayStyle.None;
            tag.Add(_draftIcon);

            _draftName = new Label("Local") { enableRichText = false, pickingMode = PickingMode.Ignore };
            _draftName.AddToClassList("comms-draft__name");
            tag.Add(_draftName);
            _draftChip.Add(tag);

            // Off-screen measure proxy — TextField.MeasureTextSize returns the *current* laid-out
            // width once style.width is set, so hug-sizing never updates until a mode/wrap change.
            _draftMeasure = new Label { enableRichText = false, pickingMode = PickingMode.Ignore };
            _draftMeasure.AddToClassList("comms-draft__measure");
            _draftChip.Add(_draftMeasure);

            // Visible TextField — real UITK caret, same wrap budget as finished chips.
            // multiline allows soft wrap; Enter is intercepted (never inserts a newline).
            _draftField = new TextField { multiline = true, maxLength = 256, value = string.Empty };
            _draftField.AddToClassList("comms-draft__field");
            // Exclude from UITK Tab focus ring so Tab can cycle comms channels instead.
            _draftField.tabIndex = -1;
            _draftField.focusable = true;
            VisualElement textInput = _draftField.Q(TextField.textInputUssName);
            if (textInput != null)
            {
                textInput.tabIndex = -1;
            }

            _draftField.RegisterValueChangedCallback(OnDraftValueChanged);
            _draftField.RegisterCallback<FocusOutEvent>(HandleDraftFocusOut);
            _draftChip.Add(_draftField);
            _draftHint = LocalSpeechBubbleComposeHint.Build();
            _draftChip.Add(_draftHint);

            _overlayRoot.Add(_draftChip);
        }

        private void HandleDraftFocusOut(FocusOutEvent _)
        {
            if (!_retainDraftFocus || !_draftShown || _draftField == null)
            {
                return;
            }

            // Defer past the click that stole focus; otherwise Focus() is a no-op.
            _draftField.schedule.Execute(() =>
            {
                if (!_retainDraftFocus || !_draftShown || _draftField == null)
                {
                    return;
                }

                _draftField.Focus();
                int len = _draftField.value?.Length ?? 0;
                _draftField.SelectRange(len, len);
            }).ExecuteLater(0);
        }

        private void ApplyDraftModeClass(SpeechMode mode)
        {
            _draftMode = mode;
            for (int i = 0; i < DraftModeClasses.Length; i++)
            {
                _draftChip.EnableInClassList(DraftModeClasses[i], false);
            }

            string modeClass = mode switch
            {
                SpeechMode.Whisper => "comms-draft--whisper",
                SpeechMode.Shout => "comms-draft--shout",
                _ => "comms-draft--speak",
            };

            _draftChip.EnableInClassList(modeClass, true);
            ApplyDraftTypeStyles(mode);

            _draftChip.MarkDirtyRepaint();
            FitDraftChipWidth();
        }

        private static float DraftSizeFor(SpeechMode mode, bool ooc) => ooc
            ? DraftOocSize
            : mode switch
            {
                SpeechMode.Whisper => DraftWhisperSize,
                SpeechMode.Shout => DraftShoutSize,
                _ => DraftSpeakSize,
            };

        /// <summary>
        /// TextField ignores many nested USS text rules (same as unityTextAlign). Force size/color
        /// in code so the theme's own field text cannot win.
        /// </summary>
        private void ApplyDraftTypeStyles(SpeechMode mode)
        {
            if (_draftField == null)
            {
                return;
            }

            float fontSize = DraftSizeFor(mode, _draftOoc);
            FontStyle fontStyle = mode switch
            {
                // A shout's weight is the SemiBold face the USS picks (comms-draft--shout), not a synthetic bold.
                SpeechMode.Whisper => FontStyle.Italic,
                _ => FontStyle.Normal,
            };
            Color textColor = mode switch
            {
                SpeechMode.Whisper => new Color(235f / 255f, 235f / 255f, 235f / 255f, 1f),
                SpeechMode.Shout => Color.white,
                _ => new Color(242f / 255f, 242f / 255f, 240f / 255f, 1f),
            };
            float letterSpacing = mode is SpeechMode.Whisper or SpeechMode.Shout ? 1f : 0f;
            TextAnchor align = _draftOoc ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;

            ApplyTypeToElement(_draftField, fontSize, fontStyle, textColor, letterSpacing);
            if (_draftMeasure != null)
            {
                ApplyTypeToElement(_draftMeasure, fontSize, fontStyle, textColor, letterSpacing);
            }

            VisualElement textInput = _draftField.Q(className: "unity-base-text-field__input");
            if (textInput != null)
            {
                ApplyTypeToElement(textInput, fontSize, fontStyle, textColor, letterSpacing);
                textInput.style.unityTextAlign = align;
            }

            // Multiline TextField hosts text in nested TextElement / Label children.
            _draftField.Query(className: "unity-base-text-field__input").ForEach(input =>
            {
                input.Query<TextElement>().ForEach(te =>
                    ApplyTypeToElement(te, fontSize, fontStyle, textColor, letterSpacing));
                input.Query<Label>().ForEach(label =>
                    ApplyTypeToElement(label, fontSize, fontStyle, textColor, letterSpacing));
            });
        }

        private static void ApplyTypeToElement(
            VisualElement element, float fontSize, FontStyle fontStyle, Color color, float letterSpacing)
        {
            element.style.fontSize = fontSize;
            element.style.unityFontStyleAndWeight = fontStyle;
            element.style.color = color;
            element.style.letterSpacing = letterSpacing;
        }

        private void OnDraftValueChanged(ChangeEvent<string> evt)
        {
            FitDraftChipWidth();
            // Second pass after Yoga applies the new width (TextField measure is layout-sensitive).
            _draftField?.schedule.Execute(FitDraftChipWidth).ExecuteLater(0);
        }

        /// <summary>The tag's text width, or a guess while the font has not resolved.</summary>
        private float MeasureDraftName(string nameText)
        {
            float width = _draftName.MeasureTextSize(
                nameText, 4096f, VisualElement.MeasureMode.AtMost, 0f, VisualElement.MeasureMode.Undefined).x;
            return LocalSpeechBubbleChip.IsPlausibleTextWidth(nameText, width) ? width : nameText.Length * 8f;
        }

        /// <summary>
        /// Same hug/wrap rules as finished chips, applied to the draft TextField.
        /// Measures via an off-screen Label so prior style.width cannot poison the result. Out of character the tag
        /// sits left of the text on one row, so its width comes off the text's budget instead of stacking above it.
        /// </summary>
        private void FitDraftChipWidth()
        {
            if (_draftChip == null || _draftField == null || _draftMeasure == null)
            {
                return;
            }

            bool inlineTag = _draftOoc;
            float maxChip = inlineTag
                ? OocDraftMaxWidth
                : _draftMode switch
                {
                    SpeechMode.Whisper => 300f,
                    SpeechMode.Shout => 480f,
                    _ => 420f,
                };

            float padX = inlineTag ? OocDraftPadX : DraftPadX;
            float maxContent = Mathf.Max(8f, maxChip - padX);
            float letterSpacing = _draftMode is SpeechMode.Whisper or SpeechMode.Shout ? 1f : 0f;
            string lineText = _draftField.value ?? string.Empty;
            // Prefer inline display (resolvedStyle can still be None the frame the chip opens).
            bool showName = _draftName != null
                && _draftName.style.display != DisplayStyle.None
                && !string.IsNullOrEmpty(_draftName.text);
            string nameText = showName ? _draftName.text : string.Empty;
            float nameMeasured = showName ? MeasureDraftName(nameText) : 0f;

            // Width the tag takes beside the text (out of character only): icon, gap, name, gap.
            float lead = inlineTag ? OocIconWidth + OocIconGap + nameMeasured + OocTagGap : 0f;
            float fieldBudget = Mathf.Max(8f, maxContent - lead);
            TextAnchor align = inlineTag ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;

            _draftName.style.maxWidth = maxContent;
            _draftChip.style.maxWidth = maxChip;

            if (string.IsNullOrEmpty(lineText))
            {
                _draftField.style.whiteSpace = WhiteSpace.NoWrap;
                _draftField.style.width = 12f;
                _draftField.style.maxWidth = fieldBudget;
                // Explicit width so ApplyDraftScreenPosition can center with left = headX - w/2
                // (USS translate:-50% keeps a stale render transform while width changes each keystroke).
                // Keep enough width for the channel header even with an empty caret.
                float minInner = inlineTag
                    ? lead + 12f
                    : showName ? Mathf.Max(nameMeasured, 56f) : 12f;
                _draftChip.style.width = Mathf.Min(Mathf.Ceil(minInner + padX), maxChip);
                _draftChipWidth = _draftChip.style.width.value.value;
                ApplyDraftScreenPosition();
                return;
            }

            _draftMeasure.text = lineText;
            // Unconstrained horizontal measure (AtMost large), independent of the field's current width.
            Vector2 naturalLine = _draftMeasure.MeasureTextSize(
                lineText, 4096f, VisualElement.MeasureMode.AtMost, 0f, VisualElement.MeasureMode.Undefined);

            float contentWidth;
            if (LocalSpeechBubbleChip.IsPlausibleTextWidth(lineText, naturalLine.x))
            {
                contentWidth = naturalLine.x + LocalSpeechBubbleChip.LetterSpacingExtra(lineText, letterSpacing);
            }
            else
            {
                float fontSize = _draftMeasure.resolvedStyle.fontSize;
                if (fontSize <= 0f)
                {
                    fontSize = DraftSizeFor(_draftMode, inlineTag);
                }

                contentWidth = lineText.Length * fontSize * 0.55f
                    + LocalSpeechBubbleChip.LetterSpacingExtra(lineText, letterSpacing);
            }

            // Do NOT widen the field to the name width — finished chips hug each line separately and
            // center via align-items. Widening + UpperLeft text made short drafts look left-aligned.
            // Force type + align in code: USS text rules do not stick on TextField.
            ApplyDraftTypeStyles(_draftMode);
            _draftField.style.unityTextAlign = align;
            VisualElement textInput = _draftField.Q(className: "unity-base-text-field__input");
            if (textInput != null)
            {
                textInput.style.unityTextAlign = align;
            }

            const float MeasureSlack = 10f;
            bool hug = contentWidth + MeasureSlack <= fieldBudget;
            float assignedFieldWidth;
            if (hug)
            {
                assignedFieldWidth = Mathf.Ceil(contentWidth + 4f);
                _draftField.style.whiteSpace = WhiteSpace.NoWrap;
                _draftField.style.width = assignedFieldWidth;
                _draftField.style.maxWidth = fieldBudget;
                float hugInner = inlineTag ? lead + assignedFieldWidth : Mathf.Max(nameMeasured, assignedFieldWidth);
                _draftChip.style.width = Mathf.Min(Mathf.Ceil(hugInner + padX), maxChip);
            }
            else
            {
                assignedFieldWidth = fieldBudget;
                _draftField.style.whiteSpace = WhiteSpace.Normal;
                _draftField.style.width = fieldBudget;
                _draftField.style.maxWidth = fieldBudget;
                _draftChip.style.width = maxChip;
            }

            _draftChipWidth = _draftChip.style.width.value.value;
            ApplyDraftScreenPosition();
        }

        private LocalSpeechBubbleChip GetOrCreateChip(int index)
        {
            while (_chipPool.Count <= index)
            {
                LocalSpeechBubbleChip chip = new();
                _overlayRoot.Add(chip.Root);
                _chipPool.Add(chip);
            }

            return _chipPool[index];
        }
    }
}
