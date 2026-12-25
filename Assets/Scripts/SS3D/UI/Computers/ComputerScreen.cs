using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Core;
using SS3D.Systems.Computers;
using SS3D.Systems.Rounds;
using SS3D.UI.MachineInterface.WardTakahashi;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers
{
    /// <summary>
    /// A computer's screen (ui-bible, gameplay/pda-os): the two bars, and between them the home page or the open app. It
    /// follows the server's word on which app that is. A PDA's is a touch screen, where a page waits until the tap that asked
    /// for it was seen; a computer's has a desktop and a mouse.
    /// </summary>
    [UxmlElement]
    public sealed partial class ComputerScreen : VisualElement
    {
        /// <summary>Exit was tapped on the home page.</summary>
        public event Action ExitTapped;

        private const int LowCharge = 15;

        /// <summary>How soon to look again whether what arrived can be shown.</summary>
        private const long WaitMs = 50;

        private readonly WtGlowText _time = new("pda-bar__text");
        private readonly VisualElement _muted = ComputerParts.Icon("muted", "pda-bar__icon");
        private readonly VisualElement _signal = ComputerParts.Icon("signal", "pda-bar__icon");
        private readonly Label _title = ComputerParts.Text(string.Empty, "pda-window__name");
        private readonly WtGlowText _charge = new("pda-bar__text");
        private readonly WtGlowText _user = new("pda-bar__text");
        private readonly Label _leave = ComputerParts.Text("Exit");
        private readonly VisualElement _body = ComputerParts.Box("pda-body");
        private readonly VisualElement _glass = ComputerParts.Box("pda-glass");
        private readonly WtTyping _typing;

        private ComputerSnapshot _device;
        private ComputerAppView _view;
        private string _openApp;
        private int _opening;
        private string _theme;
        private bool _shown;
        private long _tappedAt = -ComputerTouch.TapMs;
        private IVisualElementScheduledItem _turning;
        private IVisualElementScheduledItem _arriving;
        private Func<bool> _isPressed;

        public ComputerScreen()
        {
            AddToClassList("pda");
            VisualElement right = ComputerParts.Box("pda-bar__right");
            right.Add(_muted);
            right.Add(_signal);
            right.Add(_charge);
            VisualElement top = ComputerParts.Box("pda-bar", "pda-bar--top");
            top.Add(_time);
            top.Add(right);

            VisualElement back = ComputerParts.Box("pda-back");
            back.pickingMode = PickingMode.Ignore;
            back.Add(ComputerParts.Box("pda-back__logo"));
            VisualElement desk = ComputerParts.Box("pda-desk");
            desk.Add(back);
            desk.Add(_body);

            ComputerTap leave = new(Leave, "pda-exit");
            leave.Add(_leave);
            VisualElement bottom = ComputerParts.Box("pda-bar", "pda-bar--bottom");
            bottom.Add(_user);
            bottom.Add(leave);

            _glass.Add(top);
            _glass.Add(desk);
            _glass.Add(bottom);
            Add(_glass);

            _typing = new WtTyping(this);
            schedule.Execute(ShowTime).Every(1000);
        }

        private static long Now => (long)(Time.realtimeSinceStartupAsDouble * 1000d);

        private bool IsComputer => _device.Kind == ComputerKinds.Computer;

        /// <summary>A page that a tap asked for is on its way.</summary>
        private bool IsTurning => _turning is { isActive: true };

        /// <summary>Drawing the page again now would lose a press, a list still gliding, or a button waiting for its second tap.</summary>
        private bool IsBusy => _isPressed()
            || _body.Query<PullList>().Where(list => list.IsRunning).First() != null
            || _body.Query<ComputerTap>().Where(tap => tap.IsAsking).First() != null;

        public void Show(in ComputerSnapshot device)
        {
            bool newApps = _device.Apps == null || !_device.Apps.SequenceEqual(device.Apps)
                || !(_device.News ?? Array.Empty<bool>()).SequenceEqual(device.News ?? Array.Empty<bool>());
            _device = device;
            ShowBars();
            if (!_shown)
            {
                _shown = true;
                if (IsComputer)
                {
                    AddToClassList("pda--mouse");
                    ComputerMouse mouse = new(_glass);
                    _isPressed = () => mouse.IsPressed;
                }
                else
                {
                    ComputerTouch touch = new(_glass, () => _tappedAt = Now);
                    _isPressed = () => touch.IsPressed;
                }

                Open();
                if (device.Starting)
                {
                    _glass.Add(new ComputerBoot(device, () => _typing.Play(_body)));
                }
            }
            else if (_openApp != device.OpenApp || _opening != device.Opening)
            {
                WhenTapWasSeen(Open);
            }
            else if (_view != null ? _view.Take(device) : newApps)
            {
                ShowArrived();
            }
        }

        internal void ShowTitle(string title) => _title.text = title;

        internal void TurnPage() => WhenTapWasSeen(() => Put(true));

        internal void Redraw()
        {
            if (!IsTurning)
            {
                Put(false);
            }
        }

        /// <summary>Shows what the server sent, as soon as nothing on the page is half done.</summary>
        private void ShowArrived()
        {
            _arriving?.Pause();
            if (IsBusy)
            {
                _arriving = schedule.Execute(ShowArrived);
                _arriving.ExecuteLater(WaitMs);
            }
            else if (_view != null)
            {
                _view.ShowArrived();
            }
            else
            {
                Put(false);
            }
        }

        private void WhenTapWasSeen(Action turn)
        {
            _turning?.Pause();
            long left = _tappedAt + ComputerTouch.TapMs - Now;
            if (left <= 0)
            {
                turn();
                return;
            }

            _turning = schedule.Execute(turn);
            _turning.ExecuteLater(left);
        }

        private void Open()
        {
            _openApp = _device.OpenApp;
            _opening = _device.Opening;
            _view = ComputerAppHalves<ComputerAppView>.Create(_openApp);
            _view?.Attach(this, _device);
            Put(true);
        }

        private void Put(bool turned)
        {
            _arriving?.Pause();
            List<float> offsets = turned ? null : _body.Query<PullList>().ToList().ConvertAll(list => list.Offset);
            _body.Clear();
            _leave.text = _view != null ? "Back" : "Exit";
            if (_view == null)
            {
                _body.Add(IsComputer
                    ? new ComputerDesktop(InstalledApps(), HasNews, id => _device.Bridge?.OpenApp(id))
                    : new ComputerHome(InstalledApps(), HasNews, id => _device.Bridge?.OpenApp(id)));
            }
            else
            {
                _body.Add(Window(_view.Page()));
            }

            if (offsets != null)
            {
                foreach ((PullList list, float offset) in _body.Query<PullList>().ToList().Zip(offsets, (list, offset) => (list, offset)))
                {
                    list.Offset = offset;
                }
            }

            if (turned)
            {
                _typing.Play(_body);
            }
        }

        private VisualElement Window(ComputerPage page)
        {
            ComputerAppCatalog.TryGet(_openApp, out ComputerAppDefinition app);
            VisualElement title = ComputerParts.Box("pda-window__title");
            if (app != null)
            {
                title.Add(ComputerParts.Icon(app.Icon, "pda-window__icon"));
            }

            _title.text = page.Title ?? (app != null ? app.DisplayName : _openApp);
            title.Add(_title);
            if (IsComputer)
            {
                ComputerTap close = new(() => _device.Bridge?.OpenApp(string.Empty), "pda-window__close");
                close.Add(ComputerParts.Icon("close", "pda-window__cross"));
                title.Add(close);
            }

            VisualElement inner = ComputerParts.Box("pda-window__inner");
            inner.Add(title);
            inner.Add(page.Body);
            VisualElement window = ComputerParts.Box("pda-window", "pda-window--" + _openApp);
            window.Add(inner);
            return window;
        }

        private IEnumerable<ComputerAppDefinition> InstalledApps()
        {
            foreach (string id in _device.Apps ?? Array.Empty<string>())
            {
                if (ComputerAppCatalog.TryGet(id, out ComputerAppDefinition app))
                {
                    yield return app;
                }
            }
        }

        private bool HasNews(string id)
        {
            int at = Array.IndexOf(_device.Apps, id);
            return at >= 0 && _device.News != null && _device.News[at];
        }

        private void Leave()
        {
            if (_view == null)
            {
                ExitTapped?.Invoke();
            }
            else if (!_view.Back())
            {
                _device.Bridge?.OpenApp(string.Empty);
            }
        }

        private void ShowBars()
        {
            ShowTime();
            _muted.EnableInClassList("is-gone", !_device.Muted);
            _signal.EnableInClassList("pda-icon--wired", IsComputer);
            _signal.EnableInClassList("pda-icon--signal", !IsComputer && _device.HasSignal);
            _signal.EnableInClassList("pda-icon--no-signal", !IsComputer && !_device.HasSignal);
            _charge.EnableInClassList("is-gone", IsComputer);
            _charge.Text = _device.Charge == ComputerSnapshot.NoCell ? "--%" : _device.Charge + "%";
            _charge.EnableInClassList("is-danger", _device.Charge <= LowCharge);
            _user.Text = !_device.HasCard ? "No ID card" : $"User: {_device.UserName} ({_device.UserDepartment})";

            ComputerThemes.TryGet(_device.Theme, out ComputerTheme theme);
            if (_theme != theme.Id)
            {
                RemoveFromClassList("pda-theme--" + _theme);
                AddToClassList("pda-theme--" + theme.Id);
                _theme = theme.Id;
            }
        }

        private void ShowTime() =>
            _time.Text = StationClock.At(SubSystems.TryGet(out RoundSubSystem round) ? round.CurrentTimerSeconds : 0);
    }
}
