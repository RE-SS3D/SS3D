using Coimbra;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Entities;
using SS3D.Systems.Firefighting;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// Server: a squeeze of a spray bottle on its way (cleaning.md §3). As the drops come down on each tile, space cleaner cleans
    /// it and washes who and what is on it; anything else lands there, lube as a slick, and water cools a fire
    /// (<see cref="SprayBottleRules.LandsAfter"/>). The clients draw it with <see cref="SprayPuffView"/>.
    /// </summary>
    public sealed class SprayPuff : MonoBehaviour
    {
        private Vector2Int[] _tiles;
        private Vector2 _nozzle;
        private float _floor;
        private float _age;
        private int _next;
        private Entity _spared;

        // Not space cleaner: the bottle it comes out of, and how much lands on each tile.
        private SubstanceContainer _bottle;
        private float _millilitres;
        private bool _pours;

        /// <summary>Server: a puff from <paramref name="nozzle"/> (x and z) onto <paramref name="tiles"/>, nearest first: space
        /// cleaner, or <paramref name="millilitres"/> a tile of what is in <paramref name="bottle"/>.</summary>
        public static void ServerBegin(Vector2 nozzle, float floor, Vector2Int[] tiles, Entity spared, SubstanceContainer bottle, float millilitres)
        {
            SprayPuff puff = new GameObject(nameof(SprayPuff)).AddComponent<SprayPuff>();
            puff._tiles = tiles;
            puff._nozzle = nozzle;
            puff._floor = floor;
            puff._spared = spared;
            puff._bottle = bottle;
            puff._millilitres = millilitres;
            puff._pours = bottle != null;
        }

        private void Update()
        {
            _age += Time.deltaTime;
            for (; _next < _tiles.Length && _age >= SprayBottleRules.LandsAfter(_nozzle, _tiles[_next]); _next++)
            {
                Vector3 at = new(_tiles[_next].x, _floor, _tiles[_next].y);
                if (_pours)
                {
                    Pour(at);
                    continue;
                }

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

        // The bottle may be gone or emptied since the squeeze.
        private void Pour(Vector3 at)
        {
            if (_bottle == null || _bottle.CurrentVolumeMl <= 0f || !SubSystems.TryGet(out FloorLiquidSubSystem liquids))
            {
                return;
            }

            // /tg/'s water puts out the hotspot on a tile it lands on.
            if (_bottle.GetVolume(CoreReagents.Water) >= _bottle.CurrentVolumeMl * 0.5f && SubSystems.TryGet(out AtmosSubSystem atmos)
                && atmos.Simulation != null)
            {
                ExtinguisherSpray.Cool(atmos.LedgerSite, new TileCoord(atmos.Simulation.MapId, SprayBottleRules.TileOf(new Vector2(at.x, at.z))));
            }

            FloorLiquidKinds kinds = FloorLiquidKinds.Current;
            bool covers = kinds != null
                && SprayBottleRules.Covers(WetFloor.SlipOf(kinds.Traits, kinds.MixOf(_bottle.Entries).Share(1f), 0f), _millilitres);
            bool lies = covers && liquids.Moves.Film(at, 0f, _bottle, _millilitres, FloorLiquidSubSystem.FilmMetres, FloorLiquidSubSystem.FilmStrength);
            if (!lies && !liquids.Moves.PourOut(at, _bottle, _millilitres))
            {
                _bottle.RemoveVolume(MatterAccount.Space, _millilitres);
            }
        }
    }
}
