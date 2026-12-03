using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SS3D.Analyzers
{
    /// <summary>
    /// SS3D0007: no FishNet 3 patterns in SS3D code (body network state, Decision 12). The project is on FishNet 4;
    /// each diagnostic names the 4.x replacement, so code written from 3.x examples is turned around in the editor
    /// rather than shimmed. Several of these patterns are also compile errors on FishNet 4; the rule still names
    /// them because the compile error doesn't say what replaced them.
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class FishNet3Analyzer : DiagnosticAnalyzer
    {
        private const string SyncVarType = "FishNet.Object.Synchronizing.SyncVar";

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
            ImmutableArray.Create(Descriptors.FishNet3);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterSyntaxNodeAction(AnalyzeAttribute, SyntaxKind.Attribute);
            context.RegisterSyntaxNodeAction(AnalyzeMethod, SyntaxKind.MethodDeclaration);
            context.RegisterSyntaxNodeAction(AnalyzeName, SyntaxKind.IdentifierName, SyntaxKind.GenericName);
            context.RegisterSyntaxNodeAction(AnalyzeUsing, SyntaxKind.UsingStatement, SyntaxKind.LocalDeclarationStatement);
        }

        private static void Report(SyntaxNodeAnalysisContext context, Location location, string pattern, string replacement) =>
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.FishNet3, location, pattern, replacement));

        private static string Simple(NameSyntax name) => name switch
        {
            QualifiedNameSyntax q => q.Right.Identifier.Text,
            AliasQualifiedNameSyntax a => a.Name.Identifier.Text,
            SimpleNameSyntax s => s.Identifier.Text,
            _ => name.ToString(),
        };

        /// <summary>[SyncVar] and [SyncObject], by name: on FishNet 4 they don't bind at all.</summary>
        private static void AnalyzeAttribute(SyntaxNodeAnalysisContext context)
        {
            if (!Scope.IsSS3D(context.Node.SyntaxTree))
            {
                return;
            }

            var attribute = (AttributeSyntax)context.Node;
            string name = Simple(attribute.Name);
            if (name is "SyncVar" or "SyncVarAttribute")
            {
                Report(context, attribute.GetLocation(), "[SyncVar]",
                    "a 'readonly SyncVar<T> _x = new(initial)' field read and written through .Value, with OnChange subscribed in Awake/OnAwake");
            }
            else if (name is "SyncObject" or "SyncObjectAttribute")
            {
                Report(context, attribute.GetLocation(), "[SyncObject]", "the synced collection field alone (readonly, no attribute)");
            }
        }

        /// <summary>Prediction v1's replicate and reconcile methods took a bool asServer.</summary>
        private static void AnalyzeMethod(SyntaxNodeAnalysisContext context)
        {
            if (!Scope.IsSS3D(context.Node.SyntaxTree))
            {
                return;
            }

            var method = (MethodDeclarationSyntax)context.Node;
            bool predicted = method.AttributeLists.SelectMany(l => l.Attributes)
                .Any(a => Simple(a.Name) is "Replicate" or "ReplicateAttribute" or "Reconcile" or "ReconcileAttribute");
            if (predicted && method.ParameterList.Parameters.Any(p => p.Identifier.Text == "asServer"))
            {
                Report(context, method.Identifier.GetLocation(), "a prediction v1 replicate/reconcile signature",
                    "prediction v2: (TData data, ReplicateState state = ReplicateState.Invalid, Channel channel = Channel.Unreliable) and (TData data, Channel channel = Channel.Unreliable)");
            }
        }

        private static void AnalyzeName(SyntaxNodeAnalysisContext context)
        {
            if (!Scope.IsSS3D(context.Node.SyntaxTree))
            {
                return;
            }

            var name = (SimpleNameSyntax)context.Node;
            if (name.Identifier.Text == "PredictedObject")
            {
                Report(context, name.GetLocation(), "PredictedObject", "prediction v2 (NetworkBehaviour [Replicate]/[Reconcile] with a PredictionRigidbody or NetworkTransform smoothing)");
                return;
            }

            if (name.FirstAncestorOrSelf<UsingDirectiveSyntax>() != null)
            {
                return;
            }

            ISymbol symbol = context.SemanticModel.GetSymbolInfo(name, context.CancellationToken).Symbol;
            if (symbol == null)
            {
                return;
            }

            // FishNet keeps the 3.x members it renamed as [Obsolete] forwards to the 4.x one; the message names it.
            if ((symbol.ContainingNamespace?.ToDisplayString() ?? string.Empty).StartsWith("FishNet", StringComparison.Ordinal))
            {
                ISymbol definition = symbol is IMethodSymbol m && m.ReducedFrom != null ? m.ReducedFrom : symbol.OriginalDefinition;
                AttributeData obsolete = definition.GetAttributes()
                    .FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == "System.ObsoleteAttribute");
                if (obsolete != null)
                {
                    string message = obsolete.ConstructorArguments.Length > 0 ? obsolete.ConstructorArguments[0].Value as string : null;
                    Report(context, name.GetLocation(), definition.ContainingType?.Name + "." + definition.Name,
                        string.IsNullOrEmpty(message) ? "its FishNet 4 replacement" : message.TrimEnd('.'));
                    return;
                }
            }

            // A SyncVar<T> field used as a value: FishNet 3's [SyncVar] field was the value, FishNet 4's holds it.
            if (symbol is IFieldSymbol field && field.Type is INamedTypeSymbol type
                && type.OriginalDefinition.ToDisplayString().StartsWith(SyncVarType + "<", StringComparison.Ordinal)
                && !IsMemberAccessTarget(name) && !InNameOf(name) && !IsDeclarator(name))
            {
                Report(context, name.GetLocation(), $"'{field.Name}' used without .Value", $"{field.Name}.Value");
            }
        }

        private static bool IsMemberAccessTarget(SimpleNameSyntax name)
        {
            // _x.Value, this._x.Value, other?._x.Value: the field is the left side of a member access.
            SyntaxNode node = name;
            if (node.Parent is MemberAccessExpressionSyntax inner && inner.Name == node)
            {
                node = inner;
            }
            else if (node.Parent is MemberBindingExpressionSyntax binding && binding.Name == node)
            {
                node = binding;
            }

            return node.Parent is MemberAccessExpressionSyntax outer && outer.Expression == node
                || node.Parent is ConditionalAccessExpressionSyntax conditional && conditional.Expression == node;
        }

        private static bool InNameOf(SyntaxNode node) =>
            node.Ancestors().OfType<InvocationExpressionSyntax>()
                .Any(i => i.Expression is IdentifierNameSyntax { Identifier: { Text: "nameof" } });

        private static bool IsDeclarator(SyntaxNode node) => node.Parent is VariableDeclaratorSyntax;

        /// <summary>FishNet 3's pooled readers and writers were IDisposable; FishNet 4's go back with Store().</summary>
        private static void AnalyzeUsing(SyntaxNodeAnalysisContext context)
        {
            if (!Scope.IsSS3D(context.Node.SyntaxTree))
            {
                return;
            }

            TypeSyntax type = context.Node switch
            {
                UsingStatementSyntax statement => statement.Declaration?.Type,
                LocalDeclarationStatementSyntax local when local.UsingKeyword.IsKind(SyntaxKind.UsingKeyword) => local.Declaration.Type,
                _ => null,
            };
            if (type is NameSyntax typeName && Simple(typeName) is "PooledWriter" or "PooledReader")
            {
                Report(context, type.GetLocation(), $"'using' on a {Simple(typeName)}",
                    "WriterPool.Retrieve()/ReaderPool.Retrieve(…) and Store() in a finally");
            }
        }
    }
}
