using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SS3D.Analyzers
{
    /// <summary>
    /// SS3D0008: no Coimbra player-loop event that its async loops raise. Coimbra starts those loops from Actor.Start, which it
    /// compiles only with UNITY_ASSERTIONS: they run in the editor and development builds and never in a release build.
    /// UpdateEvent, LateUpdateEvent and FixedUpdateEvent come from MonoBehaviour listeners and fire everywhere.
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class CoimbraPlayerLoopEventAnalyzer : DiagnosticAnalyzer
    {
        private const string EventNamespace = "Coimbra.Services.PlayerLoopEvents";

        private static readonly ImmutableHashSet<string> ListenerEvents = ImmutableHashSet.Create(
            "UpdateEvent", "LateUpdateEvent", "FixedUpdateEvent");

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
            ImmutableArray.Create(Descriptors.CoimbraPlayerLoopEvent);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterCompilationStartAction(start =>
            {
                INamedTypeSymbol playerLoopEvent = start.Compilation.GetTypeByMetadataName(EventNamespace + ".IPlayerLoopEvent");
                if (playerLoopEvent == null)
                {
                    return;
                }

                start.RegisterSyntaxNodeAction(c => Analyze(c, playerLoopEvent), SyntaxKind.IdentifierName, SyntaxKind.GenericName);
            });
        }

        private static void Analyze(SyntaxNodeAnalysisContext context, INamedTypeSymbol playerLoopEvent)
        {
            if (!Scope.IsRuntime(context.Compilation, context.Node.SyntaxTree))
            {
                return;
            }

            if (context.SemanticModel.GetSymbolInfo(context.Node, context.CancellationToken).Symbol is not INamedTypeSymbol type
                || type.TypeKind != TypeKind.Struct
                || type.ContainingNamespace?.ToDisplayString() != EventNamespace
                || ListenerEvents.Contains(type.Name)
                || !type.AllInterfaces.Contains(playerLoopEvent, SymbolEqualityComparer.Default))
            {
                return;
            }

            context.ReportDiagnostic(Diagnostic.Create(Descriptors.CoimbraPlayerLoopEvent, context.Node.GetLocation(), type.Name));
        }
    }
}
