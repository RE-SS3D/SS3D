using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SS3D.Analyzers
{
    /// <summary>
    /// SS3D0017: a static dictionary keyed by a grid cell (<c>Vector2Int</c>, <c>Vector3Int</c> or <c>TileCoord</c>), or a
    /// static set of bare cells, in SS3D runtime code. A bare cell doesn't say which map it is on, so a second map's cell
    /// would be the same entry; <c>CellMap&lt;T&gt;</c> is the one registry of tiles (TECH_DEBT §1.39). A key that is a tuple
    /// holding a cell counts too. Accepted: a set of <c>TileCoord</c>, and a field marked <c>[NotTileKeyed("why")]</c>, whose
    /// grid isn't tiles. Missed: a static object that holds such a dictionary, and cells packed into a number.
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class StaticCellKeyAnalyzer : DiagnosticAnalyzer
    {
        private static readonly ImmutableHashSet<string> Dictionaries = ImmutableHashSet.Create(
            "Dictionary", "IDictionary", "IReadOnlyDictionary", "SortedDictionary", "SortedList", "ConcurrentDictionary");

        private static readonly ImmutableHashSet<string> Sets = ImmutableHashSet.Create("HashSet", "ISet", "SortedSet");

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Descriptors.StaticCellKey);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterSymbolAction(AnalyzeField, SymbolKind.Field);
            context.RegisterSymbolAction(AnalyzeProperty, SymbolKind.Property);
        }

        private static void AnalyzeField(SymbolAnalysisContext context)
        {
            var field = (IFieldSymbol)context.Symbol;
            if (field.IsStatic && !field.IsImplicitlyDeclared)
            {
                Check(context, field, field.Type);
            }
        }

        /// <summary>A static auto-property holds a dictionary as a field does; one with a body only reads it.</summary>
        private static void AnalyzeProperty(SymbolAnalysisContext context)
        {
            var property = (IPropertySymbol)context.Symbol;
            if (property.IsStatic && property.DeclaringSyntaxReferences.Any(r => r.GetSyntax(context.CancellationToken)
                is PropertyDeclarationSyntax { AccessorList: { } accessors }
                && accessors.Accessors.All(a => a.Body == null && a.ExpressionBody == null)))
            {
                Check(context, property, property.Type);
            }
        }

        private static void Check(SymbolAnalysisContext context, ISymbol declared, ITypeSymbol type)
        {
            Location location = declared.Locations.FirstOrDefault(l => l.IsInSource);
            if (!(type is INamedTypeSymbol { IsGenericType: true } named) || location == null
                || !Scope.IsRuntime(context.Compilation, location.SourceTree))
            {
                return;
            }

            ITypeSymbol key = named.TypeArguments[0];
            string use = Dictionaries.Contains(named.Name) && (IsBareCell(key) || IsTileCoord(key)) ? "CellMap<T>"
                : Sets.Contains(named.Name) && IsBareCell(key) ? "HashSet<TileCoord>"
                : null;
            if (use == null || declared.GetAttributes().Any(a => a.AttributeClass is { Name: "NotTileKeyedAttribute" } marker
                && marker.ContainingNamespace?.ToDisplayString() == "SS3D.Attributes"))
            {
                return;
            }

            context.ReportDiagnostic(Diagnostic.Create(Descriptors.StaticCellKey, location,
                $"{declared.ContainingType?.Name}.{declared.Name}", key.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat), use));
        }

        private static bool IsBareCell(ITypeSymbol key) =>
            Holds(key, t => (t.Name == "Vector2Int" || t.Name == "Vector3Int") && t.ContainingNamespace?.ToDisplayString() == "UnityEngine");

        private static bool IsTileCoord(ITypeSymbol key) =>
            Holds(key, t => t.Name == "TileCoord" && t.ContainingNamespace?.ToDisplayString() == "SS3D.Systems.Tile");

        private static bool Holds(ITypeSymbol key, System.Func<ITypeSymbol, bool> isCell) =>
            isCell(key) || (key is INamedTypeSymbol { IsTupleType: true } tuple && tuple.TupleElements.Any(e => Holds(e.Type, isCell)));
    }
}
