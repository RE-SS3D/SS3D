using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SS3D.Analyzers
{
    /// <summary>SS3D0001: no <c>SubSystems.Get&lt;T&gt;()?.</c>.</summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class SubSystemNullPropagationAnalyzer : DiagnosticAnalyzer
    {
        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
            ImmutableArray.Create(Descriptors.SubSystemNullPropagation);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterCompilationStartAction(start =>
            {
                INamedTypeSymbol subSystems = start.Compilation.GetTypeByMetadataName("SS3D.Core.SubSystems");
                if (subSystems == null)
                {
                    return;
                }

                start.RegisterSyntaxNodeAction(c => Analyze(c, subSystems), SyntaxKind.ConditionalAccessExpression);
            });
        }

        private static void Analyze(SyntaxNodeAnalysisContext context, INamedTypeSymbol subSystems)
        {
            if (!Scope.IsProduct(context.Node.SyntaxTree))
            {
                return;
            }

            var access = (ConditionalAccessExpressionSyntax)context.Node;
            if (access.Expression is not InvocationExpressionSyntax invocation)
            {
                return;
            }

            if (context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol is not IMethodSymbol method
                || method.Name != "Get"
                || !SymbolEqualityComparer.Default.Equals(method.ContainingType, subSystems))
            {
                return;
            }

            string typeName = method.TypeArguments.Length == 1 ? method.TypeArguments[0].Name : "T";
            context.ReportDiagnostic(Diagnostic.Create(
                Descriptors.SubSystemNullPropagation, access.OperatorToken.GetLocation(), typeName));
        }
    }
}
