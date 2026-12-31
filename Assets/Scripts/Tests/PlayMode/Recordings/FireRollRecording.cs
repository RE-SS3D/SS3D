#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using FishNet;
using SS3D.Core;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Furniture;
using SS3D.Systems.Health;
using SS3D.Systems.Tile;
using SS3D.Tests.Recording;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Tests.Recordings
{
    /// <summary>The resist key's newer ways out (combat.md §3, main-hud.md §7): rolling out a fire, burning with no roll beside it, and a chair.</summary>
    public sealed class FireRollRecording : Recording.Recording
    {
        // RuntimeStation's Crew Quarters: open floor from x 5 to 15 and z -12 to -2.
        private static readonly Vector3 OpenFloor = new(9.5f, 0f, -7f);

        private static readonly Vector3 ChairFloor = new(8f, 0f, -10f);

        private SeatAnchor _chair;

        private static readonly Shot[] Close =
        {
            new("Side", 90f, 18f, 3f, 0.6f), new("From the feet", 200f, 28f, 3f, 0.6f), Shot.GameView,
        };

        protected override void Script()
        {
            Scene("On fire, stop drop and roll", OpenFloor, Vulnerable, RollItOut, Close);
            Scene("On fire, doing nothing", OpenFloor, Vulnerable, BurnOut, Close);
            Scene("Up from a chair", ChairFloor, SitDown, GetUp);
        }

        private IEnumerator Vulnerable()
        {
            SubSystems.Get<NapalmSubSystem>().ClearFuel();
            EntityInvincibility.ClearServer(InstanceFinder.ClientManager.Connection.ClientId);
            EntityInvincibility.LocalPlayerInvincible = false;
            yield return null;
        }

        private void Ignite() =>
            SubSystems.Get<NapalmSubSystem>().IgniteNearest(Body.GetComponent<HumanHealthController>(), Body.transform.position + (Vector3.up * 1.2f));

        private IEnumerator RollItOut()
        {
            Say("Set on fire");
            Ignite();
            yield return Hold(0.8f);
            Say("C: stop, drop and roll", replay: true);
            yield return Player.Tap(Key.C);
            yield return Hold(3.6f);
            Say("Out, and back up");
            yield return Hold(2f);
        }

        private IEnumerator BurnOut()
        {
            Say("Set on fire, no key pressed: it burns for six seconds", replay: true);
            Ignite();
            yield return Hold(7f);
        }

        private IEnumerator SitDown()
        {
            SubSystems.Get<NapalmSubSystem>().ClearFuel();
            if (_chair == null)
            {
                TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
                // The first tile beside them with nothing on it: a vent and a drain are near.
                _chair = new[] { Vector3.back, Vector3.forward, Vector3.left, Vector3.right }
                    .Select(side => tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset("OfficeChair"), ChairFloor + side, Direction.East, replaceExisting: false))
                    .First(placed => placed.Success).Instance.GetComponent<SeatAnchor>();
                yield return Hold(0.3f);
            }

            Body.GetComponent<HumanoidBodyStateMachine>().ServerTrySit(_chair);
            yield return WaitFor(() => _chair.Phase == SeatPhase.Seated, "they sit down");
        }

        private IEnumerator GetUp()
        {
            yield return Hold(0.5f);
            Say("C: get up", replay: true);
            yield return Player.Tap(Key.C);
            yield return Hold(2.5f);
        }
    }
}
#endif
