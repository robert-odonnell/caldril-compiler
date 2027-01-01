// Ported in part from microsoft/TypeScript (revision 502a981):
//   tsc/internal/checker/flow.go: isReachableFlowNode, isReachableFlowNodeWorker,
//     getBranchLabelAntecedents, and the outcome rules of getEffectsSignature and
//     getTypeOfDottedName for a call's effects;
//   tsc/internal/checker/checker.go: checkSourceElementUnreachable,
//     isSourceElementUnreachable, functionHasImplicitReturn, and the withinUnreachableCode
//     walk of checkSourceElement with its deferred nodes (checkNodeDeferred).
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C# for the test harness, without types. Where the checker needs a
// type the binder cannot give (whether a call's signature returns never or asserts, whether
// a switch statement is exhaustive), the answer is three-valued: the graph is evaluated with
// every such node passing (the binder's own answer) and with every one ending the path, and
// a node is reachable or unreachable only when both agree. Otherwise its reachability
// depends on the checker and is counted apart, never guessed.

using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Tests.Binding;

internal enum Reachability { Reachable, Unreachable, DependsOnChecker }

// What a Call flow node can do to the path through it.
internal enum CallEffect { Passes, Ends, DependsOnChecker }

internal sealed class FlowReachability
{
    // The lib's console methods (lib.dom.d.ts Console): each returns void.
    private static readonly HashSet<string> ConsoleMethods = new(StringComparer.Ordinal)
    {
        "log", "error", "warn", "info", "debug", "trace", "assert", "dir", "table", "group", "groupEnd", "time", "timeEnd", "count",
    };

    private readonly NameResolver resolver;
    private readonly bool libAvailable;
    private readonly Dictionary<FlowNode, CallEffect> callEffects = [];

    public FlowReachability(SourceFile file, bool libAvailable)
    {
        this.libAvailable = libAvailable;
        var globals = IsExternalOrCommonJSModule(file) ? new SymbolTable() : file.Locals() ?? new SymbolTable();
        resolver = new NameResolver { Globals = globals };
    }

    public int CallsDependingOnChecker { get; private set; }

    // The callees whose effects depend on the checker, as written, for the report.
    public Dictionary<string, int> UncertainCallees { get; } = new(StringComparer.Ordinal);

    public int ExhaustiveSwitchesDependingOnChecker { get; private set; }

    public Reachability IsReachable(FlowNode flow)
    {
        if (!new Worker(this, pessimistic: false).IsReachable(flow))
            return Reachability.Unreachable;
        return new Worker(this, pessimistic: true).IsReachable(flow) ? Reachability.Reachable : Reachability.DependsOnChecker;
    }

    // functionHasImplicitReturn: the end flow is recorded and reachable.
    public Reachability EndIsReachable(Node function) =>
        function.BodyData()?.EndFlowNode is { } end ? IsReachable(end) : Reachability.Unreachable;

    // getEffectsSignature, decided from declarations where the binder's symbols suffice: the
    // call ends the path only if its signature returns never (or asserts a false argument).
    private CallEffect EffectOf(FlowNode flow)
    {
        if (callEffects.TryGetValue(flow, out var cached))
            return cached;
        var effect = EffectOfCall(flow.Node!);
        callEffects[flow] = effect;
        if (effect == CallEffect.DependsOnChecker)
        {
            var callee = CalleeText(flow.Node!.Expression()!);
            UncertainCallees[callee] = UncertainCallees.GetValueOrDefault(callee) + 1;
        }
        return effect;
    }

    private CallEffect EffectOfCall(Node call)
    {
        var callee = call.Expression()!;
        // super(...): the type of super has construct signatures only, so no effects signature.
        if (callee.Kind == Kind.SuperKeyword)
            return CallEffect.Passes;
        if (callee.Kind == Kind.PropertyAccessExpression && callee.Expression() is { Kind: Kind.Identifier, Text: "console" } console &&
            libAvailable && ConsoleMethods.Contains(callee.Name()!.Text) &&
            resolver.Resolve(console, "console", SymbolFlags.Value, isUse: true, excludeGlobals: false) is null)
            return CallEffect.Passes;
        if (callee.Kind != Kind.Identifier)
            return CallEffect.DependsOnChecker;     // a dotted name: its type needs the checker
        var symbol = resolver.Resolve(callee, callee.Text, SymbolFlags.Value, isUse: true, excludeGlobals: false);
        if (symbol is null)
            return CallEffect.DependsOnChecker;     // a global from the lib, or undeclared
        if ((symbol.Flags & SymbolFlags.ExportValue) != 0 && symbol.ExportSymbol is { } exported)
            symbol = exported;
        var declarations = symbol.Declarations ?? [];
        if (declarations.Count > 0 && declarations.All(static d => d.Kind == Kind.FunctionDeclaration) && (symbol.Flags & ~(SymbolFlags.Function | SymbolFlags.ExportValue)) == 0)
        {
            // The call signatures are the overloads, else the implementation.
            var signatures = declarations.Where(static d => d.Body() is null).ToList();
            if (signatures.Count == 0)
                signatures = [.. declarations];
            var effects = signatures.Select(SignatureEffect).ToList();
            if (effects.Contains(CallEffect.DependsOnChecker))
                return CallEffect.DependsOnChecker;
            if (signatures.Count == 1 && signatures[0].TypeParameters().Count == 0)
                return effects[0];
            // Several signatures: getResolvedSignature picks one only if some has a predicate
            // or a never return type.
            return effects.Contains(CallEffect.Ends) ? CallEffect.DependsOnChecker : CallEffect.Passes;
        }
        if ((symbol.Flags & SymbolFlags.Variable) != 0 && declarations is [{ Kind: Kind.VariableDeclaration or Kind.Parameter } declaration] &&
            declaration.Type() is null && !IsForInOrOfStatement(declaration.Parent?.Parent))
        {
            // getExplicitTypeOfSymbol: a variable without an annotation has no explicit type,
            // so the call has no effects signature.
            return CallEffect.Passes;
        }
        return CallEffect.DependsOnChecker;
    }

    private static string CalleeText(Node callee) => callee.Kind switch
    {
        Kind.Identifier => callee.Text,
        Kind.PropertyAccessExpression => CalleeText(callee.Expression()!) + "." + callee.Name()!.Text,
        Kind.ThisKeyword => "this",
        Kind.ParenthesizedExpression => "(" + CalleeText(callee.Expression()!) + ")",
        _ => callee.Kind.ToString(),
    };

    private static CallEffect SignatureEffect(Node declaration)
    {
        var type = declaration.Type();
        if (type is null)
        {
            // A function declaration's inferred return type is never only when a returned
            // expression is (mayReturnNever is false for declarations).
            return declaration.Body() is { } body && SymbolLocator.Preorder(body).Any(n => n.Kind == Kind.ReturnStatement && n.Expression() is not null && OwnFunction(n) == declaration)
                ? CallEffect.DependsOnChecker
                : CallEffect.Passes;
        }
        return type.Kind switch
        {
            Kind.NeverKeyword => CallEffect.Ends,
            Kind.TypePredicate => CallEffect.DependsOnChecker,     // asserts: depends on the argument and its type
            Kind.TypeReference or Kind.ParenthesizedType or Kind.UnionType or Kind.IntersectionType or Kind.IndexedAccessType or
                Kind.ConditionalType or Kind.TypeQuery or Kind.TypeOperator or Kind.MappedType => CallEffect.DependsOnChecker,
            _ => CallEffect.Passes,
        };
    }

    private static Node? OwnFunction(Node node) => FindAncestor(node.Parent, IsFunctionLike);

    private sealed class Worker(FlowReachability owner, bool pessimistic)
    {
        private readonly Dictionary<FlowNode, bool> flowNodeReachable = [];
        private readonly List<FlowReduceLabelData> reduceLabels = [];
        private FlowNode? lastFlowNode;
        private bool lastFlowNodeReachable;

        public bool IsReachable(FlowNode flow)
        {
            var result = IsReachableWorker(flow, noCacheCheck: false);
            lastFlowNode = flow;
            lastFlowNodeReachable = result;
            return result;
        }

        private bool IsReachableWorker(FlowNode flow, bool noCacheCheck)
        {
            while (true)
            {
                if (flow == lastFlowNode)
                    return lastFlowNodeReachable;
                var flags = flow.Flags;
                if ((flags & FlowFlags.Shared) != 0)
                {
                    if (!noCacheCheck && reduceLabels.Count == 0)
                    {
                        if (flowNodeReachable.TryGetValue(flow, out var cached))
                            return cached;
                        var reachable = IsReachableWorker(flow, noCacheCheck: true);
                        flowNodeReachable[flow] = reachable;
                        return reachable;
                    }
                    noCacheCheck = false;
                }
                if ((flags & (FlowFlags.Assignment | FlowFlags.Condition | FlowFlags.ArrayMutation)) != 0)
                {
                    flow = flow.Antecedent!;
                }
                else if ((flags & FlowFlags.Call) != 0)
                {
                    switch (owner.EffectOf(flow))
                    {
                        case CallEffect.Ends:
                            return false;
                        case CallEffect.DependsOnChecker:
                            if (pessimistic)
                            {
                                owner.CallsDependingOnChecker++;
                                return false;
                            }
                            break;
                    }
                    flow = flow.Antecedent!;
                }
                else if ((flags & FlowFlags.BranchLabel) != 0)
                {
                    // A branching point is reachable if any branch is reachable.
                    for (var list = GetBranchLabelAntecedents(flow); list is not null; list = list.Next)
                    {
                        if (IsReachableWorker(list.Flow, noCacheCheck: false))
                            return true;
                    }
                    return false;
                }
                else if ((flags & FlowFlags.LoopLabel) != 0)
                {
                    if (flow.Antecedents is null)
                        return false;
                    // A loop is reachable if the control flow path that leads to the top is reachable.
                    flow = flow.Antecedents.Flow;
                }
                else if ((flags & FlowFlags.SwitchClause) != 0)
                {
                    // The control flow path representing an unmatched value in a switch statement with
                    // no default clause is unreachable if the switch statement is exhaustive.
                    var data = flow.Node!.AsFlowSwitchClauseData();
                    if (data.ClauseStart == data.ClauseEnd && pessimistic)
                    {
                        owner.ExhaustiveSwitchesDependingOnChecker++;
                        return false;
                    }
                    flow = flow.Antecedent!;
                }
                else if ((flags & FlowFlags.ReduceLabel) != 0)
                {
                    // Cache is unreliable once we start adjusting labels
                    lastFlowNode = null;
                    reduceLabels.Add(flow.Node!.AsFlowReduceLabelData());
                    var result = IsReachableWorker(flow.Antecedent!, noCacheCheck: false);
                    reduceLabels.RemoveAt(reduceLabels.Count - 1);
                    return result;
                }
                else
                {
                    return (flags & FlowFlags.Unreachable) == 0;
                }
            }
        }

        private FlowList? GetBranchLabelAntecedents(FlowNode flow)
        {
            for (var i = reduceLabels.Count - 1; i >= 0; i--)
            {
                if (reduceLabels[i].Target == flow)
                    return reduceLabels[i].Antecedents;
            }
            return flow.Antecedents;
        }
    }

    // ---- TS7027: checkSourceElementUnreachable over the checker's walk ------------------

    public sealed record UnreachableRange(int Start, int End);

    // The Unreachable code detected diagnostics the checker reports, as ranges, with every
    // checker-dependent node answered one way (pessimistic: it is unreachable).
    public List<UnreachableRange> UnreachableCode(SourceFile file, bool preserveConstEnums, bool pessimistic)
    {
        var walk = new UnreachableWalk(this, file, preserveConstEnums, pessimistic);
        walk.Run();
        return walk.Ranges;
    }

    private sealed class UnreachableWalk(FlowReachability owner, SourceFile file, bool preserveConstEnums, bool pessimistic)
    {
        private readonly HashSet<Node> reportedUnreachableNodes = [];
        private readonly Queue<Node> deferred = new();

        public List<UnreachableRange> Ranges { get; } = [];

        public void Run()
        {
            Visit(file, within: false);
            // checkDeferredNodes: function and class expression bodies, object literal methods
            // and accessors, checked after the file with withinUnreachableCode restored to false.
            while (deferred.Count > 0)
            {
                var node = deferred.Dequeue();
                foreach (var child in node.Children)
                    Visit(child, within: false);
            }
        }

        private void Visit(Node node, bool within)
        {
            if (!within && CheckSourceElementUnreachable(node))
                within = true;
            foreach (var child in node.Children)
            {
                if (IsDeferred(child))
                    deferred.Enqueue(child);
                else
                    Visit(child, within);
            }
        }

        private static bool IsDeferred(Node node) => node.Kind switch
        {
            Kind.FunctionExpression or Kind.ArrowFunction or Kind.ClassExpression => true,
            Kind.MethodDeclaration or Kind.GetAccessor or Kind.SetAccessor => node.Parent?.Kind == Kind.ObjectLiteralExpression,
            _ => false,
        };

        private bool CheckSourceElementUnreachable(Node node)
        {
            if (!IsPotentiallyExecutableNode(node))
                return false;
            if (reportedUnreachableNodes.Contains(node))
                return true;
            if (!IsSourceElementUnreachable(node))
                return false;
            reportedUnreachableNodes.Add(node);
            var startNode = node;
            var endNode = node;
            var parent = node.Parent!;
            if (CanHaveStatements(parent))
            {
                var statements = parent.Statements();
                var offset = IndexOf(statements, node);
                if (offset >= 0)
                {
                    var last = offset;
                    for (var i = offset + 1; i < statements.Count; i++)
                    {
                        var nextNode = statements[i];
                        if (!IsPotentiallyExecutableNode(nextNode) || !IsSourceElementUnreachable(nextNode))
                            break;
                        last = i;
                        reportedUnreachableNodes.Add(nextNode);
                    }
                    startNode = statements[offset];
                    endNode = statements[last];
                }
            }
            Ranges.Add(new UnreachableRange(SkipTrivia(file.SourceText, startNode.Pos), endNode.End));
            return true;
        }

        private bool IsSourceElementUnreachable(Node node)
        {
            // Precondition: IsPotentiallyExecutableNode is true
            if ((node.Flags & NodeFlags.Unreachable) != 0)
            {
                // The binder has determined that this code is unreachable.
                // Ignore const enums unless preserveConstEnums is set.
                return node.Kind switch
                {
                    Kind.EnumDeclaration => !IsEnumConst(node) || preserveConstEnums,
                    Kind.ModuleDeclaration => IsInstantiatedModule(node, preserveConstEnums),
                    _ => true,
                };
            }
            if (node.FlowNodeData()?.FlowNode is { } flowNode)
            {
                // For code the binder doesn't know is unreachable, use control flow / types.
                return owner.IsReachable(flowNode) switch
                {
                    Reachability.Unreachable => true,
                    Reachability.DependsOnChecker => pessimistic,
                    _ => false,
                };
            }
            return false;
        }

        private static int IndexOf(IReadOnlyList<Node> statements, Node node)
        {
            for (var i = 0; i < statements.Count; i++)
            {
                if (statements[i] == node)
                    return i;
            }
            return -1;
        }
    }

    // scanner.SkipTrivia: whitespace and comments.
    public static int SkipTrivia(string text, int pos)
    {
        while (pos < text.Length)
        {
            var c = text[pos];
            if (char.IsWhiteSpace(c) || c == '﻿')
            {
                pos++;
            }
            else if (c == '/' && pos + 1 < text.Length && text[pos + 1] == '/')
            {
                while (pos < text.Length && text[pos] != '\n')
                    pos++;
            }
            else if (c == '/' && pos + 1 < text.Length && text[pos + 1] == '*')
            {
                var close = text.IndexOf("*/", pos + 2, StringComparison.Ordinal);
                pos = close < 0 ? text.Length : close + 2;
            }
            else
            {
                break;
            }
        }
        return pos;
    }
}
