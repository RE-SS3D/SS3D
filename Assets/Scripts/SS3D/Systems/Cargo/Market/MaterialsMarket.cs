using System;
using System.Collections.Generic;

namespace SS3D.Systems.Cargo.Market
{
    /// <summary>Where a price is heading (/tg/ <c>MARKET_TREND_*</c>).</summary>
    public enum MarketTrend : byte
    {
        Down = 0,
        Stable = 1,
        Up = 2,
    }

    /// <summary>A material on the market: what a sheet costs now, and how many there are.</summary>
    public sealed class MarketGood
    {
        internal MarketGood(ExportRow row) => Row = row;

        /// <summary>Its line of the price table, with the price and stock it starts from.</summary>
        public ExportRow Row { get; }

        public int Price { get; internal set; }

        public int Stock { get; internal set; }

        public MarketTrend Trend { get; internal set; }

        /// <summary>How many more updates the trend lasts.</summary>
        internal int TrendLeft { get; set; }

        /// <summary>Updates until an embargo ends; 0 without one.</summary>
        internal int LockedFor { get; set; }

        internal MarketGood Copy() => new(Row) { Price = Price, Stock = Stock, Trend = Trend, TrendLeft = TrendLeft, LockedFor = LockedFor };
    }

    /// <summary>
    /// The galactic materials market (cargo.md §7b, /tg/ <c>subsystem/stock_market</c>): once a minute the price and stock of every
    /// traded sheet move with its trend, and now and then something happens to one. Sheets that are bought make the rest dearer, and
    /// sheets that are sold cheaper. Plain C# so the rules are EditMode-testable; the station's is <see cref="ExportMarket.Materials"/>.
    /// </summary>
    public sealed class MaterialsMarket
    {
        /// <summary>/tg/ <c>SSstock_market.wait</c>.</summary>
        public const int UpdateSeconds = 60;

        private const double EventChance = 0.08;

        private const int MostNews = 12;

        private static readonly string[] Companies =
        {
            "Nakamura Engineering", "Robust Industries, LLC", "MODular Solutions", "SolGov", "Australicus Industrial Mining",
            "Nanotrasen-DeForest Corporation", "Aussec Armory", "Dreamland Robotics",
        };

        private readonly Random _dice;
        private readonly List<MarketGood> _goods = new();
        private readonly List<(int RoundSeconds, string Text)> _news = new();
        private int _nextUpdate;

        public MaterialsMarket(Random dice = null) => _dice = dice ?? new Random();

        private enum Event
        {
            Reset,
            Boost,
            Drop,
            Hotcakes,
            Lockdown,
        }

        public bool IsOpen { get; private set; }

        public IReadOnlyList<MarketGood> Goods => _goods;

        /// <summary>What happened on it, the newest first.</summary>
        public IReadOnlyList<(int RoundSeconds, string Text)> News => _news;

        /// <summary>Grows with every change, so that a screen knows when to look again.</summary>
        public int Revision { get; private set; }

        /// <summary>Starts a round's trade in those of <paramref name="rows"/> that are traded, at their own prices with about their own stock.</summary>
        public void Open(IReadOnlyList<ExportRow> rows, int roundSeconds)
        {
            Close();
            IsOpen = true;
            _nextUpdate = roundSeconds + UpdateSeconds;
            foreach (ExportRow row in rows)
            {
                if (row.IsTraded)
                {
                    _goods.Add(new MarketGood(row)
                    {
                        Price = Base(row),
                        Stock = row.Stock + _dice.Next(-row.Stock / 2, (row.Stock / 2) + 1),
                        Trend = (MarketTrend)_dice.Next(3),
                        TrendLeft = NewTrendLife(),
                    });
                }
            }
        }

        public void Close()
        {
            IsOpen = false;
            _goods.Clear();
            _news.Clear();
            Revision++;
        }

        public int SecondsToUpdate(int roundSeconds) => Math.Max(0, _nextUpdate - roundSeconds);

        /// <summary>Brings the market to this second of the round.</summary>
        public void Tick(int roundSeconds)
        {
            while (IsOpen && roundSeconds >= _nextUpdate)
            {
                foreach (MarketGood good in _goods)
                {
                    Update(good, _nextUpdate);
                }

                _nextUpdate += UpdateSeconds;
                Revision++;
            }
        }

        public MarketGood Find(string rowId) => _goods.Find(good => good.Row.Id == rowId);

        /// <summary>The material traded as the item with this asset id, or null.</summary>
        public MarketGood FindSheet(string assetId) => _goods.Find(good => good.Row.Sheet.Id == assetId);

        /// <summary><paramref name="amount"/> sheets leave for the station. The fewer are left, the dearer they get.</summary>
        public void Bought(MarketGood good, int amount)
        {
            int left = good.Stock - amount;
            SetPrice(good, good.Price + (good.Price * (left > 0 ? (double)amount / left : amount)));
            good.Stock = Math.Max(0, left);
            Revision++;
        }

        /// <summary>The station sold <paramref name="amount"/> of <paramref name="row"/>, if that is traded. The rarer it was, the more the price falls.</summary>
        public void Sold(ExportRow row, int amount)
        {
            if (amount > 0 && Find(row.Id) is { } good)
            {
                SetPrice(good, good.Price - (good.Price * ((double)amount / (amount + good.Stock))));
                SetStock(good, good.Stock + amount);
                Revision++;
            }
        }

        internal MaterialsMarket Copy()
        {
            MaterialsMarket copy = new(_dice) { IsOpen = IsOpen, _nextUpdate = _nextUpdate };
            copy._goods.AddRange(_goods.ConvertAll(good => good.Copy()));
            return copy;
        }

        private static int Base(ExportRow row) => (int)row.Price;

        private static void SetPrice(MarketGood good, double price) =>
            good.Price = (int)Math.Floor(Math.Clamp(price, good.Row.Lowest, good.Row.Highest));

        private static void SetStock(MarketGood good, double stock) => good.Stock = (int)Math.Clamp(stock, 0d, good.Row.Stock * 2d);

        private static string[] Circumstances(Event what) => what switch
        {
            Event.Reset => new string[]
            {
                " was purchased by a private investment firm, resetting the price of ",
                " restructured, resetting the price of ",
                " has been rolled into a larger company, resetting the price of ",
            },
            Event.Boost => new string[]
            {
                " has just released a new product that raised the price of ",
                " discovered a new valuable use for ",
                " has produced a report that raised the price of ",
            },
            Event.Drop => new string[]
            {
                "'s latest product has seen major controversy, and resulted in a price drop for ",
                " has been hit with a major lawsuit, resulting in a price drop for ",
                " has produced a report that lowered the price of ",
            },
            Event.Hotcakes => new string[]
            {
                " has just released a new product that is dominating the market for ",
                " is hitting it big! Dramatically stocking and raising the price of ",
                ", in a surprise move, monopolized supply and has raised the price of ",
            },
            _ => new string[]
            {
                " is being investigated by the Galactic Trade Commission, resulting in a halt of trade for ",
                ", in a stunning move, has been embargoed by TerraGov, resulting in a halt of trade of ",
            },
        };

        private static string Title(Event what) => what switch
        {
            Event.Reset => "Market reset!",
            Event.Boost => "Large boost!",
            Event.Drop => "Large drop!",
            Event.Hotcakes => "Selling like hotcakes!",
            _ => "Lockdown!",
        };

        private int NewTrendLife() => _dice.Next(1, 4);

        private double Gauss(double mean, double spread) =>
            mean + (spread * Math.Sqrt(-2d * Math.Log(1d - _dice.NextDouble())) * Math.Cos(2d * Math.PI * _dice.NextDouble()));

        private void Update(MarketGood good, int roundSeconds)
        {
            if (_dice.NextDouble() < EventChance)
            {
                Happen(good, (Event)_dice.Next(5), roundSeconds);
            }

            // It still moves the way it was going, and turns afterwards.
            MarketTrend trend = good.Trend;
            if (good.TrendLeft == 0)
            {
                good.Trend = NextTrend(good);
                good.TrendLeft = NewTrendLife();
            }
            else
            {
                good.TrendLeft--;
            }

            double step = Gauss(good.Price * 0.3, Base(good.Row) * 0.15);
            double sheets = Gauss(good.Stock * 0.15, good.Stock * 0.15);
            switch (trend)
            {
                case MarketTrend.Up:
                    SetPrice(good, good.Price + Math.Ceiling(step));
                    SetStock(good, good.Stock - sheets);
                    break;
                case MarketTrend.Down:
                    SetPrice(good, good.Price - Math.Ceiling(step));
                    SetStock(good, good.Stock + sheets);
                    break;
                default:
                    SetPrice(good, good.Price + Math.Round(Gauss(0d, Base(good.Row) * 0.01)));
                    SetStock(good, good.Stock + Gauss(0d, good.Stock * 0.5));
                    break;
            }

            if (good.LockedFor > 0)
            {
                good.LockedFor--;
                good.Stock = good.LockedFor > 0 ? 0 : good.Row.Stock;
                good.Price = good.LockedFor > 0 ? good.Price : Base(good.Row);
            }
        }

        /// <summary>The further a price is from where it started, the likelier it turns back.</summary>
        private MarketTrend NextTrend(MarketGood good)
        {
            int start = Base(good.Row);
            bool isLow = good.Price < start;
            int edge = isLow ? good.Row.Lowest : good.Row.Highest;
            double toEdge = Math.Clamp(Math.Abs(good.Price - edge), 1d, 1000d);
            bool turnsBack = _dice.NextDouble() < 1d - (toEdge / Math.Max(1, Math.Abs(start - edge)));
            return !turnsBack ? MarketTrend.Stable : isLow ? MarketTrend.Up : MarketTrend.Down;
        }

        private void Happen(MarketGood good, Event what, int roundSeconds)
        {
            switch (what)
            {
                case Event.Reset:
                    (good.Trend, good.TrendLeft) = (MarketTrend.Stable, 1);
                    good.Price = Base(good.Row);
                    break;
                case Event.Boost:
                    (good.Trend, good.TrendLeft) = (MarketTrend.Up, 4);
                    SetPrice(good, good.Price + Gauss(good.Price, good.Price * 0.15));
                    break;
                case Event.Drop:
                    (good.Trend, good.TrendLeft) = (MarketTrend.Down, 4);
                    SetPrice(good, good.Price - Gauss(good.Price * 1.5, good.Price * 0.15));
                    break;
                case Event.Hotcakes:
                    (good.Trend, good.TrendLeft) = (MarketTrend.Up, 1);
                    good.Price = good.Row.Highest;
                    break;
                case Event.Lockdown:
                    (good.Trend, good.TrendLeft) = (MarketTrend.Down, 2);
                    good.LockedFor = 2;
                    break;
            }

            string[] circumstances = Circumstances(what);
            _news.Insert(0, (roundSeconds, $"{Title(what)} {Companies[_dice.Next(Companies.Length)]}"
                + $"{circumstances[_dice.Next(circumstances.Length)]}{good.Row.MaterialName}."));
            if (_news.Count > MostNews)
            {
                _news.RemoveAt(MostNews);
            }
        }
    }
}
