// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/ast/ast.go and
// tsc/internal/ast/ast_generated.go: the flow data on nodes (FlowNodeBase.FlowNode and
// Node.FlowNodeData with its kind dispatch, BodyBase.EndFlowNode and Node.BodyData,
// ReturnFlowNode on FunctionDeclaration, ConstructorDeclaration, FunctionExpression and
// ClassStaticBlockDeclaration, CaseOrDefaultClauseBase.FallthroughFlowNode and
// Node.CaseOrDefaultClauseData), QuestionDotToken, AsFlowSwitchClauseData and
// AsFlowReduceLabelData.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Upstream's data accessors return a pointer to an embedded
// base struct or nil; here they return the node itself when its kind has the data, or null,
// and the data are properties of Node, so `node.FlowNodeData()?.FlowNode` reads as upstream.

namespace Caldril.TypeScript.Frontend.Ast;

internal partial class Node
{
    // `?.` of an optional chain root (PropertyAccess, ElementAccess, Call).
    internal Node? QuestionDotTokenSlot { get => Get<Node>(Slot.QuestionDotTokenSlot); set => Set(Slot.QuestionDotTokenSlot, value); }

    public Node? QuestionDotToken() => QuestionDotTokenSlot;

    // FlowNodeBase.
    // Retain the entry edge for flow rewrites. The ordinary TypeScript
    // attachment follows the binder's empty/singleton label reduction.
    internal FlowNode? EntryFlow { get => Get<FlowNode>(Extra.EntryFlow); set => Set(Extra.EntryFlow, value); }
    public FlowNode? FlowNode
    {
        get => Kind > Kind.LastToken ? ReachableEntry(EntryFlow) : EntryFlow?.Canonical;
        set => EntryFlow = value;
    }

    private static FlowNode? ReachableEntry(FlowNode? edge) =>
        edge?.CollapsedTo is { } target && (target.Flags & FlowFlags.Unreachable) != 0 ? null : edge?.Canonical;

    // A Caldril capture can take place at a block or case entry, at the end of a
    // declaration list, or when evaluating an anonymous class. The TypeScript
    // binder does not attach a reference flow to those nodes. Keep that
    // additional information separate from TypeScript's narrowing graph.
    internal FlowNode? CreationFlow
    {
        get => Get<FlowNode>(Slot.CreationFlow) ?? EntryFlow;
        set => Set(Slot.CreationFlow, value);
    }

    // BodyBase.EndFlowNode: the flow at the end of a function body, when it is reachable.
    internal FlowNode? BodyExitFlow { get => Get<FlowNode>(Slot.BodyExitFlow); set => Set(Slot.BodyExitFlow, value); }
    public FlowNode? EndFlowNode
    {
        get => ReachableEntry(BodyExitFlow);
        set => BodyExitFlow = value;
    }

    // ReturnFlowNode of FunctionDeclaration, ConstructorDeclaration, FunctionExpression and
    // ClassStaticBlockDeclaration.
    internal FlowNode? ReturnFlow { get => Get<FlowNode>(Slot.ReturnFlow); set => Set(Slot.ReturnFlow, value); }
    public FlowNode? ReturnFlowNode
    {
        get => ReturnFlow?.Canonical;
        set => ReturnFlow = value;
    }

    // CaseOrDefaultClauseBase.FallthroughFlowNode.
    internal FlowNode? FallthroughFlow { get => Get<FlowNode>(Slot.FallthroughFlow); set => Set(Slot.FallthroughFlow, value); }
    public FlowNode? FallthroughFlowNode
    {
        get => ReachableEntry(FallthroughFlow);
        set => FallthroughFlow = value;
    }

    // Upstream nodeFlowNodeDataDispatch: the kinds that embed FlowNodeBase.
    public Node? FlowNodeData() => Kind switch
    {
        Kind.Identifier or Kind.QualifiedName or Kind.EmptyStatement or Kind.IfStatement or Kind.DoStatement or
        Kind.WhileStatement or Kind.ForStatement or Kind.ForInStatement or Kind.ForOfStatement or Kind.BreakStatement or
        Kind.ContinueStatement or Kind.ReturnStatement or Kind.WithStatement or Kind.SwitchStatement or
        Kind.ThrowStatement or Kind.TryStatement or Kind.DebuggerStatement or Kind.LabeledStatement or
        Kind.ExpressionStatement or Kind.Block or Kind.VariableStatement or Kind.BindingElement or
        Kind.MissingDeclaration or Kind.FunctionDeclaration or Kind.ClassDeclaration or Kind.InterfaceDeclaration or
        Kind.TypeAliasDeclaration or Kind.JSTypeAliasDeclaration or Kind.EnumDeclaration or Kind.ModuleBlock or
        Kind.NotEmittedStatement or Kind.ImportDeclaration or Kind.JSImportDeclaration or Kind.ExportAssignment or
        Kind.NamespaceExportDeclaration or Kind.GetAccessor or Kind.SetAccessor or Kind.MethodDeclaration or
        Kind.NullKeyword or Kind.TrueKeyword or Kind.FalseKeyword or Kind.ThisKeyword or Kind.SuperKeyword or
        Kind.ImportKeyword or Kind.ArrowFunction or Kind.FunctionExpression or Kind.PropertyAccessExpression or
        Kind.ElementAccessExpression or Kind.MetaProperty or Kind.ModuleDeclaration or Kind.ImportEqualsDeclaration or
        Kind.ExportDeclaration => this,
        _ => null,
    };

    // Upstream nodeBodyDataDispatch: the kinds that embed BodyBase.
    public Node? BodyData() => HasBodyData() ? this : null;

    public Node? CaseOrDefaultClauseData() => Kind is Kind.CaseClause or Kind.DefaultClause ? this : null;

    public FlowSwitchClauseData AsFlowSwitchClauseData() => (FlowSwitchClauseData)this;

    public FlowReduceLabelData AsFlowReduceLabelData() => (FlowReduceLabelData)this;
}
