using System.Collections.Immutable;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SS3D.Analyzers
{
    /// <summary>
    /// SS3D0005: private instance fields are <c>_camelCase</c> unless Unity serializes them by name;
    /// private static fields, private constants and events are PascalCase. A private static field that backs a
    /// property of its PascalCase name (<c>_instance</c> behind <c>Instance</c>) may stay <c>_camelCase</c>.
    /// Protected and public fields are out of scope.
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class NamingAnalyzer : DiagnosticAnalyzer
    {
        private static readonly Regex UnderscoreCamel = new("^_[a-z][A-Za-z0-9]*$", RegexOptions.CultureInvariant);
        private static readonly Regex Pascal = new("^[A-Z][A-Za-z0-9]*$", RegexOptions.CultureInvariant);

        private static readonly ImmutableHashSet<string> SerializedByName = ImmutableHashSet.Create(
            "UnityEngine.SerializeField", "UnityEngine.SerializeReference");

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
            ImmutableArray.Create(Descriptors.Naming);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterSymbolAction(AnalyzeField, SymbolKind.Field);
            context.RegisterSymbolAction(AnalyzeEvent, SymbolKind.Event);
        }

        private static void AnalyzeField(SymbolAnalysisContext context)
        {
            var field = (IFieldSymbol)context.Symbol;
            if (!InScope(field))
            {
                return;
            }

            if (field.IsImplicitlyDeclared || field.DeclaredAccessibility != Accessibility.Private
                || field.ContainingType.TypeKind == TypeKind.Enum)
            {
                return;
            }

            // A field-like event's backing field is reported as the event.
            if (field.AssociatedSymbol != null)
            {
                return;
            }

            if (field.IsConst)
            {
                Check(context, field, "Private constant", Pascal, "PascalCase");
            }
            else if (field.IsStatic)
            {
                if (!BacksProperty(field))
                {
                    Check(context, field, "Private static field", Pascal, "PascalCase");
                }
            }
            else if (!IsSerializedByName(field))
            {
                Check(context, field, "Private field", UnderscoreCamel, "_camelCase");
            }
        }

        private static void AnalyzeEvent(SymbolAnalysisContext context)
        {
            var e = (IEventSymbol)context.Symbol;
            if (!InScope(e))
            {
                return;
            }

            if (e.IsImplicitlyDeclared || e.IsOverride || !e.ExplicitInterfaceImplementations.IsEmpty)
            {
                return;
            }

            Check(context, e, "Event", Pascal, "PascalCase");
        }

        private static bool InScope(ISymbol symbol) =>
            symbol.Locations.Length > 0 && symbol.Locations[0].IsInSource && Scope.IsSS3D(symbol.Locations[0].SourceTree);

        private static bool BacksProperty(IFieldSymbol field)
        {
            if (!UnderscoreCamel.IsMatch(field.Name))
            {
                return false;
            }

            string property = char.ToUpperInvariant(field.Name[1]) + field.Name.Substring(2);
            return field.ContainingType.GetMembers(property).Any(m => m.Kind == SymbolKind.Property);
        }

        private static bool IsSerializedByName(IFieldSymbol field)
        {
            return field.GetAttributes().Any(a => a.AttributeClass != null
                && SerializedByName.Contains(a.AttributeClass.ToDisplayString()));
        }

        private static void Check(SymbolAnalysisContext context, ISymbol symbol, string what, Regex pattern, string expected)
        {
            if (pattern.IsMatch(symbol.Name))
            {
                return;
            }

            context.ReportDiagnostic(Diagnostic.Create(
                Descriptors.Naming, symbol.Locations[0], what, symbol.Name, expected));
        }
    }
}
