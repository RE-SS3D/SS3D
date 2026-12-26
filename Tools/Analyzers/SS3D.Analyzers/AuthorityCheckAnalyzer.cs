using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SS3D.Analyzers
{
    /// <summary>
    /// SS3D0002: a ServerRpc any client may call (<c>RequireOwnership = false</c>), or one that takes a
    /// <c>Vector3</c>, <c>GridPoint</c>, <c>Quaternion</c>, <c>GameObject</c>, <c>NetworkObject</c> or <c>NetworkBehaviour</c> (or an
    /// array of one), carries <c>[AuthorityCheck]</c>. Same scope as guardrail G1.
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class AuthorityCheckAnalyzer : DiagnosticAnalyzer
    {
        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
            ImmutableArray.Create(Descriptors.MissingAuthorityCheck);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterCompilationStartAction(start =>
            {
                var types = new KnownTypes(start.Compilation);
                if (types.ServerRpc == null)
                {
                    return;
                }

                start.RegisterSymbolAction(c => Analyze(c, types), SymbolKind.Method);
            });
        }

        private static void Analyze(SymbolAnalysisContext context, KnownTypes types)
        {
            var method = (IMethodSymbol)context.Symbol;
            if (method.Locations.Length == 0 || !method.Locations[0].IsInSource || !Scope.IsProduct(method.Locations[0].SourceTree))
            {
                return;
            }

            AttributeData serverRpc = method.GetAttributes()
                .FirstOrDefault(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, types.ServerRpc));
            if (serverRpc == null)
            {
                return;
            }

            bool anyCaller = serverRpc.NamedArguments
                .Any(a => a.Key == "RequireOwnership" && a.Value.Value is false);
            IParameterSymbol trusted = method.Parameters.FirstOrDefault(p => types.IsTrustedArgument(p.Type));
            if (!anyCaller && trusted == null)
            {
                return;
            }

            if (types.AuthorityCheck != null && method.GetAttributes()
                    .Any(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, types.AuthorityCheck)))
            {
                return;
            }

            string why = anyCaller
                ? "allows any caller"
                : $"takes a client-supplied {trusted.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)}";
            context.ReportDiagnostic(Diagnostic.Create(
                Descriptors.MissingAuthorityCheck, method.Locations[0], method.Name, why));
        }

        private sealed class KnownTypes
        {
            public readonly INamedTypeSymbol ServerRpc;
            public readonly INamedTypeSymbol AuthorityCheck;
            private readonly INamedTypeSymbol _networkBehaviour;
            private readonly ImmutableArray<INamedTypeSymbol> _trusted;

            public KnownTypes(Compilation compilation)
            {
                ServerRpc = compilation.GetTypeByMetadataName("FishNet.Object.ServerRpcAttribute");
                AuthorityCheck = compilation.GetTypeByMetadataName("SS3D.Attributes.AuthorityCheckAttribute");
                _networkBehaviour = compilation.GetTypeByMetadataName("FishNet.Object.NetworkBehaviour");
                _trusted = new[]
                    {
                        "UnityEngine.Vector3", "UnityEngine.Quaternion", "UnityEngine.GameObject",
                        "FishNet.Object.NetworkObject", "SS3D.Systems.Shuttles.GridPoint",
                    }
                    .Select(compilation.GetTypeByMetadataName)
                    .Where(t => t != null)
                    .ToImmutableArray();
            }

            public bool IsTrustedArgument(ITypeSymbol type)
            {
                if (type is IArrayTypeSymbol array)
                {
                    type = array.ElementType;
                }

                if (_trusted.Any(t => SymbolEqualityComparer.Default.Equals(t, type)))
                {
                    return true;
                }

                for (ITypeSymbol t = type; t != null; t = t.BaseType)
                {
                    if (SymbolEqualityComparer.Default.Equals(t, _networkBehaviour))
                    {
                        return true;
                    }
                }

                return false;
            }
        }
    }
}
