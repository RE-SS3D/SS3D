using SS3D.Systems.ActionMessages;
using SS3D.Systems.IdAccess;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Comms.UI
{
    /// <summary>
    /// One pooled speech chip over a head. Two codes, kept apart (the UI bible's speech card): WHO is the speaker's
    /// department, which colours the name and the 2 px edge under the chip (a class from the speaker's job, grey when
    /// they show none); HOW is said is the icon and the outline (shout warn all round, whisper access blue, muffled
    /// faint, an action pink, radio info on the left, an announcement warn on top). An action line names its actor in
    /// the sentence: that name is a label of its own in the department's colour, never a rich-text tag, since the name
    /// is whatever the player chose. Rich text is off on every label here for the same reason, but for a gesture's line
    /// (the point): that one is drawn as speech, led by the gesture's own icon, and colours its actor and target with
    /// <see cref="ActionNameColours"/>, which takes the names' angle brackets out before it wraps them.
    /// </summary>
    internal sealed class LocalSpeechBubbleChip
    {
        // The chip's padding is 3 / 9 / 4 px (LocalSpeechBubble.uss); an edge is 2 px. Kept here for the width fit.
        private const float PaddingX = 18f;
        private const float Edge = 2f;

        // The icon's size plus the 4 px gap after it, and the gap after an action line's name (LocalSpeechBubble.uss).
        private const float IconWidth = 12f;
        private const float ShoutIconWidth = 15f;
        private const float IconGap = 4f;
        private const float WhoGap = 4f;

        /// <summary>A line that pops out of the typing dots starts at this size (the dots' own, LocalSpeechBubble.uss).</summary>
        private const float PopFromScale = 0.9f;

        private const string IconClassPrefix = "comms-subtitle__icon--";

        // A gesture's icon kind: its picture is the one the line brings (LocalSpeechConfig.PointIcon), not a class's.
        private const string GestureIconKind = "gesture";

        private static readonly string[] ModeClasses =
        {
            "comms-subtitle--speak",
            "comms-subtitle--whisper",
            "comms-subtitle--shout",
            "comms-subtitle--emote",
            "comms-subtitle--action",
            "comms-subtitle--radio",
            "comms-subtitle--announce",
        };

        private readonly VisualElement _head;
        private readonly VisualElement _row;
        private readonly VisualElement _icon;
        private readonly Label _name;
        private readonly Label _who;
        private readonly Label _line;

        private string _departmentClass;
        private string _iconKind;
        private VectorImage _iconImage;

        internal LocalSpeechBubbleChip()
        {
            Root = new VisualElement();
            Root.AddToClassList("comms-subtitle");
            Root.AddToClassList("comms-subtitle--speak");
            Root.pickingMode = PickingMode.Ignore;
            Root.style.position = Position.Absolute;
            Root.style.display = DisplayStyle.None;
            Root.style.flexGrow = 0;
            Root.style.flexShrink = 0;

            _head = new VisualElement { pickingMode = PickingMode.Ignore };
            _head.AddToClassList("comms-subtitle__head");
            _name = NewLabel("comms-subtitle__name");
            _head.Add(_name);
            Root.Add(_head);

            _row = new VisualElement { pickingMode = PickingMode.Ignore };
            _row.AddToClassList("comms-subtitle__row");
            _who = NewLabel("comms-subtitle__who");
            _line = NewLabel("comms-subtitle__line");
            _row.Add(_who);
            _row.Add(_line);
            Root.Add(_row);

            _icon = new VisualElement { pickingMode = PickingMode.Ignore };
            _icon.AddToClassList("comms-subtitle__icon");
            _icon.style.display = DisplayStyle.None;
        }

        internal VisualElement Root { get; }

        internal void Hide() => Root.style.display = DisplayStyle.None;

        /// <summary>
        /// Fills and places the chip. Screen coords are bottom-left origin; <paramref name="stackAge"/> is 0 for the newest line.
        /// A <paramref name="gesture"/> line wears the speech look and leads with <paramref name="gestureIcon"/> when there is one.
        /// <paramref name="popped"/> is how far the chip has popped in, 0 to 1.
        /// </summary>
        internal void Show(
            float left,
            float bottom,
            string speakerName,
            string displayText,
            SpeechMode mode,
            AudibilityTier tier,
            float opacity,
            int stackAge,
            Department department,
            string actorName,
            bool gesture = false,
            VectorImage gestureIcon = null,
            float popped = 1f)
        {
            Root.style.display = DisplayStyle.Flex;
            Root.style.left = left;
            Root.style.bottom = bottom;
            Root.style.opacity = opacity * popped;

            // Null hands the scale back to the sheet (a gesture's is its own).
            float popScale = Mathf.Lerp(PopFromScale, 1f, popped);
            Root.style.scale = popped < 1f ? new Scale(new Vector2(popScale, popScale)) : StyleKeyword.Null;

            // The chip is drawn as speech; the mode itself stays Action for everything that decides who sees it and in what order.
            SpeechMode look = gesture ? SpeechMode.Speak : mode;

            Root.EnableInClassList("comms-subtitle--clear", tier == AudibilityTier.Clear);
            Root.EnableInClassList("comms-subtitle--muffled", tier == AudibilityTier.Muffled);
            Root.EnableInClassList("comms-subtitle--aged", stackAge > 0);
            Root.EnableInClassList("comms-subtitle--aged-far", stackAge > 1);
            Root.EnableInClassList("comms-subtitle--gesture", gesture);
            ApplyModeClass(look);
            ApplyDepartment(mode, department);

            bool showName = !string.IsNullOrEmpty(speakerName);
            string nameText = showName ? speakerName.ToUpperInvariant() : string.Empty;
            _head.style.display = showName ? DisplayStyle.Flex : DisplayStyle.None;
            _name.text = nameText;

            // A gesture's line carries its own coloured names, so its actor is not split out into the who label.
            string whoText = null;
            string lineText = displayText;
            if (!gesture
                && mode == SpeechMode.Action
                && LocalSpeechChipText.TrySplitActionName(displayText, actorName, out string who, out string rest))
            {
                whoText = who;
                lineText = rest;
            }

            _who.style.display = whoText != null ? DisplayStyle.Flex : DisplayStyle.None;
            _who.text = whoText ?? string.Empty;
            _line.enableRichText = gesture;
            _line.text = lineText;
            _line.style.unityFontStyleAndWeight = look switch
            {
                // A shout's weight is the SemiBold face the USS picks (comms-subtitle--shout), not a synthetic bold.
                SpeechMode.Whisper or SpeechMode.Emote or SpeechMode.Action => FontStyle.Italic,
                _ => FontStyle.Normal,
            };

            VectorImage iconImage = gesture ? gestureIcon : null;
            string iconKind = iconImage != null ? GestureIconKind : IconKindFor(look, tier);
            ApplyIcon(iconKind, iconImage, showName);

            // The colour and italic tags take no room, so a gesture's line is measured without them.
            string measuredText = gesture ? ActionNameColours.Strip(lineText) : lineText;
            FitWidth(nameText, measuredText, whoText, look, showName, iconKind);
        }

        /// <summary>The words that say how a line was said, as an icon: null for plain speech.</summary>
        internal static string IconKindFor(SpeechMode mode, AudibilityTier tier) => mode switch
        {
            SpeechMode.Shout => "shout",
            SpeechMode.Whisper => "whisper",
            SpeechMode.Action => "action",
            SpeechMode.Radio => "radio",
            SpeechMode.Announcement => "announce",
            _ => tier == AudibilityTier.Muffled ? "muffled" : null,
        };

        /// <summary>
        /// Same plausibility check the chip and the draft both use: a measure that comes back far narrower than the
        /// text is a font that had not resolved yet, never a width to pin.
        /// </summary>
        internal static bool IsPlausibleTextWidth(string text, float measuredWidth)
        {
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }

            float minExpected = Mathf.Max(12f, text.Length * 3.5f);
            return measuredWidth >= minExpected;
        }

        internal static float LetterSpacingExtra(string text, float letterSpacingPx)
        {
            if (letterSpacingPx <= 0f || string.IsNullOrEmpty(text) || text.Length < 2)
            {
                return 0f;
            }

            return letterSpacingPx * (text.Length - 1);
        }

        private static Label NewLabel(string className)
        {
            Label label = new() { enableRichText = false, pickingMode = PickingMode.Ignore };
            label.AddToClassList(className);
            return label;
        }

        private void ApplyModeClass(SpeechMode mode)
        {
            for (int i = 0; i < ModeClasses.Length; i++)
            {
                Root.EnableInClassList(ModeClasses[i], false);
            }

            string modeClass = mode switch
            {
                SpeechMode.Whisper => "comms-subtitle--whisper",
                SpeechMode.Shout => "comms-subtitle--shout",
                SpeechMode.Emote => "comms-subtitle--emote",
                SpeechMode.Action => "comms-subtitle--action",
                SpeechMode.Radio => "comms-subtitle--radio",
                SpeechMode.Announcement => "comms-subtitle--announce",
                _ => "comms-subtitle--speak",
            };

            Root.EnableInClassList(modeClass, true);
        }

        /// <summary>A radio or an announcement is a channel's, not a person's: it takes no department.</summary>
        private void ApplyDepartment(SpeechMode mode, Department department)
        {
            string target = mode is SpeechMode.Radio or SpeechMode.Announcement
                ? null
                : LocalSpeechChipText.DepartmentClass(department);
            if (target == _departmentClass)
            {
                return;
            }

            if (_departmentClass != null)
            {
                Root.RemoveFromClassList(_departmentClass);
            }

            if (target != null)
            {
                Root.AddToClassList(target);
            }

            _departmentClass = target;
        }

        /// <summary>
        /// The icon leads the name when the chip has one, else the line. <paramref name="image"/> is a picture the line brings
        /// (a gesture's); without one the icon kind's class supplies it.
        /// </summary>
        private void ApplyIcon(string iconKind, VectorImage image, bool showName)
        {
            if (iconKind != _iconKind)
            {
                if (_iconKind != null)
                {
                    _icon.RemoveFromClassList(IconClassPrefix + _iconKind);
                }

                if (iconKind != null)
                {
                    _icon.AddToClassList(IconClassPrefix + iconKind);
                }

                _iconKind = iconKind;
            }

            if (image != _iconImage)
            {
                _iconImage = image;
                // Null hands the picture back to the kind's class.
                _icon.style.backgroundImage = image != null
                    ? new StyleBackground(Background.FromVectorImage(image))
                    : StyleKeyword.Null;
            }

            if (iconKind == null)
            {
                _icon.style.display = DisplayStyle.None;
                return;
            }

            _icon.style.display = DisplayStyle.Flex;
            VisualElement host = showName ? _head : _row;
            if (_icon.parent != host)
            {
                host.Insert(0, _icon);
            }
        }

        /// <summary>
        /// Hug content for short lines; only pin the chip to max-width when text must wrap.
        /// Never shrink-fit via binary search — that under-measured (esp. with letter-spacing)
        /// and forced breaks like "NEED / OXYGEN".
        /// </summary>
        private void FitWidth(string nameText, string lineText, string whoText, SpeechMode mode, bool showName, string iconKind)
        {
            float maxChip = mode switch
            {
                SpeechMode.Whisper => 300f,
                SpeechMode.Shout => 480f,
                SpeechMode.Announcement => 520f,
                _ => 420f,
            };

            // A shout's outline is 2 px all round, a radio's edge 2 px on the left.
            float edges = mode switch
            {
                SpeechMode.Shout => 2f * Edge,
                SpeechMode.Radio => Edge,
                _ => 0f,
            };
            float padX = PaddingX + edges;

            float maxContent = Mathf.Max(8f, maxChip - padX);
            float letterSpacing = mode is SpeechMode.Whisper or SpeechMode.Shout ? 1f : 0f;

            float iconWidth = iconKind == null
                ? 0f
                : (mode == SpeechMode.Shout ? ShoutIconWidth : IconWidth) + IconGap;
            float headLead = showName ? iconWidth : 0f;
            float lead = showName ? 0f : iconWidth;

            // Clear prior constraints so Undefined measure is truly unconstrained.
            _line.style.maxWidth = StyleKeyword.None;
            _name.style.maxWidth = StyleKeyword.None;

            if (whoText != null)
            {
                Vector2 whoSize = _who.MeasureTextSize(
                    whoText, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined);
                lead += (IsPlausibleTextWidth(whoText, whoSize.x) ? whoSize.x : whoText.Length * 9f) + WhoGap;
            }

            Vector2 naturalLine = _line.MeasureTextSize(
                lineText, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined);

            _line.style.maxWidth = Mathf.Max(8f, maxContent - lead);
            _name.style.maxWidth = Mathf.Max(8f, maxContent - headLead);
            Root.style.maxWidth = maxChip;

            // Failed metrics → let Yoga size; never pin a tiny width.
            if (!IsPlausibleTextWidth(lineText, naturalLine.x))
            {
                _line.style.whiteSpace = WhiteSpace.Normal;
                Root.style.width = StyleKeyword.Auto;
                return;
            }

            float contentWidth = naturalLine.x + LetterSpacingExtra(lineText, letterSpacing) + lead;
            if (showName)
            {
                Vector2 nameSize = _name.MeasureTextSize(
                    nameText, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined);
                if (IsPlausibleTextWidth(nameText, nameSize.x))
                {
                    // Names always use letter-spacing: 1px in USS.
                    contentWidth = Mathf.Max(
                        contentWidth,
                        nameSize.x + LetterSpacingExtra(nameText, 1f) + headLead);
                }
            }

            // Slack for measure vs render rounding — without this the last word wraps.
            const float MeasureSlack = 10f;

            if (contentWidth + MeasureSlack <= maxContent)
            {
                // Hard-stop premature wraps from Yoga / measure slack.
                _line.style.whiteSpace = WhiteSpace.NoWrap;
                Root.style.width = StyleKeyword.Auto;
                return;
            }

            // Truly long: allow wrap at maxContent, chip fills max.
            _line.style.whiteSpace = WhiteSpace.Normal;
            Root.style.width = maxChip;
        }
    }
}
