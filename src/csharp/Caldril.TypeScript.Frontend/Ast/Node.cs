// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/ast/ast.go and
// tsc/internal/ast/ast_generated.go: the Node shape the binder reads (Kind, Flags, Pos,
// End, Parent; Name, Initializer, Type, Body, Expression, Parameters, Statements,
// Members, Modifiers, PostfixToken; DeclarationData, LocalsContainerData, BodyData,
// ExportableData) and the SourceFile fields the binder uses.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Upstream has one Go struct per node kind behind a Node
// header; this translation has one Node class with optional slots, filled by the
// adapter (AstBuilder) for the kinds the profile needs. The accessor names follow
// upstream so that the binder translates literally.

using System.Text;

namespace Caldril.TypeScript.Frontend.Ast;

// Type parameter lists retain their brackets for diagnostics on an
// explicitly empty list, which has no child nodes to locate it.
internal sealed class TypeParameterList(int start, int end) : List<Node>
{
    internal int Start { get; } = start;
    internal int End { get; } = end;
}

// A present type argument list keeps its punctuation even when it has
// no children. Implicit type arguments have no source range.
internal sealed class TypeArgumentList(int start, int end, int? trailingComma) : List<Node>
{
    internal int Start { get; } = start;
    internal int End { get; } = end;
    internal int? TrailingComma { get; } = trailingComma;
}

internal partial class Node
{
    private static int nextId;

    public Node(Kind kind, int pos, int end)
    {
        Kind = kind;
        Pos = pos;
        End = end;
        Id = Interlocked.Increment(ref nextId);
    }

    public Kind Kind { get; private set; }

    // A call that constructs without `new` (Binding/ConstructedCalls.cs). The two kinds have the same slots.
    internal void BecomeConstruction() => Kind = Kind.NewExpression;

    // A call written as the syntax that does the same (Ast/ObjectAssignCalls.cs), which fills the slots of its new kind.
    internal void Become(Kind kind)
    {
        Kind = kind;
        (ExpressionSlot, ArgumentsList) = (null, null);
        Children.Clear();
    }

    [Flags]
    private enum Detail : byte
    {
        None = 0,
        ReplacesMembers = 1,
        BindingHasTrailingComma = 2,
        IsExportEquals = 4,
        IsTypeOnly = 8,
        IsTypeOf = 16,
    }

    private Detail details;
    private void Set(Detail detail, bool value) => details = value ? details | detail : details & ~detail;

    // SpreadAssignment: it is written to replace members before it, so replacing one is no mistake.
    internal bool ReplacesMembers { get => (details & Detail.ReplacesMembers) != 0; set => Set(Detail.ReplacesMembers, value); }

    public NodeFlags Flags { get; set; }

    // Upstream positions: Pos is the full start (leading trivia included, so the end of
    // the previous token), End is the end of the node's last token.
    public int Pos { get; set; }

    public int End { get; set; }

    public Node? Parent { get; set; }

    // A reparsed declaration type resolves in its original scope but owns its text.
    internal string? ProjectionSourceText { get => Get<string>(Extra.ProjectionSourceText); set => Set(Extra.ProjectionSourceText, value); }

    public int Id { get; }

    // Nodes, symbols and types are the keys of most tables, by identity.
    public override int GetHashCode() => Id;

    // The text of an Identifier, PrivateIdentifier or literal (literal text without quotes).
    // Empty for a computed member name: the checker resolves it (ProgramValues.NameText).
    public string Text
    {
        get => content as string ?? Get<string>(Extra.Text) ?? "";
        set
        {
            Unpack();
            if (content is null or string) content = value;
            else Set(Extra.Text, value);
        }
    }

    // Slots. The adapter fills those its kind has upstream; each is also in Children.
    internal Node? NameSlot { get => Get<Node>(Slot.NameSlot); set => Set(Slot.NameSlot, value); }
    internal Node? InitializerSlot { get => Get<Node>(Slot.InitializerSlot); set => Set(Slot.InitializerSlot, value); }
    internal Node? TypeSlot { get => Get<Node>(Slot.TypeSlot); set => Set(Slot.TypeSlot, value); }
    internal Node? BodySlot { get => Get<Node>(Slot.BodySlot); set => Set(Slot.BodySlot, value); }
    internal Node? ExpressionSlot { get => Get<Node>(Slot.ExpressionSlot); set => Set(Slot.ExpressionSlot, value); }
    internal Node? PostfixTokenSlot { get => Get<Node>(Slot.PostfixTokenSlot); set => Set(Slot.PostfixTokenSlot, value); }     // `?` or `!` after a name
    internal Node? ColonTokenSlot { get => Get<Node>(Slot.ColonTokenSlot); set => Set(Slot.ColonTokenSlot, value); }
    internal Node? EqualsTokenSlot { get => Get<Node>(Slot.EqualsTokenSlot); set => Set(Slot.EqualsTokenSlot, value); }
    internal Node? QuestionTokenSlot { get => Get<Node>(Slot.QuestionTokenSlot); set => Set(Slot.QuestionTokenSlot, value); }    // parameters, mapped types, conditional expressions
    internal Node? DotDotDotTokenSlot { get => Get<Node>(Slot.DotDotDotTokenSlot); set => Set(Slot.DotDotDotTokenSlot, value); }
    internal Node? AsteriskTokenSlot { get => Get<Node>(Slot.AsteriskTokenSlot); set => Set(Slot.AsteriskTokenSlot, value); }
    internal Node? PropertyNameSlot { get => Get<Node>(Slot.PropertyNameSlot); set => Set(Slot.PropertyNameSlot, value); }     // BindingElement, ImportSpecifier, ExportSpecifier
    internal Node? LeftSlot { get => Get<Node>(Slot.LeftSlot); set => Set(Slot.LeftSlot, value); }
    internal Node? RightSlot { get => Get<Node>(Slot.RightSlot); set => Set(Slot.RightSlot, value); }
    internal Node? OperatorTokenSlot { get => Get<Node>(Slot.OperatorTokenSlot); set => Set(Slot.OperatorTokenSlot, value); }    // BinaryExpression
    internal Kind OperatorKind;          // PrefixUnary/PostfixUnary/TypeOperator operator; HeritageClause token
    internal Node? ConstraintSlot { get => Get<Node>(Slot.ConstraintSlot); set => Set(Slot.ConstraintSlot, value); }       // TypeParameter
    internal Node? DefaultTypeSlot { get => Get<Node>(Slot.DefaultTypeSlot); set => Set(Slot.DefaultTypeSlot, value); }      // TypeParameter
    internal Node? ImportClauseSlot { get => Get<Node>(Slot.ImportClauseSlot); set => Set(Slot.ImportClauseSlot, value); }
    internal Node? NamedBindingsSlot { get => Get<Node>(Slot.NamedBindingsSlot); set => Set(Slot.NamedBindingsSlot, value); }
    internal Node? ExportClauseSlot { get => Get<Node>(Slot.ExportClauseSlot); set => Set(Slot.ExportClauseSlot, value); }
    internal Node? ModuleSpecifierSlot { get => Get<Node>(Slot.ModuleSpecifierSlot); set => Set(Slot.ModuleSpecifierSlot, value); }
    internal Node? LabelSlot { get => Get<Node>(Slot.LabelSlot); set => Set(Slot.LabelSlot, value); }
    internal Node? StatementSlot { get => Get<Node>(Slot.StatementSlot); set => Set(Slot.StatementSlot, value); }        // loop and labeled statement body
    internal Node? ElseStatementSlot { get => Get<Node>(Slot.ElseStatementSlot); set => Set(Slot.ElseStatementSlot, value); }
    internal Node? ConditionSlot { get => Get<Node>(Slot.ConditionSlot); set => Set(Slot.ConditionSlot, value); }
    internal Node? IncrementorSlot { get => Get<Node>(Slot.IncrementorSlot); set => Set(Slot.IncrementorSlot, value); }
    internal Node? CatchClauseSlot { get => Get<Node>(Slot.CatchClauseSlot); set => Set(Slot.CatchClauseSlot, value); }
    internal Node? FinallyBlockSlot { get => Get<Node>(Slot.FinallyBlockSlot); set => Set(Slot.FinallyBlockSlot, value); }
    internal Node? VariableDeclarationSlot { get => Get<Node>(Slot.VariableDeclarationSlot); set => Set(Slot.VariableDeclarationSlot, value); } // CatchClause
    internal Node? WhenTrueSlot { get => Get<Node>(Slot.WhenTrueSlot); set => Set(Slot.WhenTrueSlot, value); }
    internal Node? WhenFalseSlot { get => Get<Node>(Slot.WhenFalseSlot); set => Set(Slot.WhenFalseSlot, value); }
    internal Node? CheckTypeSlot { get => Get<Node>(Slot.CheckTypeSlot); set => Set(Slot.CheckTypeSlot, value); }
    internal Node? ExtendsTypeSlot { get => Get<Node>(Slot.ExtendsTypeSlot); set => Set(Slot.ExtendsTypeSlot, value); }
    internal Node? TrueTypeSlot { get => Get<Node>(Slot.TrueTypeSlot); set => Set(Slot.TrueTypeSlot, value); }
    internal Node? FalseTypeSlot { get => Get<Node>(Slot.FalseTypeSlot); set => Set(Slot.FalseTypeSlot, value); }
    internal Node? TypeParameterSlot { get => Get<Node>(Slot.TypeParameterSlot); set => Set(Slot.TypeParameterSlot, value); }    // MappedType, InferType
    internal Node? ReadonlyTokenSlot { get => Get<Node>(Slot.ReadonlyTokenSlot); set => Set(Slot.ReadonlyTokenSlot, value); }    // MappedType: readonly, + or -
    internal Node? NameTypeSlot { get => Get<Node>(Slot.NameTypeSlot); set => Set(Slot.NameTypeSlot, value); }         // MappedType `as`
    internal Node? ObjectAssignmentInitializerSlot { get => Get<Node>(Slot.ObjectAssignmentInitializerSlot); set => Set(Slot.ObjectAssignmentInitializerSlot, value); } // ShorthandPropertyAssignment
    internal Node? TemplateSlotNode { get => Get<Node>(Slot.TemplateSlotNode); set => Set(Slot.TemplateSlotNode, value); }     // TaggedTemplateExpression
    internal Node? DeclarationListSlot { get => Get<Node>(Slot.DeclarationListSlot); set => Set(Slot.DeclarationListSlot, value); }  // VariableStatement
    internal bool IsExportEquals { get => (details & Detail.IsExportEquals) != 0; set => Set(Detail.IsExportEquals, value); }
    internal bool IsTypeOnly { get => (details & Detail.IsTypeOnly) != 0; set => Set(Detail.IsTypeOnly, value); }
    internal bool BindingHasTrailingComma { get => (details & Detail.BindingHasTrailingComma) != 0; set => Set(Detail.BindingHasTrailingComma, value); }
    internal List<Node>? ModifiersList { get => Get<List<Node>>(Slot.ModifiersList); set => Set(Slot.ModifiersList, value); }
    internal List<Node>? ParametersList { get => Get<List<Node>>(Slot.ParametersList); set => Set(Slot.ParametersList, value); }
    internal List<Node>? TypeParametersList { get => Get<List<Node>>(Slot.TypeParametersList); set => Set(Slot.TypeParametersList, value); }
    internal List<Node>? TypeArgumentsList { get => Get<List<Node>>(Slot.TypeArgumentsList); set => Set(Slot.TypeArgumentsList, value); }
    internal List<string>? TemplatePieces { get => Get<List<string>>(Slot.TemplatePieces); set => Set(Slot.TemplatePieces, value); } // source segments of the implicit first argument to a tag
    internal List<Node>? ArgumentsList { get => Get<List<Node>>(Slot.ArgumentsList); set => Set(Slot.ArgumentsList, value); }      // calls; ElementAccessExpression keeps its argumentExpression here
    internal List<Node>? MembersList { get => Get<List<Node>>(Slot.MembersList); set => Set(Slot.MembersList, value); }
    internal List<Node>? StatementsList { get => Get<List<Node>>(Slot.StatementsList); set => Set(Slot.StatementsList, value); }
    internal List<Node>? ElementsList { get => Get<List<Node>>(Slot.ElementsList); set => Set(Slot.ElementsList, value); }        // binding patterns, array literals, named imports/exports, tuple types
    internal List<Node>? PropertiesList { get => Get<List<Node>>(Slot.PropertiesList); set => Set(Slot.PropertiesList, value); }      // object literals
    internal List<Node>? DeclarationsList { get => Get<List<Node>>(Slot.DeclarationsList); set => Set(Slot.DeclarationsList, value); }    // VariableDeclarationList
    internal List<Node>? HeritageClausesList { get => Get<List<Node>>(Slot.HeritageClausesList); set => Set(Slot.HeritageClausesList, value); }
    internal List<Node>? TypesList { get => Get<List<Node>>(Slot.TypesList); set => Set(Slot.TypesList, value); }           // union, intersection, heritage clause
    internal List<Node>? ClausesList { get => Get<List<Node>>(Slot.ClausesList); set => Set(Slot.ClausesList, value); }         // CaseBlock
    // The sixteen syntactic modifiers are the low bits. The other flags belong to JSDoc.
    private ushort modifiers;
    internal ModifierFlags SyntacticModifierFlags
    {
        get => (ModifierFlags)modifiers;
        set => modifiers = checked((ushort)value);
    }

    // Binder data (upstream DeclarationBase, ExportableBase, LocalsContainerBase).
    internal Symbol? SymbolSlot { get => Get<Symbol>(Extra.SymbolSlot); set => Set(Extra.SymbolSlot, value); }
    internal Symbol? LocalSymbolSlot { get => Get<Symbol>(Slot.LocalSymbolSlot); set => Set(Slot.LocalSymbolSlot, value); }
    internal SymbolTable? LocalsSlot { get => Get<SymbolTable>(Slot.LocalsSlot); set => Set(Slot.LocalsSlot, value); }
    internal Node? NextContainer { get => Get<Node>(Slot.NextContainer); set => Set(Slot.NextContainer, value); }

    public Node? Name() => NameSlot;
    public Node? Initializer() => InitializerSlot;
    public Node? Type() => TypeSlot;
    public Node? Body() => BodySlot;
    public Node? Expression() => ExpressionSlot;
    // Interface bases and implemented types carry a type name. A class
    // extends clause (or an invalid type heritage expression) carries a value.
    public Node? HeritageName() => Kind == Kind.TypeReference ? NameSlot : ExpressionSlot;
    public Node? PostfixToken() => PostfixTokenSlot;
    public Node? PropertyName() => PropertyNameSlot;
    public Node? ArgumentExpression() => Kind == Kind.ElementAccessExpression ? ArgumentsList?.FirstOrDefault() : null;
    public IReadOnlyList<Node> Parameters() => ParametersList ?? (IReadOnlyList<Node>)[];
    public IReadOnlyList<Node> TypeParameters() => TypeParametersList ?? (IReadOnlyList<Node>)[];
    public IReadOnlyList<Node> TypeArguments() => TypeArgumentsList ?? (IReadOnlyList<Node>)[];
    public IReadOnlyList<Node> Statements() => StatementsList ?? (IReadOnlyList<Node>)[];
    public IReadOnlyList<Node> Members() => MembersList ?? (IReadOnlyList<Node>)[];
    public IReadOnlyList<Node>? Modifiers() => ModifiersList;
    public ModifierFlags ModifierFlags() => SyntacticModifierFlags;
    public Symbol? Symbol() => SymbolSlot;
    public Symbol? LocalSymbol() => LocalSymbolSlot;
    public SymbolTable? Locals() => LocalsSlot;

    // Upstream returns a non-nil DeclarationBase for these kinds (ast_generated.go structs
    // that embed DeclarationBase).
    public bool IsDeclarationNode() => Kind switch
    {
        Kind.ImportClause or Kind.Constructor or Kind.NamespaceExport or Kind.NamespaceExportDeclaration or
        Kind.NotEmittedTypeElement or Kind.EnumMember or Kind.TypeAliasDeclaration or Kind.BindingElement or
        Kind.MethodDeclaration or Kind.EnumDeclaration or Kind.ShorthandPropertyAssignment or Kind.FunctionType or
        Kind.ConstructorType or Kind.JsxAttributes or Kind.PropertyAssignment or Kind.CallExpression or
        Kind.PropertyDeclaration or Kind.Parameter or Kind.GetAccessor or Kind.SetAccessor or Kind.MissingDeclaration or
        Kind.SourceFile or Kind.ImportSpecifier or Kind.ModuleDeclaration or Kind.ClassExpression or
        Kind.VariableDeclaration or Kind.MethodSignature or Kind.ExportSpecifier or Kind.ClassDeclaration or
        Kind.ExportDeclaration or Kind.NamedTupleMember or Kind.PropertySignature or Kind.CallSignature or
        Kind.InterfaceDeclaration or Kind.FunctionDeclaration or Kind.SpreadAssignment or Kind.IndexSignature or
        Kind.NamespaceImport or Kind.ImportEqualsDeclaration or Kind.TypeLiteral or Kind.FunctionExpression or
        Kind.ArrowFunction or Kind.BinaryExpression or Kind.NoSubstitutionTemplateLiteral or
        Kind.ImportDeclaration or Kind.TypeParameter or Kind.JsxSpreadAttribute or Kind.MappedType or
        Kind.ClassStaticBlockDeclaration or Kind.SemicolonClassElement or Kind.ConstructSignature or
        Kind.ExportAssignment or Kind.ObjectLiteralExpression or Kind.JsxAttribute or Kind.JSTypeAliasDeclaration => true,
        _ => false,
    };

    // Upstream LocalsContainerBase holders.
    public bool IsLocalsContainer() => Kind switch
    {
        Kind.TypeAliasDeclaration or Kind.JSTypeAliasDeclaration or Kind.Block or Kind.ForStatement or Kind.SourceFile or
        Kind.ModuleDeclaration or Kind.CaseBlock or Kind.ConditionalType or Kind.CatchClause or Kind.MappedType or
        Kind.ClassStaticBlockDeclaration or Kind.ForInStatement or Kind.ForOfStatement or
        Kind.ClassDeclaration or Kind.ClassExpression => true,
        _ => Utilities.IsFunctionLikeKind(Kind),
    };

    // Upstream BodyBase holders: function-like declarations with a body.
    public bool HasBodyData() => Kind is Kind.FunctionDeclaration or Kind.FunctionExpression or Kind.ArrowFunction or
        Kind.MethodDeclaration or Kind.Constructor or Kind.GetAccessor or Kind.SetAccessor or Kind.ModuleDeclaration;

    public override string ToString()
    {
        var text = new StringBuilder().Append(Kind).Append(' ').Append(Pos).Append("..").Append(End);
        if (Text.Length > 0)
            text.Append(" '").Append(Text).Append('\'');
        return text.ToString();
    }
}

// Upstream SourceFile: the node plus the file-level facts the binder reads.
internal sealed partial class SourceFile(string fileName, string text) : Node(Kind.SourceFile, 0, text.Length)
{
    public string FileName { get; } = fileName;

    public string SourceText { get; } = text;

    // The first import or export that makes the file a module (parser's
    // setExternalModuleIndicator), or null for a script.
    public Node? ExternalModuleIndicator { get; set; }

    public bool IsDeclarationFile { get; set; }

    // For a file of JavaScript what it is to its runtime, and otherwise unsaid.
    public JavaScriptFormat Format { get; set; }

    // In a file of JavaScript what is refused where it is strict: `010`.
    public System.Collections.Immutable.ImmutableArray<Caldril.Diagnostics.Diagnostic> Sloppy { get; set; } = [];

    // The first error of a source that the parser refuses. The tree is then of what could be read around it.
    public Caldril.Diagnostics.Diagnostic? Refused { get; set; }

    public Node? EndOfFileToken { get; set; }

    // The import types, `import("./x.ts").T`, anywhere in the file.
    public IReadOnlyList<Node> ImportTypes { get; set; } = [];

    // Whether the flow of the file has a path on which a condition skips the right side of a `??`.
    internal bool HasSkippedOperands { get; set; }

    internal Lock BindLock { get; } = new();
    internal bool IsBound { get; set; }
    public int SymbolCount { get; set; }

    public List<Checking.CheckerDiagnostic> BindDiagnostics { get; } = [];

    public Node AsNode() => this;
}
