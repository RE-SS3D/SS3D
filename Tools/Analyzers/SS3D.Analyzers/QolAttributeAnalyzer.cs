using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SS3D.Analyzers
{
    /// <summary>
    /// SS3D0012: no FishNet <c>[Server]</c> or <c>[Client]</c> in SS3D code. <c>DISABLE_QOL_ATTRIBUTES</c> is defined for
    /// Standalone and Server builds, so they guard nothing there and the code only reads as guarded (TECH_DEBT §1.42,
    /// contributor-scale debt L2). Guard with <c>PeerGuard</c>: <c>if (this.RefuseOnClient()) return;</c>,
    /// <c>RefuseOffClient()</c> for client code, or <c>IsOwner</c>.
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class QolAttributeAnalyzer : DiagnosticAnalyzer
    {
        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Descriptors.QolAttribute);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterCompilationStartAction(start =>
            {
                INamedTypeSymbol server = start.Compilation.GetTypeByMetadataName("FishNet.Object.ServerAttribute");
                INamedTypeSymbol client = start.Compilation.GetTypeByMetadataName("FishNet.Object.ClientAttribute");
                if (server == null && client == null)
                {
                    return;
                }

                start.RegisterSymbolAction(c => Analyze(c, server, client), SymbolKind.Method);
            });
        }

        private static void Analyze(SymbolAnalysisContext context, INamedTypeSymbol server, INamedTypeSymbol client)
        {
            foreach (AttributeData attribute in context.Symbol.GetAttributes())
            {
                bool isServer = SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, server);
                if (!isServer && !SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, client))
                {
                    continue;
                }

                SyntaxReference syntax = attribute.ApplicationSyntaxReference;
                if (syntax == null || !Scope.IsSS3D(syntax.SyntaxTree))
                {
                    continue;
                }

                context.ReportDiagnostic(Diagnostic.Create(Descriptors.QolAttribute, syntax.GetSyntax(context.CancellationToken).GetLocation(),
                    isServer ? "Server" : "Client", isServer ? "this.RefuseOnClient()" : "this.RefuseOffClient() or IsOwner"));
            }
        }
    }
}
