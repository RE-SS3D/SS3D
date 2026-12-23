using Coimbra;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Liquids;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// Server: space cleaner out of a spray bottle on its way (cleaning.md §3). Each tile is cleaned, and who and what is on it
    /// washed, as the drops come down there (<see cref="SprayBottleRules.LandsAfter"/>). The clients draw it with
    /// <see cref="SprayPuffView"/>.
    /// </summary>
    public sealed class SprayPuff : MonoBehaviour
    {
        private Vector2Int[] _tiles;
        private Vector2 _nozzle;
        private float _floor;
        private float _age;
        private int _next;
        private Entity _spared;

        /// <summary>Server: a puff from <paramref name="nozzle"/> (x and z) onto <paramref name="tiles"/>, nearest first.</summary>
        public static void ServerBegin(Vector2 nozzle, float floor, Vector2Int[] tiles, Entity spared)
        {
            SprayPuff puff = new GameObject(nameof(SprayPuff)).AddComponent<SprayPuff>();
            puff._tiles = tiles;
            puff._nozzle = nozzle;
            puff._floor = floor;
            puff._spared = spared;
        }

        private void Update()
        {
            _age += Time.deltaTime;
            for (; _next < _tiles.Length && _age >= SprayBottleRules.LandsAfter(_nozzle, _tiles[_next]); _next++)
            {
                Vector3 at = new(_tiles[_next].x, _floor, _tiles[_next].y);
                FloorLitter.ServerClear(at);
                if (SubSystems.TryGet(out FloorLiquidSubSystem liquids))
                {
                    liquids.ServerMop(at, 0f, null, 0f);
                }

                CleanerWash.WashTile(_tiles[_next], _floor, CleanerWash.SprayHeight, true, _spared);
            }

            if (_next >= _tiles.Length)
            {
                gameObject.Dispose(true);
            }
        }
    }
}
