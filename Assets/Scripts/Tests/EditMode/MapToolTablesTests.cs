using System.IO;
using NUnit.Framework;
using SS3D.Systems.Tile;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The map tools' tables (Tools/maps) are generated from the assets and <c>SchemaHistory</c>: the committed files
    /// must equal what SS3D/Maps/Regenerate Map Tool Tables writes now.
    /// </summary>
    public sealed class MapToolTablesTests
    {
        [Test]
        public void AssetLayers_MatchesRegeneration() =>
            AssertCurrent(MapToolTables.AssetLayersPath, MapToolTables.BuildAssetLayers());

        [Test]
        public void SchemaFields_MatchesRegeneration() =>
            AssertCurrent(MapToolTables.SchemaFieldsPath, MapToolTables.BuildSchemaFields());

        private static void AssertCurrent(string path, string generated)
        {
            string committed = File.ReadAllText(Path.Combine(MapToolTables.ProjectRoot, path)).Replace("\r\n", "\n");
            Assert.AreEqual(generated, committed, $"{path} is stale: run SS3D/Maps/Regenerate Map Tool Tables and commit it.");
        }
    }
}
