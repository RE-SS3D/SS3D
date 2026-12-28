using SS3D.UI.MachineInterface.Components;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.WardTakahashi
{
    /// <summary>
    /// A machine's screen as a Ward-Takahashi terminal: an old phosphor operating system inside the usual device shell. What
    /// never changes is dim; what the machine is doing now is large, near white and glows. This is what every terminal has,
    /// the title, the status line and the start-up; a machine adds its own frames between.
    /// </summary>
    public abstract class WtTerminal : VisualElement
    {
        private readonly Label _unit;
        private readonly VisualElement _status = WtParts.Box("wt-status");
        private readonly VisualElement _statusIcon = WtParts.Icon("ok");
        private readonly WtGlowText _statusText = new("wt-status__text");
        private readonly Label _statusNote = WtParts.Text(string.Empty, "wt-status__note", WtParts.LineClass);
        private readonly WtTyping _typing;
        private string _statusIconName = "ok";

        protected WtTerminal()
        {
            AddToClassList("wt-screen");
            _typing = new WtTyping(this);

            VisualElement top = WtParts.Box("wt-top");
            WtLogo logo = new();
            logo.AddToClassList("wt-top__logo");
            logo.AddToClassList(WtParts.LineClass);
            _unit = WtParts.Text(string.Empty, "wt-top__unit", "wt-dim", WtParts.LineClass);
            top.Add(logo);
            top.Add(WtParts.Text("WARD-TAKAHASHI", "wt-top__brand", WtParts.TitleClass, WtParts.LineClass));
            top.Add(WtParts.Text("PWR-OS 2.1", "wt-dim", WtParts.LineClass));
            top.Add(_unit);
            top.Add(WtParts.Box("wt-top__rule"));
            Add(top);

            _statusIcon.AddToClassList(WtParts.LineClass);
            Label cursor = WtParts.Text("_", "wt-status__cursor", WtParts.TitleClass);
            _status.Add(_statusIcon);
            _status.Add(WtParts.Text("STATUS", "wt-status__label", WtParts.LineClass));
            _status.Add(_statusText);
            _status.Add(cursor);
            _status.Add(_statusNote);
            Add(_status);
            schedule.Execute(() => cursor.visible = !cursor.visible).Every(530);
        }

        /// <summary>Lays the start-up over the finished screen, which is written in once it is over.</summary>
        protected void StartUp(params string[] checks)
        {
            WtBootScreen boot = new("PWR-OS 2.1", checks);
            Add(boot);
            boot.Finished += () => Type(this);
        }

        protected void Type(VisualElement part) => _typing.Play(part);

        protected void ShowUnit(string unit) => _unit.text = unit.ToUpperInvariant();

        protected void ShowStatus(string status, string note, StatusTone tone)
        {
            _statusText.Text = status;
            _statusNote.text = note;
            WtParts.ApplyTone(_status, tone);
            WtParts.SetIcon(_statusIcon, ref _statusIconName, tone switch
            {
                StatusTone.Danger => "danger",
                StatusTone.Warning => "warn",
                _ => "ok",
            });
        }
    }
}
