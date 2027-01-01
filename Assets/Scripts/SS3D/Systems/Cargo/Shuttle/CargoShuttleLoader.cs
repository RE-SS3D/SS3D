using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Cargo.Mail;
using SS3D.Systems.Evacuation;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using UnityEngine;
using Random = UnityEngine.Random;

namespace SS3D.Systems.Cargo.Shuttle
{
    /// <summary>
    /// Server: stands what was bought aboard the shuttle (cargo.md §2, /tg/ <c>docking_port/mobile/supply/proc/buy</c>): a crate
    /// for each order, then a case or crate for each buyer's goodies, then the mail crate, each on a free tile of the deck picked at random.
    /// </summary>
    internal sealed class CargoShuttleLoader
    {
        /// <summary>A supply crate's places, one for each thing in it.</summary>
        private const int CrateHolds = 24;

        private readonly TileMap _hull;
        private readonly ObjectAssetReference _crate;
        private readonly Vector3[] _deck;

        private readonly List<CargoOrder[]> _waiting = new();
        private readonly List<CargoOrder> _loaded = new();

        /// <summary>What CentCom sends on a loan: each is given a free tile to put itself on.</summary>
        private readonly Queue<Action<Vector3>> _sent = new();

        /// <summary>The MULEbots and the crates they come with. Creatures don't ride a shuttle, so they step out once it is docked.</summary>
        private readonly List<(string Creature, SupplyCrate Crate)> _creatures = new();

        /// <summary>Who hasn't had any of this trip's mail yet.</summary>
        private List<MailAddressee> _addressees = new();
        private AttachedContainer _mailCrate;
        private int _letters;

        public CargoShuttleLoader(TileMap hull, TileGroup template, ObjectAssetReference crate)
        {
            _hull = hull;
            _crate = crate;
            _deck = template.cells.Where(cell => cell.kind == TileGroupCellKind.Floor).Select(cell => new Vector3(cell.cell.x, 0f, cell.cell.y)).ToArray();
        }

        /// <summary>How many more containers fit.</summary>
        public int Room => Mathf.Max(0, FreeTiles().Count - _waiting.Count);

        public void Add(IReadOnlyList<CargoOrder> shipped, SupplyCatalog catalog)
        {
            _waiting.AddRange(shipped.Where(order => !order.IsGoody).Select(order => new[] { order }));
            foreach (IGrouping<uint, CargoOrder> buyer in shipped.Where(order => order.IsGoody).GroupBy(order => order.OrderedByRecord))
            {
                List<CargoOrder> box = new();
                int things = 0;
                foreach (CargoOrder order in buyer)
                {
                    int more = PackOf(order, catalog)?.Contents.Count ?? 0;
                    if (box.Count > 0 && things + more > CrateHolds)
                    {
                        _waiting.Add(box.ToArray());
                        box.Clear();
                        things = 0;
                    }

                    box.Add(order);
                    things += more;
                }

                _waiting.Add(box.ToArray());
            }
        }

        public void Add(IEnumerable<Action<Vector3>> sent)
        {
            foreach (Action<Vector3> thing in sent)
            {
                _sent.Enqueue(thing);
            }
        }

        /// <summary>Takes the mail that is waiting along, once the orders are loaded. Without room for its crate it waits for the next trip.</summary>
        public void AddMail(MailRoom mail)
        {
            if (Room > 0)
            {
                _letters = mail.Take(CrateHolds);
                _mailCrate = null;
            }
        }

        /// <summary>Loads the next container: one at a time, so a big shipment doesn't stall the server. One there is no room for waits.</summary>
        public void ServerStep(SupplyCatalog catalog)
        {
            if (PeerGuard.RefuseOnClient(this)) return;
            if (_sent.Count > 0)
            {
                List<Vector3> open = FreeTiles();
                if (open.Count > 0)
                {
                    _sent.Dequeue()(open[Random.Range(0, open.Count)]);
                }

                return;
            }

            if (_waiting.Count == 0)
            {
                ServerStepMail();
                return;
            }

            if (catalog == null)
            {
                return;
            }

            CargoOrder[] next = _waiting[0];
            List<SupplyPack> packs = next.Select(order => PackOf(order, catalog)).ToList();
            List<Vector3> free = FreeTiles();
            if (free.Count == 0)
            {
                return;
            }

            _waiting.RemoveAt(0);
            if (packs.Contains(null) || !TryLoad(next, packs, free[Random.Range(0, free.Count)]))
            {
                Debug.LogError($"Cargo order #{next[0].Id} ({next[0].PackName}) could not be loaded");
                return;
            }

            _loaded.AddRange(next);
        }

        /// <summary>It is docked: what is aboard is delivered, and the creatures step out.</summary>
        public void ServerDeliver(CargoLedger ledger, int roundSeconds)
        {
            if (PeerGuard.RefuseOnClient(this)) return;
            foreach (CargoOrder order in _loaded)
            {
                ledger.MarkDelivered(order, roundSeconds);
            }

            _loaded.Clear();
            foreach ((string creature, SupplyCrate crate) in _creatures)
            {
                if (crate == null || !SupplyCrateSpawner.ServerSpawnBeside(creature, crate))
                {
                    Debug.LogWarning($"Cargo shuttle: no {creature} came with its crate");
                }
            }

            _creatures.Clear();
        }

        /// <summary>The mail crate first, then a letter at a time.</summary>
        private void ServerStepMail()
        {
            if (_letters == 0)
            {
                return;
            }

            if (_mailCrate == null)
            {
                List<Vector3> free = FreeTiles();
                SupplyCrate crate = free.Count > 0 ? SupplyCrateSpawner.ServerStand(_crate, _hull, free[Random.Range(0, free.Count)]) : null;
                if (crate == null)
                {
                    _letters = 0;
                    return;
                }

                _mailCrate = crate.ServerMakeMailCrate();
                _addressees = MailAddressee.Living();
                return;
            }

            _letters = MailPost.ServerPost(_mailCrate, _addressees) != null ? _letters - 1 : 0;
        }

        private static SupplyPack PackOf(CargoOrder order, SupplyCatalog catalog) =>
            order.IsSheets ? SupplyPack.OfSheets(order) : catalog.At(catalog.IndexOf(order.PackId));

        private bool TryLoad(CargoOrder[] orders, List<SupplyPack> packs, Vector3 tile)
        {
            bool isGoody = orders[0].IsGoody;
            SupplyPack pack = isGoody ? SupplyPack.Together(packs) : packs[0];
            CrateShipment shipment = isGoody ? CrateShipment.OfGoodies(orders) : CrateShipment.Of(orders[0]);
            if (isGoody && orders.Length <= CargoLedger.FreeGoodies)
            {
                OrderCase box = SupplyCrateSpawner.ServerLayCase(_hull, tile);
                if (box != null)
                {
                    box.ServerPack(pack, shipment);
                }

                return box != null;
            }

            SupplyCrate crate = SupplyCrateSpawner.ServerStand(_crate, _hull, tile);
            if (crate == null)
            {
                return false;
            }

            crate.ServerPack(pack, shipment);
            if (pack.Creature.Length > 0)
            {
                _creatures.Add((pack.Creature, crate));
            }

            return true;
        }

        private List<Vector3> FreeTiles()
        {
            HashSet<TileCoord> taken = LooseThings.FurnitureOn(_hull);
            return _deck.Where(tile => !taken.Contains(TileCoord.At(tile, _hull.MapId)) && SupplyCrateSpawner.IsFree(_crate, _hull, tile)).ToList();
        }
    }
}
