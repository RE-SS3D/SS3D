using SS3D.Data.Persistence;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Tile.MapImport.Dmm;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile.MapImport
{
    /// <summary>Turns a /tg/ disposal pipe into the SS3D piece that is open the same ways.</summary>
    public static class MapImportDisposalResolver
    {
        public const string Pipe = "DisposalPipes";
        public const string Junction = "DisposalJunction";
        public const string JunctionFlipped = "DisposalJunctionFlipped";
        public const string YJunction = "DisposalYJunction";
        public const string Sorting = "DisposalSorting";
        public const string SortingFlipped = "DisposalSortingFlipped";
        public const string Rotator = "DisposalRotator";
        public const string RotatorFlipped = "DisposalRotatorFlipped";
        public const string Trunk = "DisposalTrunk";

        /// <summary>/tg/ names a mail sorter's destinations with markers on its tile, under this path.</summary>
        private const string MailSortingHelpers = "/obj/effect/mapping_helpers/mail_sorting/";

        // /tg/ modules/mapping/mail_sorting_helpers.dm, by the path under the one above.
        private static readonly Dictionary<string, DisposalDestination> MailSorting = new(StringComparer.Ordinal)
        {
            { "supply/disposals", DisposalDestination.Disposals },
            { "supply/cargo_bay", DisposalDestination.CargoBay },
            { "supply/qm_office", DisposalDestination.QmOffice },
            { "engineering/general", DisposalDestination.Engineering },
            { "engineering/ce_office", DisposalDestination.CeOffice },
            { "engineering/atmospherics", DisposalDestination.Atmospherics },
            { "security/general", DisposalDestination.Security },
            { "security/hos_office", DisposalDestination.HosOffice },
            { "security/detectives_office", DisposalDestination.DetectivesOffice },
            { "medbay/general", DisposalDestination.Medbay },
            { "medbay/cmo_office", DisposalDestination.CmoOffice },
            { "medbay/chemistry", DisposalDestination.Chemistry },
            { "medbay/virology", DisposalDestination.Virology },
            { "science/research", DisposalDestination.Research },
            { "science/rd_office", DisposalDestination.RdOffice },
            { "science/robotics", DisposalDestination.Robotics },
            { "science/genetics", DisposalDestination.Genetics },
            { "science/experimentor_lab", DisposalDestination.ExperimentorLab },
            { "science/ordnance", DisposalDestination.Ordnance },
            { "science/xenobiology", DisposalDestination.Xenobiology },
            { "service/hop_office", DisposalDestination.HopOffice },
            { "service/library", DisposalDestination.Library },
            { "service/chapel", DisposalDestination.Chapel },
            { "service/theater", DisposalDestination.Theatre },
            { "service/bar", DisposalDestination.Bar },
            { "service/kitchen", DisposalDestination.Kitchen },
            { "service/hydroponics", DisposalDestination.Hydroponics },
            { "service/janitor_closet", DisposalDestination.JanitorCloset },
            { "service/dormitories", DisposalDestination.Dormitories },
            { "service/law_office", DisposalDestination.LawOffice },
        };

        /// <summary>/tg/'s unit that comes with a destination tagger hanging on it.</summary>
        private const string TaggerUnit = "/obj/machinery/disposal/bin/tagger";

        /// <summary>The setup of a unit placed for <paramref name="path"/>: its hung tagger, or null.</summary>
        public static IReadOnlyList<SavedSetupEntry> UnitSetup(string path) =>
            path != null && path.StartsWith(TaggerUnit, StringComparison.Ordinal)
                ? new[]
                {
                    new SavedSetupEntry("container:TaggerMount", JsonUtility.ToJson(new ContainerContentsSetup.SavedContents
                    {
                        items = new[] { new ContainerContentsSetup.SavedContainedItem { itemName = "DestinationTagger", count = 1 } },
                    })),
                }
                : null;

        /// <summary>Whether <paramref name="path"/> is one of /tg/'s mail sorting markers, which only a pipe reads.</summary>
        public static bool IsMailSortingHelper(string path) =>
            path != null && path.StartsWith(MailSortingHelpers, StringComparison.Ordinal);

        /// <summary>
        /// <paramref name="soName"/> is what the type table chose; a table that chose something else keeps it.
        /// <paramref name="helpers"/> are the mail sorting markers on the pipe's tile.
        /// </summary>
        public static MapImportPlacement Resolve(string soName, DmmAtom atom, IReadOnlyList<string> helpers = null)
        {
            MapImportPlacement placement = new() { SoName = soName, Direction = Direction.North };
            if (soName != Pipe || atom?.Path == null)
                return placement;

            string path = atom.Path;
            Direction direction = MapImportDirection.Resolve(atom);
            if (Has(path, "/junction") || Has(path, "/sorting"))
            {
                placement.Direction = direction;
                bool flipped = Has(path, "/flip");
                if (Has(path, "/sorting"))
                    placement.SoName = flipped ? SortingFlipped : Sorting;
                else
                    placement.SoName = Has(path, "/yjunction") ? YJunction : flipped ? JunctionFlipped : Junction;

                if (Has(path, "/sorting/wrap"))
                    placement.Setup = PipeSetup("{\"sorts\":1}");
                else if (Has(path, "/sorting"))
                {
                    long sorts = Sorts(atom, helpers);
                    if (sorts != 0)
                        placement.Setup = PipeSetup("{\"sorts\":" + sorts + "}");
                }

                return placement;
            }

            if (Has(path, "/rotator"))
            {
                placement.Direction = direction;
                placement.SoName = Has(path, "/flip") ? RotatorFlipped : Rotator;
                return placement;
            }

            // A trunk points at the one pipe it serves.
            if (Has(path, "/trunk"))
            {
                placement.Direction = direction;
                placement.SoName = Trunk;
                return placement;
            }

            byte ends = Ends(direction);
            placement.Direction = DisposalPipeRouting.First(ends, Direction.North);
            placement.Setup = PipeSetup("{\"ends\":" + ends + "}");
            return placement;
        }

        /// <summary>A mail sorter's destinations: its own <c>sortType</c> ("2" or "1;2") and the markers on its tile.</summary>
        private static long Sorts(DmmAtom atom, IReadOnlyList<string> helpers)
        {
            long sorts = 0;
            if (atom.Vars.TryGetValue("sortType", out string own))
            {
                foreach (string part in own.Trim().Trim('"').Split(';'))
                {
                    if (int.TryParse(part, out int type) && type > 0 && type < DisposalDestinations.Count)
                        sorts |= DisposalDestinations.Bit((DisposalDestination)type);
                }
            }

            for (int i = 0; helpers != null && i < helpers.Count; i++)
            {
                if (IsMailSortingHelper(helpers[i])
                    && MailSorting.TryGetValue(helpers[i].Substring(MailSortingHelpers.Length), out DisposalDestination destination))
                {
                    sorts |= DisposalDestinations.Bit(destination);
                }
            }

            return sorts;
        }

        /// <summary>A BYOND diagonal is a bend between its two ways; a cardinal is a straight along it.</summary>
        private static byte Ends(Direction direction)
        {
            (Direction first, Direction second) = direction switch
            {
                Direction.NorthEast => (Direction.North, Direction.East),
                Direction.SouthEast => (Direction.South, Direction.East),
                Direction.SouthWest => (Direction.South, Direction.West),
                Direction.NorthWest => (Direction.North, Direction.West),
                _ => (direction, TileHelper.GetOpposite(direction)),
            };
            return (byte)(DisposalPipeRouting.Bit(first) | DisposalPipeRouting.Bit(second));
        }

        private static IReadOnlyList<SavedSetupEntry> PipeSetup(string json) =>
            new[] { new SavedSetupEntry("disposal.pipe", json) };

        private static bool Has(string path, string part) => path.Contains(part, StringComparison.Ordinal);
    }
}
