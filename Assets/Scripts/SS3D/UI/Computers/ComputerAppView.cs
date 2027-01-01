using System;
using System.IO;
using SS3D.Systems.Computers;
using UnityEngine;

namespace SS3D.UI.Computers
{
    /// <summary>
    /// The client half of an app: what it shows, and what a tap asks of its <see cref="ComputerApp"/>. One is made each time
    /// the app comes up on a screen, and again for another card (<see cref="ComputerApp.IsTheCards"/>), so it holds only what
    /// is not on the server, such as which of its pages is open.
    /// </summary>
    public abstract class ComputerAppView : IComputerAppHalf
    {
        private ComputerScreen _screen;
        private byte[] _data = Array.Empty<byte>();
        private bool _showsNoSignal;
        private float _keptAt;

        public abstract string Id { get; }

        /// <summary>The app needs the network and the device has none.</summary>
        private bool HasNoSignal => !Device.HasSignal && ComputerAppCatalog.TryGet(Id, out ComputerAppDefinition app) && app.NeedsNetwork;

        /// <summary>What every screen knows of its device: whose it is, its theme, light, charge and signal.</summary>
        protected ComputerSnapshot Device { get; private set; }

        /// <summary>
        /// Its screen is a computer's, with a mouse. An app that does nothing about it looks the same as on a PDA, in smaller
        /// type; one with a layout of its own there keeps it in a file beside the first (<c>NotesView.Computer.cs</c>).
        /// </summary>
        protected bool OnComputer => Device.Kind == ComputerKinds.Computer;

        /// <summary>What to do for the device to have a card to go by; a station computer reads the one its user wears.</summary>
        protected string AskForCard => OnComputer ? "Wear or insert an ID card" : "Insert an ID card";

        /// <summary>It shows something of <see cref="Device"/>, so it is drawn again when that changes and not only its own data.</summary>
        protected virtual bool ShowsDevice => false;

        /// <summary>Something is half done on this page, such as typing, so what arrives waits until the page is turned.</summary>
        protected virtual bool KeepsPage => false;

        /// <summary>Back was tapped. True when that only left a page of the app's own; false leaves the app.</summary>
        public virtual bool Back() => false;

        /// <summary>Puts what the app shows now on an empty page.</summary>
        protected abstract void Draw(ComputerPage page);

        /// <summary>Something it shows has changed. Draws the page again, unless the app can change it in place.</summary>
        protected virtual void Refresh() => Redraw();

        /// <summary>Reads what the server half wrote, in the same order. Not called when it wrote nothing.</summary>
        protected virtual void Read(BinaryReader data)
        {
        }

        /// <summary>Asks the server half to do something (<see cref="ComputerApp.Input"/>).</summary>
        protected void Send(byte action, int value = 0, string text = "") => Device.Bridge?.Input(Id, action, value, text);

        /// <summary>Leaves this app for another installed one.</summary>
        protected void OpenApp(string id) => Device.Bridge?.OpenApp(id);

        /// <summary>Closes the app, as its window's cross does.</summary>
        protected void Close() => OpenApp(string.Empty);

        /// <summary>What a button that asks first says the second time.</summary>
        protected string Again(string what) => (OnComputer ? "Click again to " : "Tap again to ") + what;

        /// <summary>Changes the open window's title without drawing the page again.</summary>
        protected void ShowTitle(string title) => _screen.ShowTitle(title);

        /// <summary>
        /// How many of the <paramref name="seconds"/> that arrived are left by now, so a clock on the page runs by itself
        /// (<see cref="ComputerParts.Clock"/>) and the server half needn't send one every second.
        /// </summary>
        protected float Left(int seconds) => Mathf.Max(0f, seconds - (Time.realtimeSinceStartup - _keptAt));

        /// <summary>Another page of the app comes up, written in from the top.</summary>
        protected void TurnPage() => _screen.TurnPage();

        /// <summary>The same page, with something on it changed.</summary>
        protected void Redraw() => _screen.Redraw();

        internal void Attach(ComputerScreen screen, in ComputerSnapshot device)
        {
            _screen = screen;
            Keep(device);
        }

        /// <summary>Something arrived; true when the page has to show it (<see cref="ShowArrived"/>).</summary>
        internal bool Take(in ComputerSnapshot device)
        {
            bool newData = !_data.AsSpan().SequenceEqual(device.AppData);
            Keep(device);
            return newData || ShowsDevice || _showsNoSignal != HasNoSignal;
        }

        internal void ShowArrived()
        {
            if (_showsNoSignal != HasNoSignal)
            {
                Redraw();
            }
            else if (!KeepsPage)
            {
                Refresh();
            }
        }

        internal ComputerPage Page()
        {
            ComputerPage page = new();
            _showsNoSignal = HasNoSignal;
            if (_showsNoSignal)
            {
                page.Body.Add(ComputerParts.Prompt("No signal"));
            }
            else
            {
                Draw(page);
            }

            return page;
        }

        private void Keep(in ComputerSnapshot device)
        {
            Device = device;
            _keptAt = Time.realtimeSinceStartup;
            _data = device.AppData ?? Array.Empty<byte>();
            if (_data.Length > 0)
            {
                using BinaryReader reader = new(new MemoryStream(_data));
                Read(reader);
            }
        }
    }
}
