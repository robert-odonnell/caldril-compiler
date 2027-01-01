// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// checkSourceFile, checkSourceElements, checkSourceElement, checkSourceElementWorker,
// checkSourceElementUnreachable, isSourceElementUnreachable, checkNodeDeferred,
// checkDeferredNodes, checkDeferredNode, GetDiagnostics, getDiagnostics, GetGlobalDiagnostics,
// addDeferredDiagnostic, produceDeferredDiagnostics, errorSkippedOnNoEmit, errorOrSuggestion,
// errorAndMaybeSuggestAwait, addErrorOrSuggestion, addSuggestionDiagnostic,
// registerForUnusedIdentifiersCheck, checkMissingDeclaration.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. JSX checking is in Checker.Jsx.cs. Decorator expressions
// are checked. Unused-identifier checking is in Checker.Unused.cs.
// isReachableFlowNode is flow.go's (the flow stream); until it merges, the
// seam below takes a node the binder did not mark unreachable as reachable.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed class SourceFileLinks
{
    public bool TypeChecked;
    public bool UnusedChecked;
    public readonly List<Node> DeferredNodes = [];
    public readonly HashSet<Node> DeferredNodeSet = [];
    public readonly List<Node> IdentifierCheckNodes = [];
    public List<Node>? RenamedBindingElementsInTypes;
}

internal sealed partial class Checker
{
    private readonly Dictionary<SourceFile, SourceFileLinks> sourceFileLinks = [];
    private readonly HashSet<Node> reportedUnreachableNodes = [];
    private readonly List<Action> deferredDiagnosticCallbacks = [];
    private readonly DiagnosticsCollection suggestionDiagnostics = new();
    private bool withinUnreachableCode;
    private bool wasCanceled;

    private SourceFileLinks SourceFileLinksOf(SourceFile file) => GetLinks(sourceFileLinks, file);

    // ---- public API ------------------------------------------------------------------------------

    // GetDiagnostics: checks the file (once) and returns its diagnostics, sorted and deduplicated
    // as upstream's DiagnosticsCollection returns them. Binder diagnostics and the comment
    // directives are the program's: see ProgramDiagnostics.GetSemanticDiagnostics.
    public IReadOnlyList<CheckerDiagnostic> GetDiagnostics(SourceFile sourceFile) => GetDiagnostics(sourceFile, diagnostics);

    public IReadOnlyList<CheckerDiagnostic> GetSuggestionDiagnostics(SourceFile sourceFile) => GetDiagnostics(sourceFile, suggestionDiagnostics);

    private List<CheckerDiagnostic> GetDiagnostics(SourceFile sourceFile, DiagnosticsCollection collection)
    {
        var checkUnused = compilerOptions.NoUnusedLocals == true || compilerOptions.NoUnusedParameters == true || collection == suggestionDiagnostics;
        CheckSourceFile(sourceFile, checkUnused);
        if (wasCanceled)
            return [];
        return collection.GetDiagnosticsForFile(sourceFile);
    }

    public IReadOnlyList<CheckerDiagnostic> GetGlobalDiagnostics()
    {
        ProduceDeferredDiagnostics();
        return diagnostics.GetGlobalDiagnostics();
    }

    public bool WasCanceled => wasCanceled;

    // ---- checkSourceFile -------------------------------------------------------------------------

    private void CheckSourceFile(SourceFile sourceFile, bool checkUnused)
    {
        var links = SourceFileLinksOf(sourceFile);
        if (!links.TypeChecked)
        {
            // A cutoff in another file's top-level code says nothing about this file.
            flowAnalysisDisabled = false;
            try
            {
                // Grammar checking
                CheckReferenceDirectives(sourceFile);
                CheckGrammarSourceFile(sourceFile);
                CheckSourceElements(sourceFile.Statements());
                CheckDeferredNodes(sourceFile);
                if (IsExternalOrCommonJSModule(sourceFile))
                {
                    CheckExternalModuleExports(sourceFile);
                    RegisterForUnusedIdentifiersCheck(sourceFile);
                }
                if (!sourceFile.IsDeclarationFile && links.RenamedBindingElementsInTypes is { } renamed)
                    CheckUnusedRenamedBindingElements(renamed);
                ProduceDeferredDiagnostics();
                reportedUnreachableNodes.Clear();
                links.TypeChecked = true;
            }
            catch (OperationCanceledException)
            {
                wasCanceled = true;
                throw;
            }
        }
        if (checkUnused && !links.UnusedChecked)
        {
            // References can be discovered during deferred checking.
            if (!sourceFile.IsDeclarationFile)
                CheckUnusedIdentifiers(links.IdentifierCheckNodes);
            links.UnusedChecked = true;
        }
    }

    internal void CheckSourceElements(IReadOnlyList<Node> nodes)
    {
        foreach (var node in nodes)
            CheckSourceElement(node);
    }

    internal bool CheckSourceElement(Node? node)
    {
        if (node is not null)
        {
            var saveCurrentNode = currentNode;
            var saveWithinUnreachableCode = withinUnreachableCode;
            currentNode = node;
            instantiationCount = 0;
            CheckSourceElementWorker(node);
            currentNode = saveCurrentNode;
            withinUnreachableCode = saveWithinUnreachableCode;
        }
        return false;
    }

    private void CheckSourceElementWorker(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        ThrowIfCancellationRequested();
        if ((node.Flags & NodeFlags.HasJSDoc) != 0)
            CheckJSDocComments(node);
        if (!withinUnreachableCode && compilerOptions.AllowUnreachableCode != true)
        {
            if (CheckSourceElementUnreachable(node))
                withinUnreachableCode = true;
        }
        switch (node.Kind)
        {
            case Kind.ImportAttributes:
                ForEachChildCheck(node);
                break;
            case Kind.ImportAttribute:
                if (node.Expression() is { } value)
                {
                    CheckExpression(value);
                    if (!IsStringLiteral(value))
                        Error(value, Diagnostic.Import_attribute_values_must_be_string_literal_expressions);
                }
                break;
            case Kind.TypeParameter:
                CheckTypeParameter(node);
                break;
            case Kind.Parameter:
                CheckParameter(node);
                break;
            case Kind.PropertyDeclaration:
                CheckPropertyDeclaration(node);
                break;
            case Kind.PropertySignature:
                CheckPropertySignature(node);
                break;
            case Kind.ConstructorType or Kind.FunctionType or Kind.CallSignature or Kind.ConstructSignature or Kind.IndexSignature:
                CheckSignatureDeclaration(node);
                break;
            case Kind.MethodDeclaration or Kind.MethodSignature:
                CheckMethodDeclaration(node);
                break;
            case Kind.ClassStaticBlockDeclaration:
                CheckClassStaticBlockDeclaration(node);
                break;
            case Kind.Constructor:
                CheckConstructorDeclaration(node);
                break;
            case Kind.GetAccessor or Kind.SetAccessor:
                CheckAccessorDeclaration(node);
                break;
            case Kind.TypeReference:
                CheckTypeReferenceNode(node);
                break;
            case Kind.TypePredicate:
                CheckTypePredicate(node);
                break;
            case Kind.TypeQuery:
                CheckTypeQuery(node);
                break;
            case Kind.TypeLiteral:
                CheckTypeLiteral(node);
                break;
            case Kind.ArrayType:
                CheckArrayType(node);
                break;
            case Kind.TupleType:
                CheckTupleType(node);
                break;
            case Kind.UnionType or Kind.IntersectionType:
                CheckUnionOrIntersectionType(node);
                break;
            case Kind.ParenthesizedType or Kind.OptionalType or Kind.RestType:
                ForEachChildCheck(node);
                break;
            case Kind.ThisType:
                CheckThisType(node);
                break;
            case Kind.JSDocAllType or Kind.JSDocNullableType or Kind.JSDocNonNullableType:
                CheckJSDocType(node);
                break;
            case Kind.TypeOperator:
                CheckTypeOperator(node);
                break;
            case Kind.ConditionalType:
                CheckConditionalType(node);
                break;
            case Kind.InferType:
                CheckInferType(node);
                break;
            case Kind.TemplateLiteralType:
                CheckTemplateLiteralType(node);
                break;
            case Kind.ImportType:
                CheckImportType(node);
                break;
            case Kind.NamedTupleMember:
                CheckNamedTupleMember(node);
                break;
            case Kind.IndexedAccessType:
                CheckIndexedAccessType(node);
                break;
            case Kind.MappedType:
                CheckMappedType(node);
                break;
            case Kind.FunctionDeclaration:
                CheckFunctionDeclaration(node);
                break;
            case Kind.Block or Kind.ModuleBlock:
                CheckBlock(node);
                break;
            case Kind.VariableStatement:
                CheckVariableStatement(node);
                break;
            case Kind.ExpressionStatement:
                CheckExpressionStatement(node);
                break;
            case Kind.IfStatement:
                CheckIfStatement(node);
                break;
            case Kind.DoStatement:
                CheckDoStatement(node);
                break;
            case Kind.WhileStatement:
                CheckWhileStatement(node);
                break;
            case Kind.ForStatement:
                CheckForStatement(node);
                break;
            case Kind.ForInStatement:
                CheckForInStatement(node);
                break;
            case Kind.ForOfStatement:
                CheckForOfStatement(node);
                break;
            case Kind.ContinueStatement or Kind.BreakStatement:
                CheckBreakOrContinueStatement(node);
                break;
            case Kind.ReturnStatement:
                CheckReturnStatement(node);
                break;
            case Kind.WithStatement:
                CheckWithStatement(node);
                break;
            case Kind.SwitchStatement:
                CheckSwitchStatement(node);
                break;
            case Kind.LabeledStatement:
                CheckLabeledStatement(node);
                break;
            case Kind.ThrowStatement:
                CheckThrowStatement(node);
                break;
            case Kind.TryStatement:
                CheckTryStatement(node);
                break;
            case Kind.VariableDeclaration:
                CheckVariableDeclaration(node);
                break;
            case Kind.BindingElement:
                CheckBindingElement(node);
                break;
            case Kind.ClassDeclaration:
                CheckClassDeclaration(node);
                break;
            case Kind.InterfaceDeclaration:
                CheckInterfaceDeclaration(node);
                break;
            case Kind.TypeAliasDeclaration or Kind.JSTypeAliasDeclaration:
                CheckTypeAliasDeclaration(node);
                break;
            case Kind.EnumDeclaration:
                CheckEnumDeclaration(node);
                break;
            case Kind.EnumMember:
                CheckEnumMember(node);
                break;
            case Kind.ModuleDeclaration:
                CheckModuleDeclaration(node);
                if (node.ModuleAttributesSlot is { } attributes)
                    CheckImportAttributesType(attributes);
                break;
            case Kind.ImportDeclaration:
                CheckImportDeclaration(node);
                break;
            case Kind.ImportEqualsDeclaration:
                CheckImportEqualsDeclaration(node);
                break;
            case Kind.ExportDeclaration:
                CheckExportDeclaration(node);
                break;
            case Kind.ExportAssignment:
                CheckExportAssignment(node);
                break;
            case Kind.EmptyStatement or Kind.DebuggerStatement:
                CheckGrammarStatementInAmbientContext(node);
                break;
            case Kind.MissingDeclaration:
                CheckMissingDeclaration(node);
                break;
        }
        if (node.Kind is Kind.ImportDeclaration or Kind.ExportDeclaration)
        {
            CheckSourceElement(node.ModuleAttributesSlot);
            CheckImportAttributes(node);
        }
    }

    // node.ForEachChild(c.checkSourceElement)
    private void ForEachChildCheck(Node node)
    {
        foreach (var child in node.Children)
            CheckSourceElement(child);
    }

    private bool CheckSourceElementUnreachable(Node node)
    {
        if (!IsPotentiallyExecutableNode(node))
            return false;
        if (reportedUnreachableNodes.Contains(node))
            return true;
        if (!IsSourceElementUnreachable(node))
            return false;
        reportedUnreachableNodes.Add(node);
        var sourceFile = GetSourceFileOfNode(node);
        var startNode = node;
        var endNode = node;
        var parent = node.Parent!;
        if (CanHaveStatements(parent))
        {
            var statements = parent.Statements();
            var offset = IndexOf(statements, node);
            if (offset >= 0)
            {
                var first = offset;
                var last = offset;
                for (var i = offset + 1; i < statements.Count; i++)
                {
                    var nextNode = statements[i];
                    if (!IsPotentiallyExecutableNode(nextNode) || !IsSourceElementUnreachable(nextNode))
                        break;
                    last = i;
                    reportedUnreachableNodes.Add(nextNode);
                }
                startNode = statements[first];
                endNode = statements[last];
            }
        }
        var start = ErrorRanges.GetTokenPosOfNode(startNode, sourceFile);
        var diagnostic = CheckerDiagnostic.Create(sourceFile, start, endNode.End, Diagnostic.Unreachable_code_detected);
        AddErrorOrSuggestion(compilerOptions.AllowUnreachableCode == false, diagnostic);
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
                Kind.EnumDeclaration => !IsEnumConst(node) || compilerOptions.ShouldPreserveConstEnums(),
                Kind.ModuleDeclaration => IsInstantiatedModule(node, compilerOptions.ShouldPreserveConstEnums()),
                _ => true,
            };
        }
        if (GetFlowNodeOfNode(node) is { } flowNode)
        {
            // For code the binder doesn't know is unreachable, use control flow / types.
            return !IsReachableFlowNode(flowNode);
        }
        return false;
    }

    // ---- deferred nodes --------------------------------------------------------------------------

    // Function and class expression bodies are checked after all statements in the enclosing body.
    internal void CheckNodeDeferred(Node node)
    {
        var enclosingFile = GetSourceFileOfNode(node);
        var links = SourceFileLinksOf(enclosingFile);
        if (!links.TypeChecked && links.DeferredNodeSet.Add(node))
            links.DeferredNodes.Add(node);
    }

    private void CheckDeferredNodes(SourceFile context)
    {
        var links = SourceFileLinksOf(context);
        // Checking a deferred node can defer more nodes; they are checked in the same pass.
        for (var i = 0; i < links.DeferredNodes.Count; i++)
            CheckDeferredNode(links.DeferredNodes[i]);
        links.DeferredNodes.Clear();
        links.DeferredNodeSet.Clear();
    }

    private void CheckDeferredNode(Node node)
    {
        ThrowIfCancellationRequested();
        var saveCurrentNode = currentNode;
        currentNode = node;
        instantiationCount = 0;
        switch (node.Kind)
        {
            case Kind.JsxElement or Kind.JsxSelfClosingElement or Kind.JsxFragment:
                CheckJsxElementDeferred(node);
                break;
            case Kind.CallExpression or Kind.NewExpression or Kind.TaggedTemplateExpression or Kind.Decorator or Kind.JsxOpeningElement:
                // These node kinds are deferred checked when overload resolution fails. To save on work,
                // we ensure the arguments are checked just once in a deferred way.
                ResolveUntypedCall(node);
                break;
            case Kind.FunctionExpression or Kind.ArrowFunction or Kind.MethodDeclaration or Kind.MethodSignature:
                CheckFunctionExpressionOrObjectLiteralMethodDeferred(node);
                break;
            case Kind.GetAccessor or Kind.SetAccessor:
                CheckAccessorDeclaration(node);
                break;
            case Kind.ClassExpression:
                CheckClassExpressionDeferred(node);
                break;
            case Kind.TypeParameter:
                CheckTypeParameterDeferred(node);
                break;
            case Kind.TypeAssertionExpression or Kind.AsExpression:
                CheckAssertionDeferred(node);
                break;
            case Kind.VoidExpression:
                CheckExpression(node.Expression()!);
                break;
            case Kind.BinaryExpression:
                if (IsInstanceOfExpression(node))
                    ResolveUntypedCall(node);
                break;
        }
        currentNode = saveCurrentNode;
    }

    private static bool IsInstanceOfExpression(Node node) =>
        node.Kind == Kind.BinaryExpression && node.OperatorTokenSlot?.Kind == Kind.InstanceOfKeyword;

    // ---- reporting -------------------------------------------------------------------------------

    internal void AddDeferredDiagnostic(Action callback) => deferredDiagnosticCallbacks.Add(callback);

    private void ProduceDeferredDiagnostics()
    {
        // A callback can add callbacks.
        for (var i = 0; i < deferredDiagnosticCallbacks.Count; i++)
            deferredDiagnosticCallbacks[i]();
        deferredDiagnosticCallbacks.Clear();
    }

    internal CheckerDiagnostic AddSuggestionDiagnostic(CheckerDiagnostic diagnostic) =>
        IsBelowMaxSerializationLevel() ? suggestionDiagnostics.Add(diagnostic) : diagnostic;

    internal CheckerDiagnostic ErrorSkippedOnNoEmit(Node? location, Diagnostic message, params object?[] args)
    {
        var diagnostic = Error(location, message, args);
        diagnostic.SetSkippedOnNoEmit();
        return diagnostic;
    }

    internal void ErrorOrSuggestion(bool isError, Node location, Diagnostic message, params object?[] args) =>
        AddErrorOrSuggestion(isError, NewDiagnosticForNode(location, message, args));

    internal CheckerDiagnostic ErrorAndMaybeSuggestAwait(Node location, bool maybeMissingAwait, Diagnostic message, params object?[] args)
    {
        var diagnostic = Error(location, message, args);
        if (maybeMissingAwait)
            diagnostic.AddRelatedInfo(CreateDiagnosticForNode(location, Diagnostic.Did_you_forget_to_use_await));
        return diagnostic;
    }

    internal void AddErrorOrSuggestion(bool isError, CheckerDiagnostic diagnostic)
    {
        if (isError)
        {
            AddDiagnostic(diagnostic);
        }
        else
        {
            diagnostic.Category = DiagnosticCategory.Suggestion;
            AddSuggestionDiagnostic(diagnostic);
        }
    }

    internal void RegisterForUnusedIdentifiersCheck(Node node)
    {
        var sourceFile = GetSourceFileOfNode(node);
        var links = SourceFileLinksOf(sourceFile);
        links.IdentifierCheckNodes.Add(node);
    }

    private void CheckMissingDeclaration(Node node) => CheckDecorators(node);

}
