using System;
using System.Collections.Generic;
using FishNet.Connection;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Electricity;
using SS3D.Systems.Rounds;
using SS3D.Systems.Tile.MapEditor.Gases;
using SS3D.Systems.Tile.MapEditor.Liquids;
using SS3D.Systems.Tile.MapEditor.SystemsView;

namespace SS3D.Systems.Tile.MapEditor
{
    /// <summary>
    /// The server's pause and Room air jobs for the systems views (Documents/architecture/systems/map-editor-systems-views.md, Pause and step, Room air),
    /// kept out of <see cref="MapEditorSubSystem"/>, which owns only the RPCs (<c>MapEditorSystemsView.cs</c>):
    /// <list type="bullet">
    /// <item>the admin pause and step (<see cref="Pause"/>): the gate, who is told the state (every open editor, with whether
    /// it may pause), and the pause lifting when its admin's editor closes, they leave, the round stops, the server stops,
    /// a station template restore or world suspension runs, or something else unpaused a simulation under it;</item>
    /// <item>Room air's resync: every atmos chunk once to the client that turned it on, a few each poll.</item>
    /// </list>
    /// </summary>
    public sealed class MapEditorSystemsViewServer
    {
        public const string RefusedMessage = "Only admins can pause or step the simulation.";
        private const float ResyncSeconds = 0.25f;

        // Cached: SettleStructure runs every paused frame.
        private static readonly Action<IAtmosPortDevice> ResolvePortsAction = ResolvePorts;

        private readonly Func<NetworkConnection, bool> _isEditing;
        private readonly Func<NetworkConnection, bool> _mayControl;
        private readonly Func<IEnumerable<NetworkConnection>> _clients;
        private readonly Action<NetworkConnection, bool, bool> _sendState;
        private readonly Action<NetworkConnection, string> _toast;
        private readonly Func<bool> _roundRunning;
        private float _nextResync;

        /// <param name="isEditing">Whether a connection has the editor open.</param>
        /// <param name="mayControl">The admin gate (<see cref="MapEditorPermissions.MayControlSimulation(NetworkConnection)"/>); asked only of editor users.</param>
        /// <param name="clients">Every connection on the server.</param>
        /// <param name="sendState">Tells one client: paused, and whether it may pause and step.</param>
        /// <param name="toast">Tells one client why it was refused.</param>
        /// <param name="simulations">What to pause and step; the server's atmos and electricity when null.</param>
        /// <param name="roundRunning">
        /// Whether a round is running, so an admin opening the editor pauses it (owner, 2026-12-02: "when editing the map,
        /// the round should pause"); null never pauses on open.
        /// </param>
        public MapEditorSystemsViewServer(Func<NetworkConnection, bool> isEditing, Func<NetworkConnection, bool> mayControl,
            Func<IEnumerable<NetworkConnection>> clients, Action<NetworkConnection, bool, bool> sendState,
            Action<NetworkConnection, string> toast, Func<IEnumerable<ISystemsViewSimulation>> simulations = null,
            Func<bool> roundRunning = null)
        {
            _isEditing = isEditing;
            _mayControl = mayControl;
            _clients = clients;
            _sendState = sendState;
            _toast = toast;
            _roundRunning = roundRunning;
            Pause = new SystemsViewSimulationControl(simulations ?? Simulations);
        }

        /// <summary>The admin pause and step.</summary>
        public SystemsViewSimulationControl Pause { get; }

        /// <summary>The server's atmospherics, electricity, floor liquid and the editor's gas clouds, as far as they exist.</summary>
        public static IEnumerable<ISystemsViewSimulation> Simulations()
        {
            if (SubSystems.TryGet(out AtmosSubSystem atmos))
                yield return atmos;
            if (SubSystems.TryGet(out ElectricitySubSystem electricity))
                yield return electricity;
            if (MapEditorLiquids.Current != null)
                yield return MapEditorLiquids.Current;
            if (MapEditorGases.Current != null)
                yield return MapEditorGases.Current;
        }

        /// <summary>An editor user's Pause, Resume or Step. A refusal is toasted, and the client is told the state again.</summary>
        public SystemsViewSimulationResult Request(NetworkConnection conn, SystemsViewSimulationAction action)
        {
            if (conn == null)
                return SystemsViewSimulationResult.Refused;

            SystemsViewSimulationResult result = Pause.Apply(conn.ClientId, MayControl(conn), action);
            if (result == SystemsViewSimulationResult.Refused)
            {
                _toast(conn, RefusedMessage);
                SendState(conn);
            }
            else if (result is SystemsViewSimulationResult.Paused or SystemsViewSimulationResult.Resumed)
                Broadcast();

            return result;
        }

        /// <summary>
        /// The editor opened (the client is told the state and its rights), or closed or the client left (its Room air ends,
        /// and a pause it holds lifts). An admin opening it in a running round pauses the round, unless it is paused
        /// already; the sim bar's Resume still lets them playtest. Sandbox builders never pause it: that would stop the
        /// round for everyone else on an open server (creative-mode §4).
        /// </summary>
        public void EditorOpenChanged(NetworkConnection conn, bool open)
        {
            if (conn == null)
                return;

            if (open)
            {
                if (!Pause.IsPaused && _roundRunning != null && _roundRunning() && MayControl(conn)
                    && Pause.Apply(conn.ClientId, true, SystemsViewSimulationAction.Pause) == SystemsViewSimulationResult.Paused)
                {
                    Broadcast();
                    return;
                }

                SendState(conn);
                return;
            }

            SetRoomAir(conn, false);
            if (Pause.Release(conn.ClientId))
                Broadcast();
            MapEditorLiquids.Current?.ServerEditorClosed();
            MapEditorGases.Current?.ServerEditorClosed();
        }

        /// <summary>A round that stops running resumes the simulations, whoever paused them.</summary>
        public void RoundStateChanged(RoundState state)
        {
            if (state != RoundState.Ongoing && Pause.ResumeAll())
                Broadcast();
        }

        /// <summary>The server stops: nothing is left paused into the next session (the channels outlive it).</summary>
        public void ServerStopped() => Pause.ResumeAll();

        /// <summary>
        /// Every server frame: the pause lifts if a simulation runs again under it or a world suspension (a map load, clear
        /// or import) starts, and the editor users are told; Room air's resync sends its next chunks every 0.25 s.
        /// </summary>
        public void Update(float now)
        {
            if (Pause.IsPaused && (WorldSimSuspension.IsSuspended ? Pause.ResumeAll() : Pause.Reconcile()))
                Broadcast();

            // Editing under the pause: what was placed or removed joins its network now, without advancing time, so the
            // views and Map Check follow the edit instead of waiting for Step or Resume.
            if (Pause.IsPaused)
                SettleStructure();

            if (now < _nextResync)
                return;

            _nextResync = now + ResyncSeconds;
            if (SubSystems.TryGet(out AtmosSubSystem atmos))
                atmos.SendChunkResync();
        }

        private static void SettleStructure()
        {
            if (SubSystems.TryGet(out AtmosSubSystem atmos))
            {
                atmos.PipeSimulation?.FlushTopology();
                // Devices find their networks in their tick, which the pause stops: a pump's pipe joint caps would wait.
                atmos.PortRegistry.ForEachPort(ResolvePortsAction);
            }

            if (SubSystems.TryGet(out ElectricitySubSystem electricity))
                electricity.SettleTopology();
        }

        private static void ResolvePorts(IAtmosPortDevice port)
        {
            if (port is AtmosPortControllerBase device)
                device.ServerResolvePorts();
        }

        /// <summary>Room air on (already gated by the hub: editor open, authorized, Atmos view) or off for one client.</summary>
        public void SetRoomAir(NetworkConnection conn, bool on)
        {
            if (conn == null || !SubSystems.TryGet(out AtmosSubSystem atmos))
                return;

            if (on)
                atmos.BeginChunkResync(conn);
            else
                atmos.EndChunkResync(conn.ClientId);
        }

        private bool MayControl(NetworkConnection conn) => _isEditing(conn) && _mayControl(conn);

        private void SendState(NetworkConnection conn) => _sendState(conn, Pause.IsPaused, MayControl(conn));

        private void Broadcast()
        {
            foreach (NetworkConnection conn in _clients())
            {
                if (_isEditing(conn))
                    SendState(conn);
            }
        }
    }
}
