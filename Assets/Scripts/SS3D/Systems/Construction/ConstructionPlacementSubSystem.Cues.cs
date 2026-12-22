using FishNet.Object;
using SS3D.Core.Behaviours;
using SS3D.Systems.Assembly;
using UnityEngine;

namespace SS3D.Systems.Construction
{
    /// <summary>
    /// Networked work-cue RPC bridge for <see cref="ConstructionPlacementSubSystem"/> (construction.md §11).
    /// Client presentation (sparks, sounds, smoke, debris sprites, and consumable hand hiding) lives in
    /// <see cref="ConstructionWorkCuePlayer"/> and <see cref="ConstructionWorkVfx"/>.
    /// </summary>
    public sealed partial class ConstructionPlacementSubSystem
    {
        private readonly ConstructionWorkCuePlayer _workCues = new();
        private int _nextCueId = 1;

        private int HandleBeginWorkCue(Vector3 point, Vector3 worker, AssemblyToolKind tool,
            AssemblyWorkVfxKind vfx, NetworkObject hiddenItem, float seconds) =>
            ServerBeginWorkCue(point, worker, tool, vfx, hiddenItem, seconds);

        /// <summary>
        /// Starts the work cue for a timed step at <paramref name="point"/> facing <paramref name="worker"/>.
        /// Returns an id for <see cref="ServerEndWorkCue"/>, or 0 when nothing would play or hide.
        /// </summary>
        public int ServerBeginWorkCue(Vector3 point, Vector3 worker, ConstructionInput input, float seconds)
        {
            if (this.RefuseOnClient()) return 0;
            return ServerBeginWorkCue(point, worker, ToolFor(input), AssemblyWorkVfxKind.None, null, seconds);
        }

        /// <inheritdoc cref="ServerBeginWorkCue(Vector3, Vector3, ConstructionInput, float)"/>
        public int ServerBeginWorkCue(Vector3 point, Vector3 worker, ConstructionInput input,
            AssemblyWorkVfxKind vfx, NetworkObject hiddenItem, float seconds)
        {
            if (this.RefuseOnClient()) return 0;
            return ServerBeginWorkCue(point, worker, ToolFor(input), vfx, hiddenItem, seconds);
        }

        private int ServerBeginWorkCue(Vector3 point, Vector3 worker, AssemblyToolKind tool,
            AssemblyWorkVfxKind vfx, NetworkObject hiddenItem, float seconds)
        {
            bool hasToolCue = tool == AssemblyToolKind.Welder || tool == AssemblyToolKind.Crowbar;
            if (!IsServerInitialized || (!hasToolCue && vfx == AssemblyWorkVfxKind.None && hiddenItem == null))
            {
                return 0;
            }

            int id = _nextCueId++;
            RpcBeginWorkCue(id, point, HorizontalNormal(point, worker), (byte)tool, (byte)vfx, hiddenItem, seconds);
            return id;
        }

        private static AssemblyToolKind ToolFor(ConstructionInput input) => input switch
        {
            ConstructionInput.Welder => AssemblyToolKind.Welder,
            ConstructionInput.Crowbar => AssemblyToolKind.Crowbar,
            _ => AssemblyToolKind.None,
        };

        public void ServerEndWorkCue(int id)
        {
            if (this.RefuseOnClient()) return;
            if (IsServerInitialized && id > 0)
            {
                RpcEndWorkCue(id);
            }
        }

        public void ServerPlayCompleteBurst(Vector3 point, Vector3 worker, AssemblyWorkVfxKind vfx)
        {
            if (this.RefuseOnClient()) return;
            if (IsServerInitialized && vfx != AssemblyWorkVfxKind.None)
            {
                RpcPlayCompleteBurst(point, HorizontalNormal(point, worker), (byte)vfx);
            }
        }

        [ObserversRpc(RunLocally = true)]
        private void RpcBeginWorkCue(int id, Vector3 point, Vector3 normal, byte tool, byte vfx,
            NetworkObject hiddenItem, float seconds)
        {
            if (IsClientInitialized)
            {
                _workCues.Begin(id, point, normal, (AssemblyToolKind)tool, (AssemblyWorkVfxKind)vfx, hiddenItem, seconds);
            }
        }

        [ObserversRpc(RunLocally = true)]
        private void RpcEndWorkCue(int id) => _workCues.End(id);

        [ObserversRpc(RunLocally = true)]
        private void RpcPlayCompleteBurst(Vector3 point, Vector3 normal, byte vfx)
        {
            if (IsClientInitialized)
            {
                ConstructionWorkVfx.EmitCompleteBurst(point, normal, (AssemblyWorkVfxKind)vfx);
            }
        }

        private void ClearWorkCues() => _workCues.Clear();

        private void UpdateWorkCues() => _workCues.Update();

        private static Vector3 HorizontalNormal(Vector3 point, Vector3 worker)
        {
            Vector3 normal = worker - point;
            normal.y = 0f;
            return normal.sqrMagnitude > 0.0001f ? normal.normalized : Vector3.up;
        }
    }
}
