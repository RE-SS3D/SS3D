#pragma warning disable SS3D0014 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt N1)
using System.Collections.Generic;
using SS3D.Systems.Inputs;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MainHud.Components
{
    /// <summary>
    /// Corner-bracket aim reticle + terminal zone label (main-hud §6); in Harm a small crosshair instead.
    /// Dumb view: paints only from <see cref="ZoneReticleFrame"/> produced by
    /// <see cref="ZoneReticleDriver"/>. Do not toggle color classes from multiple setters.
    /// </summary>
    public sealed class ZoneTargetReticle
    {
        // The brackets (Help with a treatment item) are drawn at the crosshair's resting size: the tick tips sit 11 px
        // from the centre, so the bracket frame is 24 px across. Bloom only ever reaches the crosshair looks, but the
        // extra keeps the same proportion in case a bracket look is ever fed one.
        private const float ReticleSize = 24f;
        private const float ReticleBloomExtraPx = 16f;
        private const float ChipGapAboveReticle = 10f;
        private const float CornerMinPx = 3f;
        private const float CornerMaxPx = 8f;

        // The crosshair looks (Harm): a small centre dot with four ticks around it and no frame or line. Bloom pushes
        // the ticks outward; a weapon that is busy (melee swing, gun cooldown or reload) pulls them in, shortens and
        // dims them until it is ready; a landed hit punches them out and swells the dot. The box only has to hold the
        // widest spread plus a punch.
        private const float CrosshairBoxSize = 64f;
        private const float CrosshairGapBasePx = 5f;
        private const float CrosshairGapBloomPx = 8f;
        private const float CrosshairTickLengthPx = 6f;
        private const float CrosshairTickThicknessPx = 4f;
        private const float CrosshairBusyMinGap = 0.25f;
        private const float CrosshairBusyMinLength = 0.5f;
        private const float CrosshairBusyMinOpacity = 0.4f;
        private const float CrosshairHitGapKickPx = 6f;
        private const float CrosshairHitLengthGrow = 0.6f;
        private const float CrosshairHitDotScale = 1.8f;

        private static readonly Vector2[] TickDirections =
        {
            new(0f, -1f), new(0f, 1f), new(-1f, 0f), new(1f, 0f),
        };

        private VisualElement _root;
        private VisualElement _reticle;
        private VisualElement _shakeHost;
        private VisualElement _dot;
        private bool _crosshairStyled;
        private bool _tintOverridden;
        private Color _baseTint = Color.white;
        private readonly List<VisualElement> _ticks = new(4);
        private readonly List<VisualElement> _corners = new(4);
        private Label _chipLabel;

        public VisualElement Root => _root;

        public ZoneTargetReticle()
        {
            BuildTree();
            Apply(new ZoneReticleFrame(
                visible: false,
                cursorScreen: Vector2.zero,
                zoneLabel: string.Empty,
                color: ZoneReticleColorMode.Idle,
                bracketReady01: 1f,
                hitT: -1f,
                shakeOffset: Vector2.zero));
        }

        public void Apply(in ZoneReticleFrame frame)
        {
            if (_root == null)
            {
                return;
            }

            _root.style.display = frame.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!frame.Visible)
            {
                return;
            }

            // CursorScreen is bottom-left screen pixels (mouse / aim ray). UITK layout is panel
            // space (top-left) — skip ScreenToPanel and the reticle drifts under scaled panels.
            Vector2 cursorPanel = frame.CursorScreen;
            IPanel panel = _root.panel;
            if (panel != null)
            {
                cursorPanel = InputInterface.ScreenToPanel(panel, frame.CursorScreen);
            }

            bool dotLook = frame.Look != ZoneReticleLook.Brackets;
            float size = dotLook ? CrosshairBoxSize : ReticleSize + (frame.Bloom01 * ReticleBloomExtraPx);
            float half = size * 0.5f;
            _reticle.style.width = size;
            _reticle.style.height = size;
            _reticle.style.left = cursorPanel.x - half;
            _reticle.style.top = cursorPanel.y - half;
            _reticle.style.bottom = StyleKeyword.Auto;

            _chipLabel.style.left = cursorPanel.x;
            _chipLabel.style.top = cursorPanel.y - half - ChipGapAboveReticle;
            _chipLabel.style.bottom = StyleKeyword.Auto;
            // -50% X centers on cursor; -100% Y sits the label fully above the gap point.
            _chipLabel.style.translate = new Translate(
                new Length(-50, LengthUnit.Percent),
                new Length(-100, LengthUnit.Percent));

            // Exactly one color modifier — clear all, then set the composed mode.
            _reticle.EnableInClassList("zone-target-reticle--valid", frame.Color == ZoneReticleColorMode.Valid);
            _reticle.EnableInClassList("zone-target-reticle--recharging", frame.Color == ZoneReticleColorMode.Recharging);
            _chipLabel.EnableInClassList("zone-target-label--valid", frame.Color == ZoneReticleColorMode.Valid);
            _chipLabel.EnableInClassList("zone-target-label--recharging", frame.Color == ZoneReticleColorMode.Recharging);
            _reticle.EnableInClassList("zone-target-reticle--dot", dotLook);
            _reticle.EnableInClassList("zone-target-reticle--hostile", frame.Color == ZoneReticleColorMode.Hostile);
            _reticle.EnableInClassList("zone-target-reticle--aiming", frame.Color == ZoneReticleColorMode.Aiming);
            ApplyCrosshair(frame, dotLook);

            float cornerPx = Mathf.Lerp(CornerMinPx, CornerMaxPx, Mathf.Clamp01(frame.BracketReady01));
            for (int i = 0; i < _corners.Count; i++)
            {
                _corners[i].style.width = cornerPx;
                _corners[i].style.height = cornerPx;
            }

            bool showLabel = !string.IsNullOrEmpty(frame.ZoneLabel);
            _chipLabel.text = showLabel ? frame.ZoneLabel : string.Empty;
            _chipLabel.style.display = showLabel ? DisplayStyle.Flex : DisplayStyle.None;

            _shakeHost.style.translate = new Translate(frame.ShakeOffset.x, frame.ShakeOffset.y);
        }

        /// <summary>
        /// Lays out the crosshair: the four ticks sit <c>gap</c> px from the centre dot. The accuracy bloom widens the
        /// gap. A busy weapon (<see cref="ZoneReticleFrame.BracketReady01"/> below 1) pulls the ticks in, shortens and
        /// dims them, and they open back out as it becomes ready. A landed hit punches the gap and tick length out,
        /// swells the dot and tints everything white, all easing back with the frame's <c>HitPunch01</c>. The
        /// stylesheet hides the ticks outside the crosshair looks, so leaving the look only needs the dot's inline
        /// values dropped.
        /// </summary>
        private void ApplyCrosshair(in ZoneReticleFrame frame, bool crosshairLook)
        {
            if (!crosshairLook)
            {
                if (_crosshairStyled)
                {
                    _dot.style.opacity = StyleKeyword.Null;
                    _dot.style.scale = StyleKeyword.Null;
                    _dot.style.backgroundColor = StyleKeyword.Null;
                    _tintOverridden = false;
                    _crosshairStyled = false;
                }

                return;
            }

            float ready = Mathf.Clamp01(frame.BracketReady01);
            float punch = frame.HitPunch01;
            float gap = ((CrosshairGapBasePx + (frame.Bloom01 * CrosshairGapBloomPx))
                    * Mathf.Lerp(CrosshairBusyMinGap, 1f, ready))
                + (punch * CrosshairHitGapKickPx);
            float length = CrosshairTickLengthPx
                * Mathf.Lerp(CrosshairBusyMinLength, 1f, ready)
                * (1f + (punch * CrosshairHitLengthGrow));
            // A hit always reads at full strength, even on a weapon that is still busy.
            float opacity = Mathf.Max(Mathf.Lerp(CrosshairBusyMinOpacity, 1f, ready), punch);

            for (int i = 0; i < _ticks.Count; i++)
            {
                Vector2 dir = TickDirections[i];
                VisualElement tick = _ticks[i];
                bool vertical = dir.x == 0f;

                tick.style.width = vertical ? CrosshairTickThicknessPx : length;
                tick.style.height = vertical ? length : CrosshairTickThicknessPx;

                // Margins from the box centre (left/top 50%): the tick's near edge is `gap` away, its far edge a
                // length further out.
                float offset = dir.x + dir.y > 0f ? gap : -(gap + length);
                tick.style.marginLeft = vertical ? -CrosshairTickThicknessPx * 0.5f : offset;
                tick.style.marginTop = vertical ? offset : -CrosshairTickThicknessPx * 0.5f;
                tick.style.opacity = opacity;
            }

            float dotScale = Mathf.Lerp(1f, CrosshairHitDotScale, punch);
            _dot.style.scale = new Scale(new Vector2(dotScale, dotScale));
            _dot.style.opacity = opacity;
            ApplyHitTint(punch);
            _crosshairStyled = true;
        }

        /// <summary>
        /// White at the moment of the hit, easing back to the look's own colour. The base colour is read back from the
        /// stylesheet while no hit is playing, so the tint never has to know which look (red or light) it sits on.
        /// </summary>
        private void ApplyHitTint(float punch)
        {
            if (punch <= 0f)
            {
                if (_tintOverridden)
                {
                    foreach (VisualElement tick in _ticks)
                    {
                        tick.style.backgroundColor = StyleKeyword.Null;
                    }

                    _dot.style.backgroundColor = StyleKeyword.Null;
                    _tintOverridden = false;
                }

                Color resolved = _ticks[0].resolvedStyle.backgroundColor;
                if (resolved.a > 0f)
                {
                    _baseTint = resolved;
                }

                return;
            }

            Color tint = Color.Lerp(_baseTint, Color.white, punch);
            foreach (VisualElement tick in _ticks)
            {
                tick.style.backgroundColor = tint;
            }

            _dot.style.backgroundColor = tint;
            _tintOverridden = true;
        }

        private void BuildTree()
        {
            _root = new VisualElement();
            _root.AddToClassList("zone-target-overlay");
            _root.pickingMode = PickingMode.Ignore;

            _reticle = new VisualElement();
            _reticle.AddToClassList("zone-target-reticle");
            _reticle.pickingMode = PickingMode.Ignore;

            _shakeHost = new VisualElement();
            _shakeHost.AddToClassList("zone-target-reticle__shake");
            _shakeHost.pickingMode = PickingMode.Ignore;

            foreach (string corner in new[]
                     {
                         "zone-target-reticle__corner--tl",
                         "zone-target-reticle__corner--tr",
                         "zone-target-reticle__corner--bl",
                         "zone-target-reticle__corner--br",
                     })
            {
                VisualElement cornerRoot = new();
                cornerRoot.AddToClassList("zone-target-reticle__corner");
                cornerRoot.AddToClassList(corner);
                cornerRoot.pickingMode = PickingMode.Ignore;

                VisualElement h = new();
                h.AddToClassList("zone-target-reticle__arm");
                h.AddToClassList("zone-target-reticle__arm--h");
                h.pickingMode = PickingMode.Ignore;

                VisualElement v = new();
                v.AddToClassList("zone-target-reticle__arm");
                v.AddToClassList("zone-target-reticle__arm--v");
                v.pickingMode = PickingMode.Ignore;

                cornerRoot.Add(h);
                cornerRoot.Add(v);
                _shakeHost.Add(cornerRoot);
                _corners.Add(cornerRoot);
            }

            _dot = new VisualElement();
            _dot.AddToClassList("zone-target-reticle__dot");
            _dot.pickingMode = PickingMode.Ignore;
            _shakeHost.Add(_dot);

            for (int i = 0; i < TickDirections.Length; i++)
            {
                bool vertical = TickDirections[i].x == 0f;
                VisualElement tick = new();
                tick.AddToClassList("zone-target-reticle__tick");
                tick.pickingMode = PickingMode.Ignore;
                tick.style.width = vertical ? CrosshairTickThicknessPx : CrosshairTickLengthPx;
                tick.style.height = vertical ? CrosshairTickLengthPx : CrosshairTickThicknessPx;
                _shakeHost.Add(tick);
                _ticks.Add(tick);
            }

            _reticle.Add(_shakeHost);

            _chipLabel = new Label();
            _chipLabel.AddToClassList("zone-target-label");
            _chipLabel.AddToClassList("font-terminal");
            _chipLabel.pickingMode = PickingMode.Ignore;

            _root.Add(_reticle);
            _root.Add(_chipLabel);
        }

    }
}
