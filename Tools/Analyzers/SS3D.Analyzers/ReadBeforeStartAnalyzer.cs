using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace SS3D.Analyzers
{
    /// <summary>
    /// SS3D0016: in a <c>SubSystem</c> or <c>NetworkSubSystem</c> subclass, a field or property assigned in Unity's start
    /// (<c>OnStart</c>, which <c>Actor.Start</c> calls, or a <c>Start</c> of its own) and read directly by a public member.
    /// A subsystem registers in <c>OnAwake</c>, so a caller can reach its public API before its start runs (contributor-scale
    /// debt E-23, E-27; <c>TileSubSystem.Loader</c>, 1cae3c1aa). FishNet's <c>OnStart*</c> callbacks are out of scope.
    /// The start includes the private methods of the type it calls, transitively (<c>TileSubSystem.OnStart</c> calls <c>Setup</c>).
    /// Only direct reads count: a public member that reads the member through a private helper is a documented false negative.
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class ReadBeforeStartAnalyzer : DiagnosticAnalyzer
    {
        private static readonly ImmutableHashSet<string> SubSystemTypes = ImmutableHashSet.Create(
            "SS3D.Core.Behaviours.SubSystem", "SS3D.Core.Behaviours.NetworkSubSystem");

        private static readonly ImmutableHashSet<string> StartMethods = ImmutableHashSet.Create("Start", "OnStart");

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Descriptors.ReadBeforeStart);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterSymbolStartAction(StartType, SymbolKind.NamedType);
        }

        private static void StartType(SymbolStartAnalysisContext context)
        {
            var type = (INamedTypeSymbol)context.Symbol;
            if (!IsSubSystem(type))
            {
                return;
            }

            // Per method of the type: what it assigns (member -> where), and which private methods of the type it calls.
            var writes = new ConcurrentDictionary<IMethodSymbol, ConcurrentDictionary<ISymbol, Location>>(SymbolEqualityComparer.Default);
            var calls = new ConcurrentDictionary<IMethodSymbol, ConcurrentBag<IMethodSymbol>>(SymbolEqualityComparer.Default);
            var starts = new ConcurrentBag<IMethodSymbol>();
            // member -> the public members that read it.
            var readers = new ConcurrentDictionary<ISymbol, ConcurrentBag<string>>(SymbolEqualityComparer.Default);

            context.RegisterOperationBlockStartAction(block =>
            {
                ISymbol owner = block.OwningSymbol;
                if (!SymbolEqualityComparer.Default.Equals(owner.ContainingType, type))
                {
                    return;
                }

                var method = owner as IMethodSymbol;
                if (method is { IsStatic: false, Parameters: { Length: 0 }, MethodKind: MethodKind.Ordinary } && StartMethods.Contains(method.Name))
                {
                    starts.Add(method);
                }

                string reader = PublicName(owner);
                bool tracksWrites = method is { IsStatic: false, MethodKind: MethodKind.Ordinary };
                if (!tracksWrites && reader == null)
                {
                    return;
                }

                block.RegisterOperationAction(op =>
                {
                    if (op.Operation is IInvocationOperation invocation)
                    {
                        IMethodSymbol callee = invocation.TargetMethod;
                        if (tracksWrites && callee.DeclaredAccessibility == Accessibility.Private && !callee.IsStatic
                            && SymbolEqualityComparer.Default.Equals(callee.ContainingType, type)
                            && invocation.Instance is IInstanceReferenceOperation)
                        {
                            calls.GetOrAdd(method, _ => new ConcurrentBag<IMethodSymbol>()).Add(callee.OriginalDefinition);
                        }

                        return;
                    }

                    ISymbol member = MemberOfThis(op.Operation, type);
                    if (member == null)
                    {
                        return;
                    }

                    bool written = op.Operation.Parent is IAssignmentOperation assignment && assignment.Target == op.Operation;
                    if (tracksWrites && written)
                    {
                        writes.GetOrAdd(method, _ => new ConcurrentDictionary<ISymbol, Location>(SymbolEqualityComparer.Default))
                            .TryAdd(member, op.Operation.Parent.Syntax.GetLocation());
                    }

                    if (reader != null && !(written && op.Operation.Parent is ISimpleAssignmentOperation))
                    {
                        readers.GetOrAdd(member, _ => new ConcurrentBag<string>()).Add(reader);
                    }
                }, OperationKind.FieldReference, OperationKind.PropertyReference, OperationKind.Invocation);
            });

            context.RegisterSymbolEndAction(end =>
            {
                var reported = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
                foreach (IMethodSymbol start in starts)
                {
                    // The start and the private methods it reaches; a private method a public member also calls still counts.
                    var seen = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default) { start };
                    var queue = new Queue<IMethodSymbol>(seen);
                    while (queue.Count > 0)
                    {
                        IMethodSymbol current = queue.Dequeue();
                        if (calls.TryGetValue(current, out ConcurrentBag<IMethodSymbol> callees))
                        {
                            foreach (IMethodSymbol callee in callees.Where(seen.Add))
                            {
                                queue.Enqueue(callee);
                            }
                        }

                        if (!writes.TryGetValue(current, out ConcurrentDictionary<ISymbol, Location> written))
                        {
                            continue;
                        }

                        foreach (KeyValuePair<ISymbol, Location> pair in written.OrderBy(p => p.Value.SourceSpan.Start))
                        {
                            if (!readers.TryGetValue(pair.Key, out ConcurrentBag<string> by) || pair.Value.SourceTree is not { } tree
                                || !Scope.IsRuntime(end.Compilation, tree) || !reported.Add(pair.Key))
                            {
                                continue;
                            }

                            string via = SymbolEqualityComparer.Default.Equals(current, start) ? start.Name : $"{current.Name} (from {start.Name})";
                            end.ReportDiagnostic(Diagnostic.Create(Descriptors.ReadBeforeStart, pair.Value, pair.Key.Name, via,
                                by.OrderBy(n => n, System.StringComparer.Ordinal).First()));
                        }
                    }
                }
            });
        }

        private static bool IsSubSystem(INamedTypeSymbol type)
        {
            for (INamedTypeSymbol current = type.BaseType; current != null; current = current.BaseType)
            {
                if (SubSystemTypes.Contains(current.ToDisplayString()))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The name of a public member of the type, or of the public property an accessor belongs to; null otherwise.</summary>
        private static string PublicName(ISymbol owner)
        {
            ISymbol member = owner is IMethodSymbol { AssociatedSymbol: { } property } ? property : owner;
            return member.DeclaredAccessibility == Accessibility.Public && !member.IsStatic ? member.Name : null;
        }

        /// <summary>A field or property of <paramref name="type"/> read or written on this instance.</summary>
        private static ISymbol MemberOfThis(IOperation operation, INamedTypeSymbol type)
        {
            (ISymbol member, IOperation instance) = operation switch
            {
                IFieldReferenceOperation field => ((ISymbol)field.Field, field.Instance),
                IPropertyReferenceOperation { Property: { IsIndexer: false } } property => (property.Property, property.Instance),
                _ => (null, null),
            };
            return member != null && !member.IsStatic && instance is IInstanceReferenceOperation
                && SymbolEqualityComparer.Default.Equals(member.ContainingType, type)
                ? member
                : null;
        }
    }
}
