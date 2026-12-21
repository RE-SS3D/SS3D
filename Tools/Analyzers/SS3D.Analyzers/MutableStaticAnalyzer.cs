using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SS3D.Analyzers
{
    /// <summary>
    /// SS3D0013: no new mutable static state in SS3D runtime code: a static field that is neither <c>const</c> nor
    /// <c>readonly</c>, a static auto-property with a setter, or a static field-like event. Static state outlives the
    /// session: it is how a round's leftovers reached the next one (TECH_DEBT §1.34, contributor-scale debt E2). A static
    /// that declares its lifetime (<c>[ProcessScoped]</c>, <c>[SessionScoped]</c>, <c>[RoundScoped]</c>; E-20) is accepted:
    /// <c>SessionScope</c> resets it, or review accepts it as process-wide. Existing undeclared sites are grandfathered with a
    /// file-wide suppression, under a ratchet that only falls.
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class MutableStaticAnalyzer : DiagnosticAnalyzer
    {
        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Descriptors.MutableStatic);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterSymbolAction(AnalyzeField, SymbolKind.Field);
            context.RegisterSymbolAction(AnalyzeEvent, SymbolKind.Event);
            context.RegisterSymbolAction(AnalyzeProperty, SymbolKind.Property);
        }

        private static void AnalyzeField(SymbolAnalysisContext context)
        {
            var field = (IFieldSymbol)context.Symbol;
            if (!field.IsStatic || field.IsConst || field.IsReadOnly)
            {
                return;
            }

            // An auto-property's backing field is reported on the property (AnalyzeProperty).
            if (!field.IsImplicitlyDeclared)
            {
                Report(context, field, "field");
            }
        }

        /// <summary>A static auto-property with a setter (<c>Instance { get; private set; }</c>) is a mutable static field.</summary>
        private static void AnalyzeProperty(SymbolAnalysisContext context)
        {
            var property = (IPropertySymbol)context.Symbol;
            if (!property.IsStatic || property.SetMethod == null)
            {
                return;
            }

            foreach (SyntaxReference reference in property.DeclaringSyntaxReferences)
            {
                if (reference.GetSyntax(context.CancellationToken) is PropertyDeclarationSyntax { AccessorList: { } accessors }
                    && accessors.Accessors.All(a => a.Body == null && a.ExpressionBody == null))
                {
                    Report(context, property, "property");
                    return;
                }
            }
        }

        private static void AnalyzeEvent(SymbolAnalysisContext context)
        {
            var evt = (IEventSymbol)context.Symbol;
            if (evt.IsStatic && evt.DeclaringSyntaxReferences.Any(r => r.GetSyntax(context.CancellationToken) is VariableDeclaratorSyntax))
            {
                Report(context, evt, "event");
            }
        }

        private static void Report(SymbolAnalysisContext context, ISymbol symbol, string kind)
        {
            Location location = symbol.Locations.FirstOrDefault(l => l.IsInSource);
            if (location == null || !Scope.IsRuntime(context.Compilation, location.SourceTree) || ScopeDeclaration.Declares(symbol))
            {
                return;
            }

            context.ReportDiagnostic(Diagnostic.Create(Descriptors.MutableStatic, location, kind, $"{symbol.ContainingType?.Name}.{symbol.Name}"));
        }
    }
}
