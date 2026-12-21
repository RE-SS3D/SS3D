using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace SS3D.Analyzers
{
    /// <summary>
    /// SS3D0015: a <c>static readonly</c> collection changed outside its type initializer: a mutating call on it (<c>Add</c>,
    /// <c>Remove</c>, <c>Clear</c>, <c>TryAdd</c> and the like) or a write through its indexer. <c>readonly</c> stops
    /// reassignment, not mutation, so such a collection outlives the session like any mutable static (SS3D0013's other half,
    /// contributor-scale debt E-20). Accepted: the static constructor and field initializers of the declaring type, a
    /// <c>[SessionReset]</c> method (the reset itself), and a field that declares its lifetime with a scope attribute.
    /// Array element writes are out of scope: a static array is a fixed-size buffer, not a registry that grows.
    /// <para>
    /// Documented false negatives (E-22): a local alias of the collection, a helper that takes it as a parameter, and a
    /// holder object whose fields are collections. Closing them needs dataflow analysis; the leak tests (E4) catch them
    /// at run time.
    /// </para>
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class StaticCollectionAnalyzer : DiagnosticAnalyzer
    {
        /// <summary>Calls that change the collection they are called on.</summary>
        private static readonly ImmutableHashSet<string> Mutators = ImmutableHashSet.Create(
            "Add", "AddRange", "TryAdd", "Insert", "InsertRange", "Remove", "RemoveAt", "RemoveAll", "RemoveRange", "RemoveWhere",
            "TryRemove", "Clear", "Push", "Pop", "TryPop", "Enqueue", "Dequeue", "TryDequeue", "AddOrUpdate", "GetOrAdd",
            "UnionWith", "ExceptWith", "IntersectWith", "SymmetricExceptWith", "Sort", "Reverse");

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
            ImmutableArray.Create(Descriptors.StaticCollectionMutated);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterOperationAction(AnalyzeInvocation, OperationKind.Invocation);
            context.RegisterOperationAction(AnalyzeAssignment, OperationKind.SimpleAssignment, OperationKind.CompoundAssignment,
                OperationKind.CoalesceAssignment);
        }

        private static void AnalyzeInvocation(OperationAnalysisContext context)
        {
            var invocation = (IInvocationOperation)context.Operation;
            if (Mutators.Contains(invocation.TargetMethod.Name) && StaticReadonlyField(invocation.Instance) is { } field)
            {
                Report(context, field, invocation.TargetMethod.Name);
            }
        }

        private static void AnalyzeAssignment(OperationAnalysisContext context)
        {
            IOperation target = ((IAssignmentOperation)context.Operation).Target;
            IOperation collection = target switch
            {
                IPropertyReferenceOperation { Property: { IsIndexer: true } } indexer => indexer.Instance,
                _ => null,
            };
            if (StaticReadonlyField(collection) is { } field)
            {
                Report(context, field, "[...] =");
            }
        }

        /// <summary>The static readonly field <paramref name="operation"/> reads directly, if any.</summary>
        private static IFieldSymbol StaticReadonlyField(IOperation operation)
        {
            while (operation is IConversionOperation conversion)
            {
                operation = conversion.Operand;
            }

            return operation is IFieldReferenceOperation { Field: { IsStatic: true, IsReadOnly: true } field } ? field : null;
        }

        private static void Report(OperationAnalysisContext context, IFieldSymbol field, string change)
        {
            SyntaxTree tree = context.Operation.Syntax.SyntaxTree;
            if (!Scope.IsRuntime(context.Compilation, tree) || ScopeDeclaration.Declares(field)
                || ScopeDeclaration.IsSessionReset(context.ContainingSymbol)
                || IsInitializerOf(context.ContainingSymbol, field.ContainingType))
            {
                return;
            }

            context.ReportDiagnostic(Diagnostic.Create(Descriptors.StaticCollectionMutated, context.Operation.Syntax.GetLocation(),
                $"{field.ContainingType?.Name}.{field.Name}", change));
        }

        /// <summary>The declaring type's static constructor, or a static field initializer (its containing symbol is the field).</summary>
        private static bool IsInitializerOf(ISymbol containing, INamedTypeSymbol declaringType) =>
            SymbolEqualityComparer.Default.Equals(containing?.ContainingType, declaringType)
            && (containing is IMethodSymbol { MethodKind: MethodKind.StaticConstructor } || containing is IFieldSymbol { IsStatic: true }
                || containing is IPropertySymbol { IsStatic: true });
    }
}
