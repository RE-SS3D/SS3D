using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Server: every move of liquid between the floor and another place (2026-12_matter-model.md, Decision 65), each through
    /// the exchange ledger's <see cref="MatterLedger.TransferNow"/> from a named site: a container poured out or spilled, a
    /// body's blood and waste, a scoop into a container, a mop's wipe and its film, and the admin, console and test tools
    /// from the admin account. What lands waits in its tile's inbox (<see cref="FloorReservoirs"/>), then lies as one pool or
    /// one mark where it fell. Reached through <see cref="FloorLiquidSubSystem.Moves"/>.
    /// </summary>
    public sealed class FloorLiquidMoves : ICellFloor
    {
        // Drips on one tile before more of them run together into a pool.
        private const int MostDripsOnTile = 5;

        private readonly FloorLiquidSubSystem _liquids;
        private readonly List<ushort> _reagents = new();
        private readonly List<float> _moles = new();
        private SubstancesSubSystem _postingOn;
        private FloorReservoirs _reservoirs;
        private MatterLedger _boundTo;

        internal FloorLiquidMoves(FloorLiquidSubSystem liquids) => _liquids = liquids;

        /// <summary>
        /// Where liquid leaving <paramref name="from"/> at <paramref name="velocity"/> comes to lie: where it lands, or at the
        /// foot of the wall it hits (<see cref="LiquidFoot"/>). False if it meets nothing solid. Every pour of thrown liquid
        /// asks this: a wall's own tile takes none, and what is poured there is lost.
        /// </summary>
        public bool TryLand(Vector3 from, Vector3 velocity, out Vector3 point)
        {
            if (!LiquidDrops.Land(from, velocity, out point, out _, out Vector3 normal))
            {
                return false;
            }

            point = LiquidFoot.Of(point, normal, velocity,
                at => TryGetFloor(at, out _, out FloorReservoirs floor, out TileCoord tile, out _) && floor.Tiles.HasFloor(tile));
            return true;
        }

        /// <summary>
        /// Pours <paramref name="litres"/> of a reagent from <paramref name="from"/> onto the floor under
        /// <paramref name="point"/>. From an External account it comes at <paramref name="kelvin"/> (NaN: the air's); from a
        /// reservoir at its own temperature. False where there is no floor, or for a reagent that isn't a liquid.
        /// </summary>
        public bool Pour(Vector3 point, MatterSite from, ushort reagent, float litres, float kelvin = float.NaN)
        {
            Stage();
            AddLitres(reagent, litres);
            return Land(point, from, kelvin, asDrip: false);
        }

        /// <summary>
        /// Pours <paramref name="volumeMl"/> of what pours in a container's mix, in its shares, onto the floor under
        /// <paramref name="point"/>; its gases go to the air there. Frozen reagents, and what the floor can't take, stay in the
        /// container.
        /// </summary>
        public bool PourOut(Vector3 point, SubstanceContainer container, float volumeMl)
        {
            float loose = container != null ? container.LooseVolumeMl : 0f;
            if (container == null || container.LedgerSlot < 0 || loose <= 0f)
            {
                return false;
            }

            float share = Mathf.Clamp01(volumeMl / loose);
            ReagentRegistry registry = SubstancesSubSystem.CurrentRegistry;
            float kelvin = container.TemperatureKelvin;
            Stage();
            IReadOnlyList<MixtureEntry> entries = container.Entries;
            for (int i = 0; i < entries.Count; i++)
            {
                if (MixtureOperations.IsLoose(registry, entries[i].Reagent, kelvin))
                {
                    AddMl(entries[i].Reagent, entries[i].VolumeMl * share);
                }
            }

            bool landed = Land(point, container.Site, float.NaN, asDrip: false);
            ReleaseGases(point, container.Site);
            return landed;
        }

        /// <summary>
        /// A drop of a reagent at body heat from <paramref name="from"/> lands under <paramref name="point"/>, with
        /// <paramref name="carried"/> (mL by registry index) mixed in. It marks a dry floor; on a pool, or where a few drips lie
        /// already, it pours, so blood dripping on one spot becomes a pool.
        /// </summary>
        public bool Drip(Vector3 point, MatterSite from, ushort reagent, float litres, IReadOnlyList<MixtureEntry> carried = null)
        {
            Stage();
            AddLitres(reagent, litres);
            for (int i = 0; carried != null && i < carried.Count; i++)
            {
                AddMl(carried[i].Reagent, carried[i].VolumeMl);
            }

            return Land(point, from, FloorLiquidTileHeat.BodyKelvin, asDrip: true);
        }

        /// <summary>
        /// Scoops up to <paramref name="litres"/> of what is still wet on the tile under <paramref name="point"/> into
        /// <paramref name="into"/> (a container's site; the map editor's admin account), in the share it's mixed. Returns what
        /// moved.
        /// </summary>
        public FloorLiquidMix Scoop(Vector3 point, MatterSite into, float litres)
        {
            FloorLiquidMix moved = default;
            if (into.IsNone || !TryGetFloor(point, out MatterLedger ledger, out FloorReservoirs floor, out TileCoord tile, out int cell))
            {
                return moved;
            }

            FloorLiquidMix share = floor.Tiles.LooseShare(tile, litres);
            for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
            {
                byte kind = (byte)share.Kinds[slot];
                ushort reagent = FloorLiquidKinds.ReagentOf(kind);
                ReagentDefinition definition = reagent != ReagentRegistry.None ? FloorLiquidKinds.Current?.Reagent(kind) : null;
                if (definition == null || share.Litres[slot] <= 0f)
                {
                    continue;
                }

                float got = ledger.TransferNow(MatterSite.Floor(cell), into, reagent, definition.VolumeMlToMoles(share.Litres[slot] * 1000f));
                moved.TryAdd(kind, definition.MolesToVolumeMl(got) * 0.001f);
            }

            return moved;
        }

        /// <summary>
        /// Takes all the liquid off the tile under <paramref name="point"/> to <paramref name="to"/> (a mop's wipe soaks it
        /// away to the structure; the map editor's to admin). Returns what went.
        /// </summary>
        public FloorLiquidMix TakeAll(Vector3 point, MatterAccount to)
        {
            FloorLiquidMix moved = default;
            if (!TryGetFloor(point, out MatterLedger ledger, out FloorReservoirs floor, out TileCoord tile, out int cell))
            {
                return moved;
            }

            FloorLiquidMix mix = floor.Tiles.MixAt(tile);
            for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
            {
                byte kind = (byte)mix.Kinds[slot];
                ushort reagent = FloorLiquidKinds.ReagentOf(kind);
                ReagentDefinition definition = reagent != ReagentRegistry.None ? FloorLiquidKinds.Current?.Reagent(kind) : null;
                if (definition != null && mix.Litres[slot] > 0f)
                {
                    float got = ledger.TransferNow(MatterSite.Floor(cell), MatterSite.External(to), reagent, ledger.AvailableAt(MatterSite.Floor(cell), reagent));
                    moved.TryAdd(kind, definition.MolesToVolumeMl(got) * 0.001f);
                }
            }

            // What's left under a drop of the dry line goes with the tile.
            floor.Tiles.Take(tile);
            return moved;
        }

        /// <summary>
        /// Wets the tile under <paramref name="point"/> with <paramref name="volumeMl"/> of a mop's mix, as a film drawn along
        /// <paramref name="yaw"/>; false where there is no floor (the mop keeps it).
        /// </summary>
        public bool Film(Vector3 point, float yaw, SubstanceContainer mop, float volumeMl, float metres, float strength)
        {
            if (mop == null || mop.LedgerSlot < 0 || mop.CurrentVolumeMl <= 0f
                || !TryGetFloor(point, out MatterLedger ledger, out FloorReservoirs floor, out _, out int cell))
            {
                return false;
            }

            volumeMl = Mathf.Min(volumeMl, mop.CurrentVolumeMl);
            float share = volumeMl / mop.CurrentVolumeMl;
            Stage();
            IReadOnlyList<MixtureEntry> entries = mop.Entries;
            for (int i = 0; i < entries.Count; i++)
            {
                AddMl(entries[i].Reagent, entries[i].VolumeMl * share);
            }

            floor.OpenInbox(cell);
            for (int i = 0; i < _reagents.Count; i++)
            {
                ledger.TransferNow(mop.Site, MatterSite.Floor(cell), _reagents[i], _moles[i]);
            }

            FloorLiquidMix mix = floor.CloseInbox(out _);
            return mix.Total > 0f && _liquids.ServerMark(point, yaw, FloorMarkShape.Film, metres, strength, mix, volumeMl);
        }

        /// <summary>The floor's sites, bound to the server's ledger; null before the map and atmos are up.</summary>
        internal FloorReservoirs Reservoirs => TryGetFloor(out MatterLedger _, out FloorReservoirs floor) ? floor : null;

        /// <summary>
        /// Takes the floor off the ledger and out of the exchange, before its tiles are disposed: matter keeps ticking when the
        /// liquids' server stops first. The next move binds it again.
        /// </summary>
        internal void Unbind()
        {
            if (_postingOn != null)
            {
                _postingOn.ExchangePosting -= PostAirHeat;
                if (ReferenceEquals(_postingOn.CellFloor, this))
                {
                    _postingOn.CellFloor = null;
                }

                _postingOn = null;
            }

            if (_reservoirs != null)
            {
                _boundTo?.Unbind(_reservoirs);
            }

            _reservoirs = null;
            _boundTo = null;
        }

        // Moves the staged reagents from a site into the tile's inbox, then lays what came as a pool or a mark.
        private bool Land(Vector3 point, MatterSite from, float kelvin, bool asDrip)
        {
            if (!TryGetFloor(point, out MatterLedger ledger, out FloorReservoirs floor, out TileCoord tile, out int cell)
                || !floor.Tiles.HasFloor(tile))
            {
                return false;
            }

            if (from.IsExternal && float.IsNaN(kelvin))
            {
                kelvin = floor.Tiles.AirKelvinAt(cell);
            }

            floor.OpenInbox(cell);
            for (int i = 0; i < _reagents.Count; i++)
            {
                ledger.TransferNow(from, MatterSite.Floor(cell), _reagents[i], _moles[i], from.IsExternal ? kelvin : 0f);
            }

            FloorLiquidMix mix = floor.CloseInbox(out float arrived);
            if (mix.Total <= 0f)
            {
                return false;
            }

            bool pools = !asDrip || floor.Tiles.LitresAt(tile) > 0f || _liquids.DripsOn(tile) >= MostDripsOnTile;
            if (pools && mix.Total >= FloorLiquidTiles.DryLitres && _liquids.ServerPourMix(point, mix, arrived))
            {
                return true;
            }

            if (asDrip)
            {
                // As wide as its litres cover, drops flung past the rim included.
                FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
                FloorLiquidKinds kinds = FloorLiquidKinds.Current;
                float across = FloorLiquidMound.Reach(catalog, mix.Total, kinds.TraitsOf(mix.Main).Thickness) * 2f * catalog.DripSpread;
                if (_liquids.ServerMark(point, Random.Range(0f, 360f), FloorMarkShape.Drip, across, 1f, mix))
                {
                    return true;
                }
            }

            // Where it can't lie as it fell, it lies at the tile's middle.
            return floor.Tiles.PourAt(cell, mix, arrived);
        }

        // A container's gases go to the air over the floor it was poured on.
        private void ReleaseGases(Vector3 point, MatterSite from)
        {
            if (!TryGetFloor(point, out MatterLedger ledger, out _, out _, out int cell) || !SubSystems.TryGet(out SubstancesSubSystem substances)
                || substances.CellAir == null || !substances.CellAir.TryGetSite(point, out MatterSite air))
            {
                return;
            }

            for (int i = 0; i < _gases.Count; i++)
            {
                ledger.TransferNow(from, air, _gases[i], _gasMoles[i]);
            }
        }

        private readonly List<ushort> _gases = new();
        private readonly List<float> _gasMoles = new();

        private void Stage()
        {
            _reagents.Clear();
            _moles.Clear();
            _gases.Clear();
            _gasMoles.Clear();
        }

        private void AddLitres(ushort reagent, float litres) => AddMl(reagent, litres * 1000f);

        // Stages mL of a reagent: a floor liquid for the tile, a gas for the air.
        private void AddMl(ushort reagent, float volumeMl)
        {
            ReagentDefinition definition = SubstancesSubSystem.CurrentRegistry?.Get(reagent);
            FloorLiquidKinds kinds = FloorLiquidKinds.Current;
            if (definition == null || kinds == null || volumeMl <= 0f)
            {
                return;
            }

            float moles = definition.VolumeMlToMoles(volumeMl);
            if (kinds.TryGetKind(reagent, out _))
            {
                _reagents.Add(reagent);
                _moles.Add(moles);
            }
            else if (definition.HasGasForm)
            {
                _gases.Add(reagent);
                _gasMoles.Add(moles);
            }
        }

        /// <summary>The floor site under <paramref name="world"/> where liquid can lie: where the air condenses (Decision 70).</summary>
        public bool TryGetSite(Vector3 world, out MatterSite site)
        {
            site = default;
            if (!TryGetFloor(world, out _, out FloorReservoirs floor, out _, out int cell) || !floor.Tiles.HasFloorAt(cell))
            {
                return false;
            }

            site = MatterSite.Floor(cell);
            return true;
        }

        // The exchange stage: every wet tile trades heat with its air (Decision 77).
        private void PostAirHeat(MatterLedger ledger)
        {
            if (_reservoirs != null && ReferenceEquals(ledger, _boundTo))
            {
                FloorLiquidAirLink.Post(ledger, _reservoirs.Tiles, CellAir(), MatterTick.Seconds);
            }
        }

        private static ICellAir CellAir() => SubSystems.TryGet(out SubstancesSubSystem substances) ? substances.CellAir : null;

        private bool TryGetFloor(Vector3 point, out MatterLedger ledger, out FloorReservoirs floor, out TileCoord tile, out int cell)
        {
            tile = default;
            cell = -1;
            if (!TryGetFloor(out ledger, out floor) || !SubSystems.TryGet(out TileSubSystem tileSystem) || tileSystem.QueryService == null)
            {
                return false;
            }

            tile = tileSystem.QueryService.WorldToTile(point);
            return floor.Tiles.TryCellOf(tile, out cell);
        }

        private bool TryGetFloor(out MatterLedger ledger, out FloorReservoirs floor)
        {
            floor = null;
            ledger = SubSystems.TryGet(out SubstancesSubSystem substances) ? substances.Ledger : null;
            FloorLiquidTiles tiles = _liquids.ServerTiles;
            FloorLiquidKinds kinds = FloorLiquidKinds.Current;
            if (ledger == null || tiles == null || kinds == null)
            {
                return false;
            }

            if (_reservoirs == null || !ReferenceEquals(_reservoirs.Tiles, tiles))
            {
                _reservoirs = new FloorReservoirs(tiles, kinds);
                _boundTo = null;
            }

            if (!ReferenceEquals(ledger, _boundTo))
            {
                ledger.Bind(MatterSiteKind.Floor, _reservoirs);
                tiles.Losses = new FloorLiquidLedgerLosses(ledger, _reservoirs, kinds, CellAir,
                    () => SubSystems.TryGet(out SubstancesSubSystem now) ? now.Table : null);
                if (SubSystems.TryGet(out SubstancesSubSystem owner))
                {
                    owner.CellFloor = this;
                    if (!ReferenceEquals(_postingOn, owner))
                    {
                        if (_postingOn != null)
                        {
                            _postingOn.ExchangePosting -= PostAirHeat;
                        }

                        owner.ExchangePosting += PostAirHeat;
                        _postingOn = owner;
                    }
                }

                _boundTo = ledger;
            }

            floor = _reservoirs;
            return true;
        }
    }
}
