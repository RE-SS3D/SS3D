using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SS3D.Analyzers
{
    /// <summary>SS3D0004: no reference to a uGUI (<c>UnityEngine.UI</c>) or TextMeshPro (<c>TMPro</c>) type in SS3D runtime code.</summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class LegacyUiAnalyzer : DiagnosticAnalyzer
    {
        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
            ImmutableArray.Create(Descriptors.LegacyUi);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterSyntaxNodeAction(Analyze, SyntaxKind.IdentifierName, SyntaxKind.GenericName);
        }

        private static void Analyze(SyntaxNodeAnalysisContext context)
        {
            if (!Scope.IsRuntime(context.Compilation, context.Node.SyntaxTree))
            {
                return;
            }

            var name = (SimpleNameSyntax)context.Node;

            // Report a qualified name once, at its rightmost part (TMPro.TMP_Text → TMP_Text).
            if (name.Parent is QualifiedNameSyntax qualified && qualified.Left == name)
            {
                return;
            }

            if (name.FirstAncestorOrSelf<UsingDirectiveSyntax>() != null)
            {
                return;
            }

            if (context.SemanticModel.GetSymbolInfo(name, context.CancellationToken).Symbol is not INamedTypeSymbol type)
            {
                return;
            }

            if (!IsLegacyUi(type))
            {
                return;
            }

            context.ReportDiagnostic(Diagnostic.Create(Descriptors.LegacyUi, name.GetLocation(), type.Name));
        }

        private static bool IsLegacyUi(INamedTypeSymbol type)
        {
            string ns = type.ContainingNamespace?.ToDisplayString() ?? string.Empty;
            return ns == "TMPro" || ns.StartsWith("TMPro.", StringComparison.Ordinal)
                || ns == "UnityEngine.UI" || ns.StartsWith("UnityEngine.UI.", StringComparison.Ordinal);
        }
    }
}
