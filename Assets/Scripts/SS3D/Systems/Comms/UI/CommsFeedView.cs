#pragma warning disable SS3D0014 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt N1)
using System.Collections.Generic;
using SS3D.Systems.IdAccess;
using SS3D.UI.Shell;
using SS3D.UI.Shell.Hud;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Comms.UI
{
    /// <summary>
    /// Screen-space radio stack (middle-left), all-station announcement banner (top-middle) and the action feed
    /// (<see cref="ActionFeedView"/>), top-middle too, which the banner pushes down while it shows.
    /// Radio cards: radio-tower icon beside the channel over the sender's name, the line below; the channel's colour on
    /// the card's edge, header and icon, and a lighter tone of it on the name. The banner stands apart: its title on an
    /// amber band between chevrons, then the line and the signature (name, then job in its department's colour; none for
    /// a station message) between two amber megaphone badges; a long line is set smaller. A card slides in from the left
    /// and the banner drops from the top (<see cref="UiMotion"/>), its frame flashing three times as it lands, its
    /// chevrons chasing toward the title and its megaphone squares glowing while it shows (<see cref="TickBanner"/>, the
    /// looks in CommsFeed.uss); both fade out here. It never grows or sits under the OOC column on the right.
    /// </summary>
    public sealed class CommsFeedView
    {
        private const int MaxRadioCards = 6;
        private const float RadioFadeSeconds = 8f;
        /// <summary>How long a banner stays when nothing takes longer to read it out.</summary>
        public const float AnnounceFadeSeconds = 10f;

        // How far toward white the sender's name is from the channel's colour.
        private const float SenderLighten = 0.45f;

        // The least bright a channel's name is in the chat window's small text, 0 to 1.
        private const float ReadableGray = 0.6f;

        // The banner's lights, in ms from when it shows (the bible's motion.css): three flashes as it lands, a chevron
        // chase stepping inward, and the megaphone squares' glow.
        private const long BannerStepMs = 30;
        private const long FlashStartMs = 300;
        private const long FlashPeriodMs = 220;
        private const int FlashCount = 3;
        private const long ChaseStepMs = 150;
        private const int ChevronsPerSide = 3;
        private const long BeatHalfMs = 600;

        // Past these many characters the line steps down a size, so even a full message stays a few lines.
        private const int LongMessage = 70;
        private const int LongerMessage = 140;

        // The banner keeps this much room each side, so it stays clear of the OOC column (472 px at the right edge),
        // between its narrowest and widest. On a screen too narrow for that (720p) it moves left of the column instead,
        // no nearer the left edge than the radio cards.
        private const float SideColumnReserve = 488f;
        private const float BannerEdgeGap = 16f;
        private const float BannerMinWidth = 640f;
        private const float BannerMaxWidth = 1000f;

        private readonly StyleSheet _styleSheet;
        private readonly VectorImage _radioIcon;
        private readonly List<RadioCard> _radioCards = new();
        private readonly ActionFeedView _actions = new();

        private VisualElement _root;
        private VisualElement _radioStack;
        private VisualElement _announceStrip;
        private VisualElement _announceBanner;
        private Label _announceTitle;
        private Label _announceBody;
        private VisualElement _announceFrom;
        private Label _announceName;
        private Label _announceDot;
        private Label _announceJob;
        private float _announceExpiry;
        private readonly List<VisualElement> _leftChevrons = new();
        private readonly List<VisualElement> _rightChevrons = new();
        private IVisualElementScheduledItem _announceLights;
        private long _announceShownMs = -1;

        private sealed class RadioCard
        {
            public VisualElement Root;
            public VisualElement Icon;
            public Label Header;
            public Label Sender;
            public Label Body;
            public float Expiry;
        }

        public CommsFeedView(StyleSheet styleSheet, VectorImage radioIcon = null)
        {
            _styleSheet = styleSheet;
            _radioIcon = radioIcon;
        }

        public void Attach(VisualElement layerRoot)
        {
            _root = new VisualElement();
            _root.AddToClassList("comms-feed");
            _root.pickingMode = PickingMode.Ignore;
            if (_styleSheet != null)
            {
                _root.styleSheets.Add(_styleSheet);
            }

            _radioStack = new VisualElement();
            _radioStack.AddToClassList("comms-feed__radio-stack");
            _radioStack.pickingMode = PickingMode.Ignore;
            _root.Add(_radioStack);

            _announceBanner = new VisualElement();
            _announceBanner.AddToClassList("comms-feed__announce");
            _announceBanner.pickingMode = PickingMode.Ignore;
            _announceBanner.style.display = DisplayStyle.None;

            VisualElement band = Part("comms-feed__announce-band");
            _announceTitle = new Label { pickingMode = PickingMode.Ignore };
            _announceTitle.AddToClassList("comms-feed__announce-title");
            band.Add(Chevrons("comms-feed__announce-chevrons--left", _leftChevrons));
            band.Add(_announceTitle);
            band.Add(Chevrons("comms-feed__announce-chevrons--right", _rightChevrons));
            _announceBanner.Add(band);

            VisualElement main = Part("comms-feed__announce-main");
            _announceBody = new Label { pickingMode = PickingMode.Ignore };
            _announceBody.AddToClassList("comms-feed__announce-body");
            main.Add(_announceBody);
            _announceFrom = Part("comms-feed__announce-from");
            _announceName = new Label { pickingMode = PickingMode.Ignore };
            _announceName.AddToClassList("comms-feed__announce-name");
            _announceDot = new Label("·") { pickingMode = PickingMode.Ignore };
            _announceDot.AddToClassList("comms-feed__announce-dot");
            _announceJob = new Label { pickingMode = PickingMode.Ignore };
            _announceJob.AddToClassList("comms-feed__announce-job");
            _announceFrom.Add(_announceName);
            _announceFrom.Add(_announceDot);
            _announceFrom.Add(_announceJob);
            main.Add(_announceFrom);

            VisualElement row = Part("comms-feed__announce-row");
            row.Add(Badge("comms-feed__announce-badge--left"));
            row.Add(main);
            row.Add(Badge("comms-feed__announce-badge--right"));
            _announceBanner.Add(row);

            // Before the banner, which draws over it while it moves out of the way.
            _root.Add(_actions.Root);

            _announceStrip = Part("comms-feed__announce-strip");
            _announceStrip.Add(_announceBanner);
            _root.Add(_announceStrip);
            _root.RegisterCallback<GeometryChangedEvent>(OnScreenResized);

            // Scaled as one surface (HudSettings Radio feed). The cards come and go, so nothing is moved for them, and they
            // draw behind the rest of the HUD: the equipment grid and storage panels open over them (owner, 2026-12-16).
            HudFrame feedFrame = HudFrame.Screen(layerRoot, HudElement.RadioFeed, HudPush.None);
            feedFrame.Add(_root);
            feedFrame.SendToBack();
        }

        public void Detach()
        {
            _root?.UnregisterCallback<GeometryChangedEvent>(OnScreenResized);
            if (_announceBanner != null)
            {
                StopBannerLights();
            }

            _leftChevrons.Clear();
            _rightChevrons.Clear();

            _root?.RemoveFromHierarchy();
            _root = null;
            _radioStack = null;
            _announceStrip = null;
            _announceBanner = null;
            _announceTitle = null;
            _announceBody = null;
            _announceFrom = null;
            _announceName = null;
            _announceDot = null;
            _announceJob = null;
            _radioCards.Clear();
        }

        public void PushRadio(string header, string sender, string body, Color accent)
        {
            if (_radioStack == null)
            {
                return;
            }

            RadioCard card = AcquireRadioCard();
            card.Header.text = header ?? string.Empty;
            card.Sender.text = sender ?? string.Empty;
            card.Sender.style.display = string.IsNullOrEmpty(card.Sender.text)
                ? DisplayStyle.None
                : DisplayStyle.Flex;
            card.Body.text = body ?? string.Empty;
            TintLine(card.Root, card.Icon, accent);
            TintText(card.Header, accent);
            TintText(card.Sender, Color.Lerp(accent, Color.white, SenderLighten));

            card.Expiry = Time.time + RadioFadeSeconds;
            // The entrance's class looks set the opacity; only the fade-out writes it (Tick).
            card.Root.style.opacity = StyleKeyword.Null;
            card.Root.style.display = DisplayStyle.Flex;
            _radioStack.Add(card.Root);
            UiMotion.Enter(card.Root);

            while (_radioCards.Count > MaxRadioCards)
            {
                ReleaseOldestRadioCard();
            }
        }

        /// <summary>
        /// A radio channel's colour on a line's edge and icon, straight from its asset (<see cref="CommsChannel.Color"/>), so a new
        /// channel needs no stylesheet. The chat window's radio lines take it from here too (comms.md §9).
        /// </summary>
        public static void TintLine(VisualElement line, VisualElement icon, Color accent)
        {
            line.style.borderLeftColor = accent; // A line has one edge, on either side: the other is 0 px wide.
            line.style.borderRightColor = accent;
            if (icon != null)
            {
                icon.style.unityBackgroundImageTintColor = accent;
            }
        }

        public static void TintText(Label text, Color colour) => text.style.color = colour;

        /// <summary><paramref name="accent"/> as small text on a dark plate: a dark channel's (Syndicate, Command) is lightened until it reads.</summary>
        public static Color AsText(Color accent) =>
            Color.Lerp(accent, Color.white, Mathf.InverseLerp(accent.grayscale, 1f, ReadableGray));

        /// <summary>Hides the whole feed while a full-screen tool (the map editor) owns the screen; messages keep arriving.</summary>
        public void SetVisible(bool visible)
        {
            DisplayStyle display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (_root != null && _root.style.display != display)
            {
                _root.style.display = display;
            }
        }

        /// <summary>
        /// Shows the banner. <paramref name="signer"/> and <paramref name="job"/> sign it (the job coloured by
        /// <paramref name="department"/>); with no signer it is the station's own message and unsigned. It stays at least
        /// as long as it takes to read it out (<paramref name="spokenSeconds"/>).
        /// </summary>
        public void ShowAnnouncement(string title, string body, string signer = null, string job = null,
            Department department = Department.None, float spokenSeconds = 0f)
        {
            if (_announceBanner == null)
            {
                return;
            }

            _announceTitle.text = title ?? "ALL-STATION";
            _announceBody.text = body ?? string.Empty;
            bool signed = !string.IsNullOrEmpty(signer);
            bool hasJob = !string.IsNullOrEmpty(job);
            _announceFrom.style.display = signed ? DisplayStyle.Flex : DisplayStyle.None;
            _announceName.text = signer ?? string.Empty;
            _announceJob.text = job ?? string.Empty;
            _announceDot.style.display = hasJob ? DisplayStyle.Flex : DisplayStyle.None;
            _announceJob.style.display = hasJob ? DisplayStyle.Flex : DisplayStyle.None;
            _announceJob.ClearClassList();
            _announceJob.AddToClassList("comms-feed__announce-job");
            if (department != Department.None)
                _announceJob.AddToClassList("comms-feed__announce-job--" + department.ToString().ToLowerInvariant());
            int length = _announceBody.text.Length;
            _announceBanner.EnableInClassList("comms-feed__announce--long", length > LongMessage && length <= LongerMessage);
            _announceBanner.EnableInClassList("comms-feed__announce--longer", length > LongerMessage);
            _announceExpiry = Time.time + Mathf.Max(AnnounceFadeSeconds, spokenSeconds + 1f);
            _announceBanner.style.opacity = StyleKeyword.Null;
            _announceBanner.style.display = DisplayStyle.Flex;
            UiMotion.Enter(_announceBanner);
            StopBannerLights();
            _announceLights = _announceBanner.schedule.Execute(TickBanner).Every(BannerStepMs);
        }

        // Fits the banner's strip, which centres it, to the screen. Only the screen's width may decide this: placing the
        // banner by its own measured width never settles, as each move can round that width a pixel the other way.
        private void OnScreenResized(GeometryChangedEvent evt)
        {
            float screenWidth = evt.newRect.width;
            if (evt.target != _root || float.IsNaN(screenWidth) || screenWidth <= 0f)
            {
                return;
            }

            _announceBanner.style.maxWidth = Mathf.Clamp(screenWidth - 2f * SideColumnReserve, BannerMinWidth, BannerMaxWidth);

            // Where even the narrowest banner reaches the OOC column, the strip ends short of the right edge.
            float overlap = BannerMinWidth + 2f * SideColumnReserve - screenWidth;
            float mostInset = screenWidth - BannerMinWidth - 2f * BannerEdgeGap;
            float right = Mathf.Max(0f, Mathf.Min(overlap, mostInset));
            _announceStrip.style.right = right;
            _actions.Root.style.right = right;
        }

        /// <summary>Draws the action feed's lines, newest first.</summary>
        public void ShowActions(IReadOnlyList<ActionFeedModel.Line> lines) => _actions.Render(lines, Time.time);

        public void Tick()
        {
            float now = Time.time;
            for (int i = _radioCards.Count - 1; i >= 0; i--)
            {
                RadioCard card = _radioCards[i];
                float remaining = card.Expiry - now;
                if (remaining <= 0f)
                {
                    card.Root.RemoveFromHierarchy();
                    card.Root.style.display = DisplayStyle.None;
                    _radioCards.RemoveAt(i);
                    continue;
                }

                if (remaining < 1.5f)
                {
                    card.Root.style.opacity = remaining / 1.5f;
                }
            }

            if (_announceBanner != null && _announceBanner.style.display != DisplayStyle.None)
            {
                float remaining = _announceExpiry - now;
                if (remaining <= 0f)
                {
                    _announceBanner.style.display = DisplayStyle.None;
                    StopBannerLights();
                }
                else if (remaining < 1.5f)
                {
                    _announceBanner.style.opacity = remaining / 1.5f;
                }
            }

            _actions.MoveDown(BannerHeight());
        }

        // How far down the banner reaches: 0 with none up, or before it is laid out.
        private float BannerHeight()
        {
            if (_announceBanner == null || _announceBanner.style.display == DisplayStyle.None)
            {
                return 0f;
            }

            float height = _announceBanner.layout.height;
            return float.IsNaN(height) ? 0f : height;
        }

        private RadioCard AcquireRadioCard()
        {
            RadioCard card = new()
            {
                Root = new VisualElement(),
            };
            card.Root.AddToClassList("comms-feed__radio-card");
            card.Root.pickingMode = PickingMode.Ignore;

            VisualElement topRow = new VisualElement();
            topRow.AddToClassList("comms-feed__radio-top");
            topRow.pickingMode = PickingMode.Ignore;

            VisualElement headerCluster = new VisualElement();
            headerCluster.AddToClassList("comms-feed__radio-header-cluster");
            headerCluster.pickingMode = PickingMode.Ignore;

            card.Icon = new VisualElement();
            card.Icon.AddToClassList("comms-feed__radio-icon");
            card.Icon.pickingMode = PickingMode.Ignore;
            if (_radioIcon != null)
            {
                card.Icon.style.backgroundImage = new StyleBackground(_radioIcon);
            }

            headerCluster.Add(card.Icon);

            // The channel over the sender's name.
            VisualElement names = Part("comms-feed__radio-names");
            card.Header = new Label { pickingMode = PickingMode.Ignore };
            card.Header.AddToClassList("comms-feed__radio-header");
            names.Add(card.Header);
            card.Sender = new Label { pickingMode = PickingMode.Ignore };
            card.Sender.AddToClassList("comms-feed__radio-sender");
            names.Add(card.Sender);
            headerCluster.Add(names);

            topRow.Add(headerCluster);

            card.Root.Add(topRow);

            card.Body = new Label();
            card.Body.AddToClassList("comms-feed__radio-body");
            card.Root.Add(card.Body);

            _radioCards.Add(card);
            return card;
        }

        // Lights the banner for the time since it showed: the frame flashes three times as it lands, one chevron a side is
        // lit, stepping inward with a dark beat after the inner one, and the megaphone squares glow every other beat.
        private void TickBanner(TimerState timer)
        {
            if (_announceShownMs < 0)
            {
                _announceShownMs = timer.now;
            }

            long t = timer.now - _announceShownMs;
            long flashT = t - FlashStartMs;
            bool flash = flashT >= 0 && flashT < FlashPeriodMs * FlashCount && flashT % FlashPeriodMs < FlashPeriodMs / 2;
            _announceBanner.EnableInClassList("comms-feed__announce--flash", flash);

            int lit = (int)(t / ChaseStepMs % (ChevronsPerSide + 1));
            for (int i = 0; i < _leftChevrons.Count; i++)
            {
                _leftChevrons[i].EnableInClassList("comms-feed__announce-chevron--lit", i == lit);
                _rightChevrons[i].EnableInClassList("comms-feed__announce-chevron--lit", i == lit);
            }

            _announceBanner.EnableInClassList(UiMotion.PulseClass, t / BeatHalfMs % 2 == 1);
        }

        private void StopBannerLights()
        {
            _announceLights?.Pause();
            _announceLights = null;
            _announceShownMs = -1;
            _announceBanner.RemoveFromClassList("comms-feed__announce--flash");
            _announceBanner.RemoveFromClassList(UiMotion.PulseClass);
        }

        private static VisualElement Part(string className)
        {
            VisualElement part = new() { pickingMode = PickingMode.Ignore };
            part.AddToClassList(className);
            return part;
        }

        // Three chevrons pointing at the title, outermost first; the right set is mirrored in USS.
        private static VisualElement Chevrons(string sideClass, List<VisualElement> chevrons)
        {
            VisualElement set = Part("comms-feed__announce-chevrons");
            set.AddToClassList(sideClass);
            for (int i = 0; i < ChevronsPerSide; i++)
            {
                VisualElement chevron = Part("comms-feed__announce-chevron");
                chevrons.Add(chevron);
                set.Add(chevron);
            }

            return set;
        }

        // A megaphone on an amber square; the right one is mirrored in USS.
        private static VisualElement Badge(string sideClass)
        {
            VisualElement badge = Part("comms-feed__announce-badge");
            badge.AddToClassList(sideClass);
            badge.Add(Part("comms-feed__announce-badge-icon"));
            return badge;
        }

        private void ReleaseOldestRadioCard()
        {
            if (_radioCards.Count == 0)
            {
                return;
            }

            RadioCard oldest = _radioCards[0];
            oldest.Root.RemoveFromHierarchy();
            _radioCards.RemoveAt(0);
        }
    }
}
