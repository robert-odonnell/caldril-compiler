// Ported from microsoft/TypeScript (revision 502a981): tsc/internal/checker/nodebuilderimpl.go
// (typeToTypeNode, typeReferenceToTypeNode, appendReferenceToType, arrayOrTupleTypeToNode, createAnonymousTypeNodeEx,
// shouldEmitTypeOfSymbol, shouldWriteTypeOfFunctionSymbol, createTypeNodeFromObjectType,
// createTypeNodesFromResolvedType, addPropertyToElementList, createMappedTypeNodeFromType,
// conditionalTypeToTypeNode, signatureToSignatureDeclarationHelper, symbolToParameterDeclaration,
// parameterToParameterDeclarationName, cloneBindingName, typePredicateToTypePredicateNodeHelper,
// indexInfoToIndexSignatureDeclarationHelper, serializeTypeForDeclaration and
// serializeReturnTypeForSignature (the reuse of a declared annotation), getPropertyNameNodeForSymbol,
// createPropertyNameNodeForIdentifierOrLiteral, symbolToTypeNode, createElidedInformationPlaceholder,
// visitAndTransformType, shouldUsePlaceholderForProperty); tsc/internal/checker/printer.go (typeToStringEx, formatUnionTypes,
// SymbolToString); tsc/internal/checker/nodebuilderscopes.go (enterSignatureScope);
// tsc/internal/checker/nodecopy.go (trackExistingEntityName, tryVisitTypeQuery);
// tsc/internal/pseudochecker/lookup.go (typeFromSingleReturnExpression, typeFromTypeAssertion,
// typeFromExpression), checker/pseudotypenodebuilder.go (pseudoTypeToNode, pseudoTypeEquivalentToType);
// tsc/internal/printer/printer.go and utilities.go (the emit of the type nodes
// those functions build: punctuation, spacing, the single-line object literal form, and
// escapeString for literals); tsc/internal/ast/precedence.go (TypePrecedence, GetTypeNodePrecedence:
// the type parenthesization rules, as printer.go's emitTypeNode applies them); tsc/internal/checker/checker.go (isOptionalParameter, isSymbolAccessible by name).
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. The node builder and the printer are fused: each function returns
// the printed text of the node upstream would build, with the node kind the parenthesizer needs.
// Simplified: symbol accessibility is decided by name resolution from the enclosing declaration
// along the parent chain and through module imports. A declared annotation is reused only
// when its type is the printed type. Selected syntactic inferences can also preserve
// source spelling. Signature scopes restore generated type parameter names after printing.

using System.Globalization;
using System.Text;
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private const int MaxSerializationLevel = 2;
    private int serializationLevel;

    private bool IsBelowMaxSerializationLevel() => serializationLevel < MaxSerializationLevel;

    internal string TypeToStringEx(Type t, Node? enclosingDeclaration, TypeFormatFlags flags)
    {
        if (!IsBelowMaxSerializationLevel())
            return "?";
        serializationLevel++;
        try
        {
            if (compilerOptions.NoErrorTruncation)
                flags |= TypeFormatFlags.NoTruncation;
            return new NodeBuilder(this, enclosingDeclaration, flags).Print(t);
        }
        finally
        {
            serializationLevel--;
        }
    }

    // `publish` is the declaration writer's (ProjectDeclarations.cs): it names a type that is not in
    // scope at the destination, or gives null; and a readonly method keeps its tag (CompilerTags.cs).
    internal (string Text, string? Refusal) AnnotationText(Type type, Node destination, Func<Symbol, SymbolFlags, string?>? publish = null)
    {
        if (!IsBelowMaxSerializationLevel())
            return ("any", "the inferred type requires recursive type serialization");
        serializationLevel++;
        try
        {
            var printer = new NodeBuilder(this, destination,
                TypeFormatFlags.UseAliasDefinedOutsideCurrentScope | TypeFormatFlags.NoTruncation, forAnnotation: true, publish);
            var text = printer.Print(type);
            return (text, printer.Refusal);
        }
        finally
        {
            serializationLevel--;
        }
    }

    internal string SymbolToString(Symbol symbol) => new NodeBuilder(this, null, TypeFormatFlags.None).SymbolName(symbol, SymbolFlags.All, typeNode: false);

    internal string SymbolToString(Symbol symbol, Node? enclosingDeclaration, SymbolFlags meaning) =>
        new NodeBuilder(this, enclosingDeclaration, TypeFormatFlags.None).SymbolName(symbol, meaning, typeNode: false);

    // isOptionalParameter
    internal bool IsOptionalParameter(Node node)
    {
        if (HasQuestionToken(node))
            return true;
        var parameters = node.Parent!.Parameters();
        if (node.Initializer() is not null)
        {
            var signature = GetSignatureFromDeclaration(node.Parent);
            return IndexOf(parameters, node) >= GetMinArgumentCount(signature);
        }
        var iife = GetImmediatelyInvokedFunctionExpression(node.Parent);
        if (iife is not null)
            return node.Type() is null && node.DotDotDotTokenSlot is null && IndexOf(parameters, node) >= GetEffectiveCallArguments(iife).Count;
        return false;
    }

    // The printed form of a type node, with the kind the parenthesizer reads.
    internal enum TypeTextKind
    {
        Other,
        Union,
        Intersection,
        Function,
        Conditional,
        TypeOperator,
        Infer,
        TypeQuery,
    }

    internal readonly record struct TypeText(string Text, TypeTextKind Kind)
    {
        public static TypeText Of(string text) => new(text, TypeTextKind.Other);
    }

    private sealed partial class NodeBuilder(Checker c, Node? enclosingDeclaration, TypeFormatFlags flags, bool forAnnotation = false,
        Func<Symbol, SymbolFlags, string?>? publish = null)
    {
        // nodebuilderimpl.go's NoTruncation has a finite text budget. Count the
        // expanded walk here because this builder materializes strings as it goes.
        private const int DefaultMaximumLength = 160;
        private const int NoTruncationMaximumLength = 1_000_000;
        private const int MaximumDepth = 128;
        private readonly int maximumLength = (flags & TypeFormatFlags.NoTruncation) != 0 ? NoTruncationMaximumLength : DefaultMaximumLength;
        private int textCost;
        private int typeDepth;
        private sealed class PrintLimitException : Exception;

        public string? Refusal { get; private set; }
        private Node? enclosingDeclaration = enclosingDeclaration;
        private TypeFormatFlags flags = flags;
        private readonly HashSet<Symbol> signatureParameters = [];
        private readonly Dictionary<int, string> typeParameterNames = [];
        private readonly HashSet<string> usedTypeParameterNames = new(StringComparer.Ordinal);
        private readonly Stack<int> namedTypeParameters = [];
        private bool GenerateTypeParameterNames => (flags & TypeFormatFlags.GenerateNamesForShadowedTypeParams) != 0;
        private readonly HashSet<int> visitedTypes = [];
        private List<Type>? inferTypeParameters;
        private readonly List<Symbol> reverseMappedStack = [];

        // ---- precedence.go ---------------------------------------------------------------------------------

        private static string ParenthesizeCheckTypeOfConditionalType(TypeText t) =>
            t.Kind is TypeTextKind.Function or TypeTextKind.Conditional ? "(" + t.Text + ")" : t.Text;

        private static string ParenthesizeExtendsTypeOfConditionalType(TypeText t) =>
            t.Kind == TypeTextKind.Conditional ? "(" + t.Text + ")" : t.Text;

        private static string ParenthesizeConstituentTypeOfUnionType(TypeText t) =>
            t.Kind is TypeTextKind.Union or TypeTextKind.Intersection ? "(" + t.Text + ")" : ParenthesizeCheckTypeOfConditionalType(t);

        private static string ParenthesizeConstituentTypeOfIntersectionType(TypeText t) =>
            t.Kind is TypeTextKind.Union or TypeTextKind.Intersection ? "(" + t.Text + ")" : ParenthesizeConstituentTypeOfUnionType(t);

        private static string ParenthesizeOperandOfTypeOperator(TypeText t) =>
            t.Kind == TypeTextKind.Intersection ? "(" + t.Text + ")" : ParenthesizeConstituentTypeOfIntersectionType(t);

        private static string ParenthesizeNonArrayTypeOfPostfixType(TypeText t) =>
            t.Kind is TypeTextKind.Infer or TypeTextKind.TypeOperator or TypeTextKind.TypeQuery ? "(" + t.Text + ")" : ParenthesizeOperandOfTypeOperator(t);

        // ---- typeToTypeNode ---------------------------------------------------------------------------------

        public string Print(Type t)
        {
            try
            {
                var text = TypeToText(t).Text;
                var hardLimit = maximumLength * 2;
                if (text.Length <= hardLimit)
                    return text;
                if (!forAnnotation)
                    return text[..(hardLimit - 3)] + "...";
                Refusal ??= "the inferred type exceeds the type printer's size limit";
                return "any";
            }
            catch (PrintLimitException)
            {
                if (forAnnotation)
                {
                    Refusal ??= "the inferred type exceeds the type printer's size limit";
                    return "any";
                }
                var name = (t.Alias?.Symbol ?? t.Symbol)?.Name;
                if (name is not null && !name.StartsWith(InternalSymbolName.Prefix, StringComparison.Ordinal))
                    return name + "<...>";
                return (t.Flags & TypeFlags.Object) != 0 ? "{ ... }" : "...";
            }
        }

        // The native signature writer truncates at expansion boundaries,
        // retaining the selected declaration's parameters and return type.
        // Keep its approximate display length separate from the hard limit
        // on building strings, including for signatures used by diagnostics.
        private bool writingSignature;
        private int approximateLength;
        private bool Truncating => writingSignature && approximateLength > DefaultMaximumLength;

        internal string SignatureForDisplay(Signature signature, Kind kind)
        {
            writingSignature = true;
            try
            {
                return SignatureToText(signature, kind, null, false);
            }
            catch (PrintLimitException)
            {
                return "...";
            }
        }

        private void ChargeText(int length)
        {
            if (length > (writingSignature ? NoTruncationMaximumLength : maximumLength) - textCost)
                throw new PrintLimitException();
            textCost += length;
        }

        private TypeText TypeToText(Type? t)
        {
            global::Caldril.Core.CompilationBudget.Checkpoint();
            ChargeText(4);
            if (typeDepth == MaximumDepth)
                return CreateElidedInformationPlaceholder();
            typeDepth++;
            try
            {
                var before = approximateLength;
                var result = TypeToTextWorker(t);
                if (writingSignature && before == approximateLength && t != c.UnknownType)
                    approximateLength += Encoding.UTF8.GetByteCount(result.Text);
                return result;
            }
            finally
            {
                typeDepth--;
            }
        }

        private TypeText TypeToTextWorker(Type? t)
        {
            var inTypeAlias = (flags & TypeFormatFlags.InTypeAlias) != 0;
            flags &= ~TypeFormatFlags.InTypeAlias;
            if (t is null)
                return TypeText.Of("any");
            t = GetNonDistributedTypeParameter(t);
            if ((flags & TypeFormatFlags.NoTypeReduction) == 0)
                t = c.GetReducedType(t);
            if ((t.Flags & TypeFlags.Any) != 0)
            {
                if (t.Alias is not null)
                    return TypeText.Of(SymbolName(t.Alias.Symbol, SymbolFlags.Type) + TypeArgumentsText(t.Alias.TypeArguments));
                return TypeText.Of(t == c.intrinsicMarkerType ? "intrinsic" : "any");
            }
            if ((t.Flags & TypeFlags.Unknown) != 0)
                return TypeText.Of("unknown");
            if ((t.Flags & TypeFlags.String) != 0)
                return TypeText.Of("string");
            if ((t.Flags & TypeFlags.Number) != 0)
                return TypeText.Of("number");
            if ((t.Flags & TypeFlags.BigInt) != 0)
                return TypeText.Of("bigint");
            if ((t.Flags & TypeFlags.Boolean) != 0 && t.Alias is null)
                return TypeText.Of("boolean");
            var expandingEnum = false;
            if ((t.Flags & TypeFlags.EnumLike) != 0)
            {
                if ((t.Symbol!.Flags & SymbolFlags.EnumMember) != 0)
                {
                    var parentSymbol = c.GetParentOfSymbol(t.Symbol)!;
                    var parentName = SymbolName(parentSymbol, SymbolFlags.Type);
                    if (c.GetDeclaredTypeOfSymbol(parentSymbol) == t)
                        return TypeText.Of(parentName);
                    var memberName = Checker.SymbolName(t.Symbol);
                    if (IsIdentifierText(memberName))
                        return TypeText.Of(parentName + "." + memberName);
                    return TypeText.Of("(typeof " + parentName + ")[" + QuoteString(memberName, escapeNonAscii: !forAnnotation) + "]");
                }
                if ((t.Flags & TypeFlags.Union) == 0)
                    return TypeText.Of(SymbolName(t.Symbol, SymbolFlags.Type));
                expandingEnum = false;
                if (true)
                    return TypeText.Of(SymbolName(t.Symbol, SymbolFlags.Type));
            }
            if ((t.Flags & TypeFlags.StringLiteral) != 0)
            {
                var value = GetStringLiteralValue(t);
                ChargeText(value.Length);
                return TypeText.Of(QuoteString(value));
            }
            if ((t.Flags & TypeFlags.NumberLiteral) != 0)
                return TypeText.Of(JsNumber.ToString(GetNumberLiteralValue(t)));
            if ((t.Flags & TypeFlags.BigIntLiteral) != 0)
                return TypeText.Of(GetBigIntLiteralValue(t) + "n");
            if ((t.Flags & TypeFlags.BooleanLiteral) != 0)
                return TypeText.Of(t == c.trueType || t == c.regularTrueType ? "true" : "false");
            if ((t.Flags & TypeFlags.UniqueESSymbol) != 0)
            {
                if ((flags & TypeFormatFlags.AllowUniqueESSymbolType) == 0 && IsSymbolAccessible(t.Symbol!, SymbolFlags.Value))
                    return new TypeText("typeof " + SymbolName(t.Symbol!, SymbolFlags.Value), TypeTextKind.TypeQuery);
                return new TypeText("unique symbol", TypeTextKind.TypeOperator);
            }
            if ((t.Flags & TypeFlags.Void) != 0)
                return TypeText.Of("void");
            if ((t.Flags & TypeFlags.Undefined) != 0)
                return TypeText.Of("undefined");
            if ((t.Flags & TypeFlags.Null) != 0)
                return TypeText.Of("null");
            if ((t.Flags & TypeFlags.Never) != 0)
                return TypeText.Of("never");
            if ((t.Flags & TypeFlags.ESSymbol) != 0)
                return TypeText.Of("symbol");
            if ((t.Flags & TypeFlags.NonPrimitive) != 0)
                return TypeText.Of("object");
            if (IsThisTypeParameter(t))
                return TypeText.Of("this");
            if (!inTypeAlias && t.Alias is { } alias && ((flags & TypeFormatFlags.UseAliasDefinedOutsideCurrentScope) != 0 ||
                HasVisibleAliasDeclaration(alias.Symbol) && IsSymbolAccessible(alias.Symbol, SymbolFlags.Type)))
            {
                var sym = alias.Symbol;
                if (alias.TypeArguments is { Count: 1 } single && sym == c.globalArrayType.Symbol)
                    return TypeText.Of(ParenthesizeNonArrayTypeOfPostfixType(TypeToText(single[0])) + "[]");
                return TypeText.Of(NamedTypeReference(sym, alias.TypeArguments));
            }
            var objectFlags = t.ObjectFlags;
            if ((objectFlags & ObjectFlags.Reference) != 0)
            {
                if (c.IsArrayOrTupleType(t))
                    return VisitAndTransformType(t, ArrayOrTupleTypeToText);
                if (t.AsTypeReference()!.Node is not null)
                    return VisitAndTransformType(t, TypeReferenceToText);
                return TypeReferenceToText(t);
            }
            if ((t.Flags & TypeFlags.TypeParameter) != 0 || (objectFlags & ObjectFlags.ClassOrInterface) != 0)
            {
                if ((t.Flags & TypeFlags.TypeParameter) != 0 && inferTypeParameters is not null && inferTypeParameters.Contains(t))
                {
                    var text = "infer " + TypeParameterName(t);
                    var constraint = c.GetConstraintOfTypeParameter(t);
                    if (constraint is not null && t.Symbol!.Declarations?.FirstOrDefault()?.ConstraintSlot is not null)
                        text += " extends " + TypeToText(constraint).Text;
                    return new TypeText(text, TypeTextKind.Infer);
                }
                if ((t.Flags & TypeFlags.TypeParameter) != 0 && GenerateTypeParameterNames && t.Symbol is not null)
                    return TypeText.Of(TypeParameterName(t));
                if (t.Symbol is not null)
                    return TypeText.Of(SymbolName(t.Symbol, SymbolFlags.Type));
                return TypeText.Of("?");
            }
            // A key union retains its keyof origin for display (profile section 3).
            var u = (t.Flags & TypeFlags.Union) != 0 ? t.AsUnionType().Origin ?? t : t;
            if ((u.Flags & TypeFlags.Index) != 0)
                return new TypeText("keyof " + ParenthesizeOperandOfTypeOperator(TypeToText(u.AsIndexType().TargetType)), TypeTextKind.TypeOperator);
            if ((u.Flags & (TypeFlags.Union | TypeFlags.Intersection)) != 0)
            {
                var types = (u.Flags & TypeFlags.Union) != 0 ? c.FormatUnionTypes(u.Types(), expandingEnum) : u.Types();
                if (types.Count == 1)
                    return TypeToText(types[0]);
                var isUnion = (u.Flags & TypeFlags.Union) != 0;
                var parts = MapTypeList(types, true, m => isUnion ?
                    ParenthesizeConstituentTypeOfUnionType(TypeToText(m)) :
                    ParenthesizeConstituentTypeOfIntersectionType(TypeToText(m)));
                return new TypeText(string.Join(isUnion ? " | " : " & ", parts), isUnion ? TypeTextKind.Union : TypeTextKind.Intersection);
            }
            if ((objectFlags & (ObjectFlags.Anonymous | ObjectFlags.Mapped)) != 0)
                return CreateAnonymousTypeNode(t);
            if ((t.Flags & TypeFlags.TemplateLiteral) != 0)
            {
                var tl = t.AsTemplateLiteralType();
                foreach (var segment in tl.Texts)
                    ChargeText(segment.Length);
                var sb = new StringBuilder("`").Append(EscapeTemplate(tl.Texts[0]));
                for (var i = 0; i < tl.TypeList.Count; i++)
                    sb.Append("${").Append(TypeToText(tl.TypeList[i]).Text).Append('}').Append(EscapeTemplate(tl.Texts[i + 1]));
                return TypeText.Of(sb.Append('`').ToString());
            }
            if ((t.Flags & TypeFlags.StringMapping) != 0)
            {
                var argument = TypeToText(t.AsStringMappingType().TargetType);
                return TypeText.Of(SymbolName(t.Symbol!, SymbolFlags.Type) + "<" + argument.Text + ">");
            }
            if ((t.Flags & TypeFlags.IndexedAccess) != 0)
            {
                var objectText = ParenthesizeNonArrayTypeOfPostfixType(TypeToText(t.AsIndexedAccessType().ObjectType));
                return TypeText.Of(objectText + "[" + TypeToText(t.AsIndexedAccessType().IndexType).Text + "]");
            }
            if ((t.Flags & TypeFlags.Conditional) != 0)
                return VisitAndTransformType(t, ConditionalTypeToText);
            if ((t.Flags & TypeFlags.Substitution) != 0)
            {
                var typeText = TypeToText(t.AsSubstitutionType().BaseType);
                if (!IsNoInferType(t))
                    return typeText;
                if (writingSignature && c.getGlobalNoInferSymbolOrNil() is { } noInfer)
                    return TypeText.Of(SymbolName(noInfer, SymbolFlags.Type) + "<" + typeText.Text + ">");
                return TypeText.Of("NoInfer<" + typeText.Text + ">");
            }
            return TypeText.Of("any");
        }

        // nodebuilderimpl.go mapToTypeNodes. A bare union keeps its ends.
        // An omitted argument list is one placeholder, regardless of arity.
        private IEnumerable<string> MapTypeList(IReadOnlyList<Type> types, bool bare, Func<Type, string> print)
        {
            if (Truncating)
            {
                if (!bare)
                {
                    yield return "...";
                    yield break;
                }
                if (types.Count > 2)
                {
                    yield return print(types[0]);
                    yield return $"... {types.Count - 2} more ...";
                    yield return print(types[^1]);
                    yield break;
                }
            }
            for (var i = 0; i < types.Count; i++)
            {
                if (Truncating && i + 3 < types.Count - 1)
                {
                    yield return $"... {types.Count - i - 1} more ...";
                    yield return print(types[^1]);
                    yield break;
                }
                if (writingSignature)
                    approximateLength += 2;
                yield return print(types[i]);
            }
        }

        // typeReferenceToTypeNode and typeToTypeNode build the arguments before
        // the name. The name's cost affects subsequent expansions, not its own
        // arguments, even though it comes first in the displayed text.
        private string NamedTypeReference(Symbol symbol, IReadOnlyList<Type>? typeArguments)
        {
            var arguments = TypeArgumentsText(typeArguments);
            return SymbolName(symbol, SymbolFlags.Type) + arguments;
        }

        private string TypeArgumentsText(IReadOnlyList<Type>? typeArguments)
        {
            if (typeArguments is not { Count: > 0 })
                return "";
            var first = true;
            return "<" + string.Join(", ", MapTypeList(typeArguments, false, argument =>
            {
                var text = TypeToText(argument);
                // The native printer permits adjacent '<' tokens. Keep the
                // conservative spelling for source edits generated by Caldril.
                var parenthesize = forAnnotation && first && text.Kind == TypeTextKind.Function && text.Text.StartsWith('<');
                first = false;
                return parenthesize ? "(" + text.Text + ")" : text.Text;
            })) + ">";
        }

        private TypeText VisitAndTransformType(Type t, Func<Type, TypeText> transform)
        {
            if (Truncating)
                return CreateElidedInformationPlaceholder();
            var typeId = t.Id;
            var isArrayOrTuple = c.IsArrayOrTupleType(t);
            if (isArrayOrTuple)
                typeId = c.CreateTypeReference(t.Target()!, [.. c.GetTypeArguments(t)]).Id;
            if (visitedTypes.Contains(typeId))
                return CreateElidedInformationPlaceholder();
            // A reverse-mapped type can keep changing its arguments. Its mapped
            // declaration still repeats across those instantiations.
            var reverseOrigin = t is ReverseMappedType { MappedType: MappedType mapped } ? mapped.Declaration : null;
            var reverseDepth = reverseOrigin is null ? 0 : reverseMappedDepth.GetValueOrDefault(reverseOrigin);
            if (reverseDepth >= 100)
                return CreateElidedInformationPlaceholder();
            var isConstructorObject = (t.ObjectFlags & ObjectFlags.Anonymous) != 0 && t.Symbol is not null && (t.Symbol.Flags & SymbolFlags.Class) != 0;
            // Instantiations of the same anonymous type share its symbol: tracking the depth per
            // symbol (or per node for deferred references and conditional types) ends the
            // circular references between them.
            object? id = (t.ObjectFlags & ObjectFlags.Reference) != 0 && t.AsTypeReference()!.Node is { } node ? node :
                (t.Flags & TypeFlags.Conditional) != 0 ? t.AsConditionalType().Root.Node :
                isArrayOrTuple ? null :
                t.Symbol is not null ? (isConstructorObject, t.Symbol) : null;
            var depth = 0;
            if (id is not null)
            {
                depth = symbolDepth.GetValueOrDefault(id);
                if (depth > 10)
                    return CreateElidedInformationPlaceholder();
                symbolDepth[id] = depth + 1;
            }
            if (reverseOrigin is not null)
                reverseMappedDepth[reverseOrigin] = reverseDepth + 1;
            visitedTypes.Add(typeId);
            try
            {
                return transform(t);
            }
            finally
            {
                visitedTypes.Remove(typeId);
                if (id is not null)
                    symbolDepth[id] = depth;
                if (reverseOrigin is not null)
                    reverseMappedDepth[reverseOrigin] = reverseDepth;
            }
        }

        private readonly Dictionary<object, int> symbolDepth = [];
        private readonly Dictionary<Node, int> reverseMappedDepth = [];

        // createElidedInformationPlaceholder: with NoTruncation, `any` with an /*elided*/ comment the
        // printer drops.
        private TypeText CreateElidedInformationPlaceholder()
        {
            if (forAnnotation)
                Refusal ??= "the inferred type contains a recursive or elided component";
            if (writingSignature)
            {
                approximateLength += 3;
                return TypeText.Of("...");
            }
            return TypeText.Of("any");
        }

        private TypeText ArrayOrTupleTypeToText(Type t)
        {
            var typeArguments = c.GetTypeArguments(t);
            var target = t.Target();
            if (target == c.globalArrayType || target == c.globalReadonlyArrayType)
            {
                if ((flags & TypeFormatFlags.WriteArrayAsGenericType) != 0)
                    return TypeText.Of((target == c.globalArrayType ? "Array<" : "ReadonlyArray<") + TypeToText(typeArguments[0]).Text + ">");
                var arrayText = ParenthesizeNonArrayTypeOfPostfixType(TypeToText(typeArguments[0])) + "[]";
                return target == c.globalArrayType ? TypeText.Of(arrayText) : new TypeText("readonly " + arrayText, TypeTextKind.TypeOperator);
            }
            var tuple = t.TargetTupleType();
            var arity = GetTypeReferenceArity(t);
            var elements = new List<string>();
            for (var i = 0; i < arity; i++)
            {
                var info = tuple.ElementInfos[i];
                var elementType = c.RemoveMissingType(typeArguments[i], (info.Flags & ElementFlags.Optional) != 0);
                // mapToTypeNodes accounts for the separator before each
                // tuple element, including the first one.
                if (writingSignature)
                    approximateLength += 2;
                var elementText = TypeToText(elementType);
                if (info.LabeledDeclaration is not null)
                {
                    var label = GetTupleElementLabel(info, null, i);
                    var text = (info.Flags & ElementFlags.Variable) != 0 ? "..." : "";
                    text += label + ((info.Flags & ElementFlags.Optional) != 0 ? "?" : "") + ": ";
                    text += (info.Flags & ElementFlags.Rest) != 0 ? ParenthesizeNonArrayTypeOfPostfixType(elementText) + "[]" : elementText.Text;
                    elements.Add(text);
                }
                else if ((info.Flags & ElementFlags.Variable) != 0)
                {
                    elements.Add("..." + ((info.Flags & ElementFlags.Rest) != 0 ? ParenthesizeNonArrayTypeOfPostfixType(elementText) + "[]" : elementText.Text));
                }
                else if ((info.Flags & ElementFlags.Optional) != 0)
                {
                    elements.Add(ParenthesizeNonArrayTypeOfPostfixType(elementText) + "?");
                }
                else
                {
                    elements.Add(elementText.Text);
                }
            }
            var tupleText = "[" + string.Join(", ", elements) + "]";
            return tuple.Readonly ? new TypeText("readonly " + tupleText, TypeTextKind.TypeOperator) : TypeText.Of(tupleText);
        }

        private TypeText TypeReferenceToText(Type t)
        {
            var typeArguments = c.GetTypeArguments(t);
            var targetInterface = t.TargetInterfaceType();
            var outerTypeParameters = targetInterface.OuterTypeParameters();
            var i = 0;
            string? result = null;
            if (outerTypeParameters.Count > 0)
            {
                var showOuterArguments = (flags & TypeFormatFlags.UseInstantiationExpressions) != 0;
                var length = outerTypeParameters.Count;
                while (i < length)
                {
                    var start = i;
                    var parent = GetParentSymbolOfTypeParameter(outerTypeParameters[i]);
                    do
                        i++;
                    while (i < length && GetParentSymbolOfTypeParameter(outerTypeParameters[i]) == parent);
                    if (!outerTypeParameters.Skip(start).Take(i - start).SequenceEqual(typeArguments.Skip(start).Take(i - start)) && parent is not null)
                    {
                        // appendReferenceToType replaces the root's arguments
                        // with those of the next segment. Build them first for
                        // the signature length budget. Only hover text retains
                        // them on the qualifier, and never on an import type.
                        var arguments = TypeArgumentsText([.. typeArguments.Skip(start).Take(i - start)]);
                        // trySymbolTable accepts an exact symbol match even
                        // when the generic owner is a value-only function.
                        var meaning = forAnnotation ? SymbolFlags.Type : SymbolFlags.Type | (parent.Flags & SymbolFlags.Function);
                        var reference = SymbolName(parent, meaning, true, out var import);
                        if (result is null && import)
                            showOuterArguments = false;
                        if (showOuterArguments)
                            reference += arguments;
                        result = result is null ? reference : result + "." + reference;
                    }
                }
            }
            var typeParameterCount = 0;
            if (typeArguments.Count > 0 && targetInterface.TypeParameters() is { Count: > 0 } typeParams)
            {
                typeParameterCount = Math.Min(typeParams.Count, typeArguments.Count);
                if (IsReferenceToType(t, c.getGlobalIterableType()) || IsReferenceToType(t, c.getGlobalIterableIteratorType()) ||
                    IsReferenceToType(t, c.getGlobalAsyncIterableType()) || IsReferenceToType(t, c.getGlobalAsyncIterableIteratorType()))
                {
                    if (t.AsTypeReference()!.Node is not { Kind: Kind.TypeReference } refNode || refNode.TypeArguments().Count < typeParameterCount)
                    {
                        while (typeParameterCount > 0)
                        {
                            var typeArgument = typeArguments[typeParameterCount - 1];
                            var defaultType = c.GetDefaultFromTypeParameter(typeParams[typeParameterCount - 1]);
                            if (defaultType is null || !c.IsTypeIdenticalTo(typeArgument, defaultType))
                                break;
                            typeParameterCount--;
                        }
                    }
                }
            }
            var finalRef = NamedTypeReference(t.Symbol!, [.. typeArguments.Skip(i).Take(Math.Max(0, typeParameterCount - i))]);
            return TypeText.Of(result is null ? finalRef : result + "." + finalRef);
        }

        private Symbol? GetParentSymbolOfTypeParameter(Type typeParameter)
        {
            var tp = typeParameter.Symbol?.Declarations?.FirstOrDefault(static d => d.Kind == Kind.TypeParameter);
            var host = tp?.Parent;
            return host is null ? null : c.GetSymbolOfNode(host);
        }

        private TypeText ConditionalTypeToText(Type t)
        {
            var ct = t.AsConditionalType();
            var checkText = ParenthesizeCheckTypeOfConditionalType(TypeToText(ct.CheckType));
            if (writingSignature)
                approximateLength += 15; // " extends " + " ? " + " : "
            var saveInferTypeParameters = inferTypeParameters;
            inferTypeParameters = ct.Root.InferTypeParameters is { Count: > 0 } infers ? [.. infers] : null;
            var bound = !forAnnotation || inferTypeParameters is null ? [] : inferTypeParameters.Select(static p => p.Symbol).OfType<Symbol>().Where(signatureParameters.Add).ToList();
            var extendsText = ParenthesizeExtendsTypeOfConditionalType(TypeToText(ct.ExtendsType));
            inferTypeParameters = saveInferTypeParameters;
            var trueText = TypeToTextOrCircularityElision(c.GetTrueTypeFromConditionalType(t));
            foreach (var symbol in bound)
                signatureParameters.Remove(symbol);
            var falseText = TypeToTextOrCircularityElision(c.GetFalseTypeFromConditionalType(t));
            return new TypeText(checkText + " extends " + extendsText + " ? " + trueText.Text + " : " + falseText.Text, TypeTextKind.Conditional);
        }

        private TypeText TypeToTextOrCircularityElision(Type t)
        {
            if ((t.Flags & TypeFlags.Union) != 0)
            {
                if (visitedTypes.Contains(t.Id))
                    return CreateElidedInformationPlaceholder();
                return VisitAndTransformType(t, TypeToText);
            }
            return TypeToText(t);
        }

        // ---- anonymous and object types ------------------------------------------------------------------------

        private TypeText CreateAnonymousTypeNode(Type t)
        {
            var symbol = t.Symbol;
            if (symbol is not null)
            {
                if ((t.ObjectFlags & ObjectFlags.InstantiationExpressionType) != 0)
                {
                    // A constituent of an intersection or union points at the same
                    // syntax as the whole. Only the whole type can reuse the query.
                    var existing = t.AsInstantiationExpressionType().Node;
                    if (existing is { Kind: Kind.TypeQuery } && c.GetTypeFromTypeNode(existing) == t)
                    {
                        if (CanReuseAnnotation(existing) && IsReusableTypeNode(existing))
                            return VisitAndTransformType(t, _ => TypeNodeToTypeText(existing));
                        // A failed name lookup in an exact instantiation query
                        // falls back to this same type inside the reuse guard.
                        // As in createAnonymousTypeNode, stop at that cycle.
                        if (!forAnnotation &&
                            existing.Expression() is { } name && IsEntityName(name) && !CanReuseTypeQuery(name))
                            return CreateElidedInformationPlaceholder();
                    }
                    return VisitAndTransformType(t, CreateTypeNodeFromObjectType);
                }
                var isInstanceType = IsClassInstanceSide(t) ? SymbolFlags.Type : SymbolFlags.Value;
                if (ShouldEmitTypeOfSymbol(symbol, t.Id))
                {
                    var name = SymbolName(symbol, isInstanceType);
                    return isInstanceType == SymbolFlags.Value ? new TypeText("typeof " + name, TypeTextKind.TypeQuery) : TypeText.Of(name);
                }
                if (visitedTypes.Contains(t.Id))
                {
                    var typeAlias = GetTypeAliasForTypeLiteral(t);
                    return typeAlias is not null ? TypeText.Of(SymbolName(typeAlias, SymbolFlags.Type)) : CreateElidedInformationPlaceholder();
                }
                return VisitAndTransformType(t, CreateTypeNodeFromObjectType);
            }
            return CreateTypeNodeFromObjectType(t);
        }

        private bool IsClassInstanceSide(Type t) =>
            t.Symbol is not null && (t.Symbol.Flags & SymbolFlags.Class) != 0 &&
            (t == c.GetDeclaredTypeOfClassOrInterface(t.Symbol) || (t.Flags & TypeFlags.Object) != 0 && (t.ObjectFlags & ObjectFlags.IsClassInstanceClone) != 0);

        private bool ShouldEmitTypeOfSymbol(Symbol symbol, int typeId)
        {
            if ((symbol.Flags & SymbolFlags.Class) != 0 && c.GetBaseTypeVariableOfClass(symbol) is null || (symbol.Flags & (SymbolFlags.Enum | SymbolFlags.ValueModule)) != 0)
                return true;
            return ShouldWriteTypeOfFunctionSymbol(symbol, typeId);
        }

        private bool ShouldWriteTypeOfFunctionSymbol(Symbol symbol, int typeId)
        {
            var isStaticMethodSymbol = (symbol.Flags & SymbolFlags.Method) != 0 && IsIdentifierText(symbol.Name) && (symbol.Declarations ?? []).Any(IsStatic);
            var isNonLocalFunctionSymbol = false;
            if ((symbol.Flags & SymbolFlags.Function) != 0)
            {
                if (symbol.Parent is not null)
                {
                    isNonLocalFunctionSymbol = true;
                }
                else
                {
                    foreach (var declaration in symbol.Declarations ?? [])
                    {
                        if (declaration.Parent?.Kind is Kind.SourceFile or Kind.ModuleBlock)
                        {
                            isNonLocalFunctionSymbol = true;
                            break;
                        }
                        if (IsFunctionExpressionOrArrowFunction(declaration) && declaration.Parent?.Kind == Kind.VariableDeclaration &&
                            declaration.Parent.Parent?.Parent?.Kind == Kind.VariableStatement && declaration.Parent.Parent.Parent.Parent?.Kind is Kind.SourceFile or Kind.ModuleBlock)
                        {
                            isNonLocalFunctionSymbol = true;
                            break;
                        }
                    }
                }
            }
            if (isStaticMethodSymbol || isNonLocalFunctionSymbol)
                return (flags & TypeFormatFlags.UseTypeOfFunction) != 0 || visitedTypes.Contains(typeId);
            return false;
        }

        private Symbol? GetTypeAliasForTypeLiteral(Type t)
        {
            if (t.Symbol is not null && (t.Symbol.Flags & SymbolFlags.TypeLiteral) != 0 && t.Symbol.Declarations is { Count: > 0 } declarations)
            {
                var node = WalkUpParenthesizedTypes(declarations[0].Parent);
                if (node?.Kind == Kind.TypeAliasDeclaration)
                    return c.GetSymbolOfDeclaration(node);
            }
            return null;
        }

        private TypeText CreateTypeNodeFromObjectType(Type t)
        {
            if (c.IsGenericMappedType(t) || (t.ObjectFlags & ObjectFlags.Mapped) != 0 && t.AsMappedType().ContainsError)
                return CreateMappedTypeNodeFromType(t);
            var resolved = c.ResolveStructuredTypeMembers(t);
            var callSigs = resolved.CallSignatures();
            var ctorSigs = resolved.ConstructSignatures();
            if (resolved.GetProperties().Count == 0 && resolved.GetIndexInfos().Count == 0)
            {
                if (callSigs.Count == 0 && ctorSigs.Count == 0)
                    return TypeText.Of("{}");
                if (callSigs.Count == 1 && ctorSigs.Count == 0)
                    return new TypeText(SignatureToText(callSigs[0], Kind.FunctionType, null, false), TypeTextKind.Function);
                if (ctorSigs.Count == 1 && callSigs.Count == 0)
                    return new TypeText(SignatureToText(ctorSigs[0], Kind.ConstructorType, null, false), TypeTextKind.Function);
            }
            var abstractSignatures = ctorSigs.Where(static s => (s.Flags & SignatureFlags.Abstract) != 0).ToList();
            if (abstractSignatures.Count > 0)
            {
                var types = abstractSignatures.Select(c.GetOrCreateTypeFromSignature).ToList();
                var typeElementCount = callSigs.Count + (ctorSigs.Count - abstractSignatures.Count) + resolved.GetIndexInfos().Count + resolved.GetProperties().Count;
                if (typeElementCount != 0)
                    types.Add(GetResolvedTypeWithoutAbstractConstructSignatures(resolved));
                return TypeToText(c.GetIntersectionType(types));
            }
            var members = CreateTypeNodesFromResolvedType(resolved);
            if (writingSignature)
                approximateLength += 2;
            return TypeText.Of(members.Count == 0 ? "{}" : "{ " + string.Join(" ", members) + " }");
        }

        private Type GetResolvedTypeWithoutAbstractConstructSignatures(StructuredType t)
        {
            var constructSignatures = t.ConstructSignatures();
            if (constructSignatures.Count == 0)
                return t;
            if (t.ObjectTypeWithoutAbstractConstructSignatures is { } cached)
                return cached;
            var nonAbstract = constructSignatures.Where(static s => (s.Flags & SignatureFlags.Abstract) == 0).ToList();
            if (nonAbstract.Count == constructSignatures.Count)
            {
                t.ObjectTypeWithoutAbstractConstructSignatures = t;
                return t;
            }
            var typeCopy = c.NewAnonymousType(t.Symbol, t.Members, [.. t.CallSignatures()], nonAbstract, [.. t.GetIndexInfos()]);
            t.ObjectTypeWithoutAbstractConstructSignatures = typeCopy;
            ((StructuredType)typeCopy).ObjectTypeWithoutAbstractConstructSignatures = typeCopy;
            return typeCopy;
        }

        private List<string> CreateTypeNodesFromResolvedType(StructuredType resolvedType)
        {
            if (Truncating)
                return ["...;"];
            var typeElements = new List<string>();
            foreach (var signature in resolvedType.CallSignatures())
                typeElements.Add(SignatureToText(signature, Kind.CallSignature, null, false) + ";");
            foreach (var signature in resolvedType.ConstructSignatures())
            {
                if ((signature.Flags & SignatureFlags.Abstract) != 0)
                    continue;
                typeElements.Add(SignatureToText(signature, Kind.ConstructSignature, null, false) + ";");
            }
            foreach (var info in resolvedType.GetIndexInfos())
                AddIndexInfoToElementList(info, (resolvedType.ObjectFlags & ObjectFlags.ReverseMapped) != 0 ? CreateElidedInformationPlaceholder() : null, typeElements);
            var properties = resolvedType.GetProperties();
            for (var i = 0; i < properties.Count; i++)
            {
                if (Truncating && i + 3 < properties.Count - 1)
                {
                    typeElements.Add($"... {properties.Count - i - 1} more ...;");
                    AddPropertyToElementList(properties[^1], typeElements);
                    break;
                }
                AddPropertyToElementList(properties[i], typeElements);
            }
            return typeElements;
        }

        private void AddPropertyToElementList(Symbol propertySymbol, List<string> typeElements)
        {
            var propertyIsReverseMapped = (c.GetCheckFlags(propertySymbol) & CheckFlags.ReverseMapped) != 0;
            var propertyType = ShouldUsePlaceholderForProperty(propertySymbol) ? c.AnyType : c.GetNonMissingTypeOfSymbol(propertySymbol);
            // A computed name belongs to the member's declaring scope. Its
            // instantiated type belongs to the scope where we print the object.
            var saveEnclosingDeclaration = enclosingDeclaration;
            enclosingDeclaration = propertySymbol.ValueDeclaration ?? propertySymbol.Declarations?.FirstOrDefault() ?? saveEnclosingDeclaration;
            var propertyName = ComputedEnumKey(propertySymbol, saveEnclosingDeclaration) ?? GetPropertyNameNodeForSymbol(propertySymbol);
            enclosingDeclaration = saveEnclosingDeclaration;
            if (writingSignature)
                approximateLength += Encoding.UTF8.GetByteCount(Checker.SymbolName(propertySymbol)) + 1;
            if ((propertySymbol.Flags & SymbolFlags.Accessor) != 0)
            {
                var writeType = c.GetWriteTypeOfSymbol(propertySymbol);
                if (!c.IsErrorType(propertyType) && !c.IsErrorType(writeType))
                {
                    var propDeclaration = GetDeclarationOfKind(propertySymbol, Kind.PropertyDeclaration);
                    if (propertyType != writeType || propertySymbol.Parent is not null && (propertySymbol.Parent.Flags & SymbolFlags.Class) != 0 && propDeclaration is null)
                    {
                        if (GetDeclarationOfKind(propertySymbol, Kind.GetAccessor) is { } getterDeclaration)
                            typeElements.Add(SignatureToText(c.GetSignatureFromDeclaration(getterDeclaration), Kind.GetAccessor, propertyName, false) + ";");
                        if (GetDeclarationOfKind(propertySymbol, Kind.SetAccessor) is { } setterDeclaration)
                            typeElements.Add(SignatureToText(c.GetSignatureFromDeclaration(setterDeclaration), Kind.SetAccessor, propertyName, false) + ";");
                        return;
                    }
                }
            }
            var optional = (propertySymbol.Flags & SymbolFlags.Optional) != 0;
            if ((propertySymbol.Flags & (SymbolFlags.Function | SymbolFlags.Method)) != 0 && c.GetPropertiesOfObjectType(propertyType).Count == 0 &&
                (publish is not null || !c.IsReadonlySymbol(propertySymbol)))
            {
                var tag = c.IsReadonlySymbol(propertySymbol) ? $"/** @{Projects.CompilerTags.ReadonlyMethod.Name} */ " : "";
                var signatures = c.GetSignaturesOfType(c.FilterType(propertyType, static u => (u.Flags & TypeFlags.Undefined) == 0), SignatureKind.Call);
                foreach (var signature in signatures)
                    typeElements.Add(tag + SignatureToText(signature, Kind.MethodSignature, propertyName + (optional ? "?" : ""), false) + ";");
                if (signatures.Count != 0 || !optional)
                    return;
            }
            string typeText;
            if (ShouldUsePlaceholderForProperty(propertySymbol))
            {
                typeText = CreateElidedInformationPlaceholder().Text;
            }
            else
            {
                if (propertyIsReverseMapped)
                    reverseMappedStack.Add(propertySymbol);
                typeText = SerializeTypeForDeclaration(propertySymbol.ValueDeclaration, propertyType, propertySymbol, saveEnclosingDeclaration);
                if (propertyIsReverseMapped)
                    reverseMappedStack.RemoveAt(reverseMappedStack.Count - 1);
            }
            var readonlyPrefix = c.IsReadonlySymbol(propertySymbol) ? "readonly " : "";
            if (writingSignature)
                approximateLength += readonlyPrefix.Length;
            typeElements.Add(readonlyPrefix + propertyName + (optional ? "?" : "") + ": " + typeText + ";");
        }

        private string GetPropertyNameNodeForSymbol(Symbol symbol)
        {
            if (symbol.ValueDeclaration?.Name() is { Kind: Kind.PrivateIdentifier } privateName)
                return privateName.Text;
            var stringNamed = symbol.Declarations is { Count: > 0 } declarations && declarations.All(IsStringNamed);
            var singleQuote = stringNamed && symbol.Declarations!.All(static d =>
                GetNameOfDeclaration(d) is { Kind: Kind.StringLiteral } n && ExpressionText(n).StartsWith('\''));
            var isMethod = (symbol.Flags & SymbolFlags.Method) != 0;
            var nameType = c.ValueSymbolLinksOf(symbol).NameType;
            if (nameType is not null)
            {
                if ((nameType.Flags & (TypeFlags.StringLiteral | TypeFlags.NumberLiteral)) != 0)
                {
                    var name = (nameType.Flags & TypeFlags.StringLiteral) != 0 ? GetStringLiteralValue(nameType) : JsNumber.ToString(GetNumberLiteralValue(nameType));
                    if (!stringNamed && name.StartsWith('-') && JsNumber.IsNumericLiteralName(name))
                        return "[" + name + "]";
                    return CreatePropertyNameNodeForIdentifierOrLiteral(name, stringNamed, singleQuote, isMethod);
                }
                if ((nameType.Flags & TypeFlags.UniqueESSymbol) != 0)
                    return "[" + UniqueSymbolExpressionText(nameType.Symbol!) + "]";
            }
            return CreatePropertyNameNodeForIdentifierOrLiteral(Checker.SymbolName(symbol), stringNamed, singleQuote, isMethod);
        }

        private bool IsStringNamed(Node declaration)
        {
            var name = GetNameOfDeclaration(declaration);
            var expression = name?.Kind switch
            {
                Kind.ComputedPropertyName => name.Expression(),
                Kind.ElementAccessExpression => name.ArgumentExpression(),
                _ => null,
            };
            return expression is null ? name?.Kind == Kind.StringLiteral : c.CheckExpressionCached(expression).IsStringLike();
        }

        private string UniqueSymbolExpressionText(Symbol symbol)
        {
            if (symbol.ValueDeclaration is { Kind: Kind.PropertySignature } d && d.Parent?.Kind == Kind.InterfaceDeclaration && d.Parent.Name()?.Text == "SymbolConstructor")
                return "Symbol." + symbol.Name;
            // symbolaccessibility.go getWithAlternativeContainers. A value
            // with the anonymous type of the declaration can qualify an
            // otherwise unnameable property, including through an import.
            if (!forAnnotation && enclosingDeclaration is not null)
            {
                var root = symbol;
                if (symbol.ValueDeclaration?.Parent is { Kind: Kind.TypeLiteral, Parent: { Kind: Kind.VariableDeclaration } owner } literal &&
                    owner.Type() == literal && owner.Name()?.Kind == Kind.Identifier &&
                    c.GetSymbolOfDeclaration(owner) is { } variable)
                    root = c.GetExportSymbolOfSymbol(variable);

                // An expression may start with a visible import, but cannot
                // synthesize an import type or qualify a type-only container
                // with globalThis. Other containers follow the normal value path.
                if (root == symbol)
                {
                    if (QualifiedImportChain(symbol, SymbolFlags.Value) is { } imported)
                        return ExpressionFromSymbolChain(imported);
                    if (ImportName(symbol, SymbolFlags.Value) is { } alias)
                        return DisplayName(alias, initial: true);
                }
                else
                {
                    var chain = GetSymbolChain(root, SymbolFlags.Value, yieldModule: true);
                    if (!IsModuleRoot(chain[0]) && IsAccessibleByName(chain[0], SymbolFlags.Value))
                    {
                        chain.Add(symbol);
                        return ExpressionFromSymbolChain(chain);
                    }
                }
            }
            return SymbolName(symbol, SymbolFlags.Value, typeNode: false);
        }

        private string CreatePropertyNameNodeForIdentifierOrLiteral(string name, bool stringNamed, bool singleQuote, bool isMethod)
        {
            // classifyPropertyName: a method named new must remain distinct
            // from a construct signature when the display is parsed again.
            if (!(isMethod && name == "new") && IsIdentifierText(name))
                return name;
            if (!stringNamed && JsNumber.IsNumericLiteralName(name) && JsNumber.FromString(name) >= 0)
                return name;
            return QuoteString(name, singleQuote ? '\'' : '"', escapeNonAscii: !forAnnotation);
        }

        private TypeText CreateMappedTypeNodeFromType(Type t)
        {
            var modifiers = GetMappedTypeModifiers(t);
            var readonlyText = (modifiers & MappedTypeModifiers.IncludeReadonly) != 0 ? "readonly " : (modifiers & MappedTypeModifiers.ExcludeReadonly) != 0 ? "-readonly " : "";
            var questionText = (modifiers & MappedTypeModifiers.IncludeOptional) != 0 ? "?" : (modifiers & MappedTypeModifiers.ExcludeOptional) != 0 ? "-?" : "";
            string constraintText;
            if (IsMappedTypeWithKeyofConstraintDeclaration(t))
                constraintText = "keyof " + ParenthesizeOperandOfTypeOperator(TypeToText(c.GetModifiersTypeFromMappedType(t)));
            else
                constraintText = TypeToText(c.GetConstraintTypeFromMappedType(t)).Text;
            var typeParameter = c.GetTypeParameterFromMappedType(t);
            var nameType = c.GetNameTypeFromMappedType(t);
            // The mapped type declares its key, which the name and the member can use wherever the type is written.
            var binds = forAnnotation && signatureParameters.Add(typeParameter.Symbol!);
            var nameText = nameType is not null ? " as " + TypeToText(nameType).Text : "";
            var templateType = c.RemoveMissingType(c.GetTemplateTypeFromMappedType(t), (modifiers & MappedTypeModifiers.IncludeOptional) != 0);
            var templateText = TypeToText(templateType).Text;
            if (binds)
                signatureParameters.Remove(typeParameter.Symbol!);
            return TypeText.Of("{ " + readonlyText + "[" + Checker.SymbolName(typeParameter.Symbol!) + " in " + constraintText + nameText + "]" + questionText + ": " + templateText + "; }");
        }

        // ---- signatures ---------------------------------------------------------------------------------------

        // A value parameter and a type parameter of the same name can
        // share a symbol. In an instantiated signature the parameter's
        // symbol can be fresh, hiding the original type parameter.
        private readonly List<Symbol> parameterTypeBindings = [];

        private readonly Stack<Signature> signatureScopes = [];

        internal string SignatureToText(Signature signature, Kind kind, string? name, bool _)
        {
            if (enclosingDeclaration is null || signature.Declaration is null)
                return PrintScopedSignature(signature, kind, name);
            signatureScopes.Push(signature);
            try { return PrintScopedSignature(signature, kind, name); }
            finally { signatureScopes.Pop(); }
        }

        private string PrintScopedSignature(Signature signature, Kind kind, string? name)
        {
            // enterSignatureScope in nodebuilderscopes.go. Nested signatures
            // see outer names, while sibling overloads choose independently.
            if (GenerateTypeParameterNames)
            {
                var mark = namedTypeParameters.Count;
                var bindingMark = parameterTypeBindings.Count;
                try
                {
                    // enterNewScope registers every name before serializing
                    // constraints, which can refer to later parameters.
                    if (enclosingDeclaration is not null && signature.Declaration is not null)
                    {
                        foreach (var value in signature.Parameters)
                            if ((value.Flags & SymbolFlags.TypeParameter) != 0)
                                parameterTypeBindings.Add(value);
                        foreach (var parameter in signature.TypeParameters ?? [])
                            TypeParameterName(parameter);
                    }
                    return PrintSignature(signature, kind, name);
                }
                finally
                {
                    parameterTypeBindings.RemoveRange(bindingMark, parameterTypeBindings.Count - bindingMark);
                    while (namedTypeParameters.Count > mark)
                    {
                        var id = namedTypeParameters.Pop();
                        usedTypeParameterNames.Remove(typeParameterNames[id]);
                        typeParameterNames.Remove(id);
                    }
                }
            }
            if (!forAnnotation || signature.TypeParameters is not { Count: > 0 } parameters)
                return PrintSignature(signature, kind, name);
            var bound = parameters.Select(p => p.Symbol).OfType<Symbol>().Where(signatureParameters.Add).ToList();
            try { return PrintSignature(signature, kind, name); }
            finally { foreach (var symbol in bound) signatureParameters.Remove(symbol); }
        }

        private string PrintSignature(Signature signature, Kind kind, string? name)
        {
            if (writingSignature)
                approximateLength += 3;
            var sb = new StringBuilder();
            if (kind == Kind.ConstructorType && (signature.Flags & SignatureFlags.Abstract) != 0)
                sb.Append("abstract ");
            switch (kind)
            {
                case Kind.ConstructorType:
                case Kind.ConstructSignature:
                    sb.Append("new ");
                    break;
                case Kind.GetAccessor:
                    sb.Append("get ").Append(name);
                    break;
                case Kind.SetAccessor:
                    sb.Append("set ").Append(name);
                    break;
                case Kind.MethodSignature:
                    sb.Append(name);
                    break;
            }
            if (signature.TypeParameters is { Count: > 0 } typeParameters)
                sb.Append('<').Append(string.Join(", ", typeParameters.Select(TypeParameterToDeclaration))).Append('>');
            var parameters = new List<string>();
            // enterSignatureScope: the parameters of the first expansion (getExpandedParameters),
            // unless a rest parameter comes before the last.
            var expandedParams = c.GetExpandedParameters(signature, true)[0];
            var useOriginal = expandedParams.Any(p => p != expandedParams[^1] && (c.GetCheckFlags(p) & CheckFlags.RestParameter) != 0);
            foreach (var parameter in useOriginal ? signature.Parameters : expandedParams)
                parameters.Add(SymbolToParameterDeclaration(parameter));
            // The builder visits 'this' after ordinary parameters, then prepends it.
            if ((flags & TypeFormatFlags.OmitThisParameter) == 0 && signature.ThisParameter is { } thisParameter)
                parameters.Insert(0, SymbolToParameterDeclaration(thisParameter));
            sb.Append('(').Append(string.Join(", ", parameters)).Append(')');
            if (kind == Kind.SetAccessor)
                return sb.ToString();
            var returnText = SerializeReturnTypeForSignature(signature);
            if (kind is Kind.FunctionType or Kind.ConstructorType)
                sb.Append(" => ").Append(returnText);
            else
                sb.Append(": ").Append(returnText);
            return sb.ToString();
        }

        private string TypeParameterName(Type parameter)
        {
            if (parameter.Symbol is not { } symbol)
                return "T";
            var raw = Checker.SymbolName(symbol);
            if (!GenerateTypeParameterNames)
                return raw;
            if (typeParameterNames.TryGetValue(parameter.Id, out var existing))
                return existing;
            var name = raw;
            var suffix = 0;
            while (usedTypeParameterNames.Contains(name) || ShadowsTypeParameter(name, symbol))
            {
                c.ThrowIfCancellationRequested();
                name = raw + "_" + (++suffix).ToString(CultureInfo.InvariantCulture);
            }
            typeParameterNames.Add(parameter.Id, name);
            usedTypeParameterNames.Add(name);
            namedTypeParameters.Push(parameter.Id);
            return name;
        }

        private bool ShadowsTypeParameter(string name, Symbol symbol)
        {
            for (var i = parameterTypeBindings.Count - 1; i >= 0; i--)
                if (parameterTypeBindings[i].Name == name)
                    return parameterTypeBindings[i] != symbol;
            return c.ResolveName(enclosingDeclaration, name, SymbolFlags.Type, null, false, false) is { } visible &&
                (visible.Flags & SymbolFlags.TypeParameter) != 0 && visible != symbol;
        }

        private string TypeParameterToDeclaration(Type typeParameter)
        {
            var sb = new StringBuilder();
            var declaration = typeParameter.Symbol?.Declarations?.FirstOrDefault(static d => d.Kind == Kind.TypeParameter);
            if (declaration is not null && HasSyntacticModifier(declaration, ModifierFlags.Const))
                sb.Append("const ");
            if (declaration is not null && HasSyntacticModifier(declaration, ModifierFlags.In))
                sb.Append("in ");
            if (declaration is not null && HasSyntacticModifier(declaration, ModifierFlags.Out))
                sb.Append("out ");
            sb.Append(TypeParameterName(typeParameter));
            var constraint = c.GetConstraintOfTypeParameter(typeParameter);
            if (constraint is not null)
                sb.Append(" extends ").Append(TypeToTextWithPossibleReusableTypeNode(constraint, GetConstraintDeclaration(typeParameter),
                    typeParameter.AsTypeParameter().MapperField));
            var defaultType = c.GetDefaultFromTypeParameter(typeParameter);
            if (defaultType is not null)
                sb.Append(" = ").Append(TypeToText(defaultType).Text);
            return sb.ToString();
        }

        private string SymbolToParameterDeclaration(Symbol parameterSymbol)
        {
            var parameterDeclaration = parameterSymbol.ValueDeclaration is { Kind: Kind.Parameter } d ? d : null;
            var isOptional = parameterDeclaration is not null && c.IsOptionalParameter(parameterDeclaration) || (c.GetCheckFlags(parameterSymbol) & CheckFlags.OptionalParameter) != 0;
            var typeText = SerializeParameterType(parameterSymbol, parameterDeclaration, isOptional);
            var isRest = parameterDeclaration?.DotDotDotTokenSlot is not null || (c.GetCheckFlags(parameterSymbol) & CheckFlags.RestParameter) != 0;
            var name = parameterDeclaration?.Name() is { } n ? ParameterNameText(n) : parameterSymbol.Name;
            if (writingSignature)
                approximateLength += Encoding.UTF8.GetByteCount(parameterSymbol.Name) + 3;
            return (isRest ? "..." : "") + name + (isOptional ? "?" : "") + ": " + typeText;
        }

        // emitsupport.go requiresAddingImplicitUndefinedWorker and
        // nodebuilderimpl.go serializeTypeForDeclaration. A default before
        // a required parameter accepts undefined at the call site even when
        // the parameter has a narrower type inside the function.
        private string SerializeParameterType(Symbol symbol, Node? parameter, bool optional)
        {
            var type = c.GetTypeOfSymbol(symbol);
            if (parameter is null)
                return SerializeTypeForDeclaration(null, type, symbol, enclosingDeclaration);
            var initializer = parameter.Initializer();
            var property = HasSyntacticModifier(parameter, ModifierFlags.ParameterPropertyModifier);
            var addUndefined = c.strictNullChecks && (optional
                ? property && initializer is null
                : initializer is not null && (!property || IsFunctionLikeDeclaration(enclosingDeclaration)));
            var annotation = parameter.Type();
            if (addUndefined && annotation is not null)
            {
                var declared = c.GetTypeFromTypeNode(annotation);
                addUndefined = !c.IsErrorType(declared) && !ContainsUndefinedType(declared);
            }
            if (addUndefined)
                type = c.GetOptionalType(type, false);

            // Preserve a written alias or assertion only if it describes
            // the instantiated parameter. Keep unions flat and parenthesize
            // function and intersection types before appending undefined.
            var written = annotation;
            if (written is null && initializer is not null && IsTypeAssertion(initializer))
                written = SkipParentheses(initializer).Type();
            var requiredDefault = c.strictNullChecks && initializer is not null && !optional;
            if (enclosingDeclaration is not null && written is not null && (requiredDefault || addUndefined || annotation is null) &&
                CanReuseAnnotation(written) && IsReusableTypeNode(written))
            {
                var original = c.GetTypeFromTypeNode(written);
                var appendUndefined = requiredDefault && !TypeNodeCouldReferToUndefined(written) ||
                    addUndefined && original != type && !ContainsUndefinedType(original);
                if (appendUndefined && c.GetOptionalType(original, false) == type)
                {
                    var part = TypeNodeToTypeText(written);
                    return (part.Kind == TypeTextKind.Union ? part.Text : ParenthesizeConstituentTypeOfUnionType(part)) + " | undefined";
                }
                if (original == type)
                    return TypeNodeToText(written);
            }
            return SerializeTypeForDeclaration(parameter, type, symbol, enclosingDeclaration);
        }

        // pseudochecker/lookup.go typeNodeCouldReferToUndefined. Decide
        // whether to form a written union before checking its equivalence.
        // An intersection needs every constituent to admit undefined here,
        // even if semantic reduction later removes an unknown constituent.
        private static bool TypeNodeCouldReferToUndefined(Node type)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            type = SkipTypeParentheses(type);
            return type.Kind switch
            {
                Kind.IntersectionType => (type.TypesList ?? []).All(TypeNodeCouldReferToUndefined),
                Kind.UnionType => (type.TypesList ?? []).Any(TypeNodeCouldReferToUndefined),
                Kind.TypeReference or Kind.IndexedAccessType or Kind.TypeQuery or Kind.OptionalType or
                    Kind.RestType or Kind.ImportType or Kind.ConditionalType or Kind.TypeOperator or
                    Kind.TypePredicate or Kind.UndefinedKeyword => true,
                _ => false,
            };
        }

        // parameterToParameterDeclarationName and cloneBindingName (initializers elided).
        private string ParameterNameText(Node name)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (name.Kind is not (Kind.ObjectBindingPattern or Kind.ArrayBindingPattern))
                return name.Text;
            var elements = name.ElementsList ?? [];
            var text = string.Join(", ", elements.Select(BindingElementText));
            if (name.BindingHasTrailingComma)
                text += ",";
            if (name.Kind == Kind.ArrayBindingPattern)
                return "[" + text + "]";
            return elements.Count == 0 ? "{}" : "{ " + text + " }";
        }

        private string BindingElementText(Node element)
        {
            if (element.Name() is null)
                return "";
            var text = element.DotDotDotTokenSlot is not null ? "..." : "";
            if (element.PropertyName() is { } propertyName)
                text += PropertyNameText(propertyName) + ": ";
            return text + ParameterNameText(element.Name()!);
        }

        private string PropertyNameText(Node name) => name.Kind switch
        {
            Kind.StringLiteral => ExpressionText(name),
            Kind.ComputedPropertyName => "[" + ComputedNameExpressionText(name.Expression()!) + "]",
            _ => name.Text,
        };

        private static string ExpressionText(Node expression)
        {
            var text = GetSourceFileOfNode(expression).SourceText;
            var start = SkipTriviaAt(text, expression.Pos);
            return text[start..expression.End];
        }

        // A single return assertion can supply the written alias or
        // computed property names even when the checker reduces them.
        private Node? SingleReturnAssertion(Node declaration)
        {
            if (forAnnotation ||
                declaration.Kind is not (Kind.FunctionDeclaration or Kind.MethodDeclaration or Kind.FunctionExpression or
                    Kind.ArrowFunction or Kind.GetAccessor) || GetFunctionFlags(declaration) != FunctionFlags.Normal ||
                declaration.Body() is not { } body)
                return null;
            Node? result = body;
            if (IsBlock(body))
            {
                result = null;
                if (ForEachReturnStatement(body, statement =>
                {
                    if (statement.Parent != body || result is not null)
                        return true;
                    result = statement.Expression();
                    return false;
                }))
                    return null;
            }
            if (result is null)
                return null;
            result = SkipParentheses(result);
            if (!IsAssertionExpression(result))
                return null;
            var type = result.Type();
            return type is { Kind: Kind.TypeLiteral } ||
                type is { Kind: Kind.TypeReference } && !IsConstTypeReference(type) ? type : null;
        }

        private string SerializeReturnTypeForSignature(Signature signature)
        {
            var typePredicate = c.GetTypePredicateOfSignature(signature);
            if (typePredicate is not null)
            {
                // Compare the predicate's target, not the boolean return type.
                // An instantiated signature can still point to the generic
                // declaration even after its predicate has been specialized.
                var written = signature.Declaration?.Type();
                return TypePredicateToText(typePredicate, written?.Kind == Kind.TypePredicate ? written.Type() : null);
            }
            var returnType = c.GetReturnTypeOfSignature(signature);
            if (enclosingDeclaration is not null && signature.Declaration is { } declaration &&
                (declaration.Type() ?? SingleReturnAssertion(declaration)) is { } annotation &&
                annotation.Kind is not (Kind.TypePredicate) && CanReuseAnnotation(annotation) && IsReusableTypeNode(annotation) && c.GetTypeFromTypeNode(annotation) == returnType)
                return TypeNodeToText(annotation);
            return TypeToText(returnType).Text;
        }

        internal string TypePredicateToText(TypePredicate predicate, Node? written = null)
        {
            var assertsPrefix = predicate.Kind is TypePredicateKind.AssertsThis or TypePredicateKind.AssertsIdentifier ? "asserts " : "";
            var parameterName = predicate.Kind is TypePredicateKind.Identifier or TypePredicateKind.AssertsIdentifier ? predicate.ParameterName : "this";
            if (predicate.Type is not { } target)
                return assertsPrefix + parameterName;
            var text = enclosingDeclaration is not null && written is not null && CanReuseAnnotation(written)
                ? TypeToTextWithPossibleReusableTypeNode(target, written)
                : TypeToText(target).Text;
            return assertsPrefix + parameterName + " is " + text;
        }

        private string IndexInfoToText(IndexInfo indexInfo, TypeText? typeNode)
        {
            var name = (indexInfo.Declaration is { } d && d.Parameters().Count > 0 ? d.Parameters()[0].Name()?.Text : null) ?? "x";
            return (indexInfo.IsReadonly ? "readonly " : "") + "[" + name + ": " + TypeToText(indexInfo.KeyType).Text + "]: " + (typeNode ?? TypeToText(indexInfo.ValueType)).Text;
        }

        private const int MaxReverseMappedNestingInspectionDepth = 3;

        // shouldUsePlaceholderForProperty. typeToString's flags always include AllowAnonymousIdentifier
        // (nodebuilder.FlagsIgnoreErrors), so reverse mapped type placeholders are always used here.
        private bool ShouldUsePlaceholderForProperty(Symbol propertySymbol)
        {
            // Use placeholders for reverse mapped types we've either
            // (1) already descended into, or
            // (2) are nested reverse mappings within a mapping over a non-anonymous type, or
            // (3) are deeply nested properties that originate from the same mapped type.
            // Condition (2) is a restriction mostly just to
            // reduce the blowup in printback size from doing, eg, a deep reverse mapping over `Window`.
            // Since anonymous types usually come from expressions, this allows us to preserve the output
            // for deep mappings which likely come from expressions, while truncating those parts which
            // come from mappings over library functions.
            // Condition (3) limits printing of possibly infinitely deep reverse mapped types.
            if ((c.GetCheckFlags(propertySymbol) & CheckFlags.ReverseMapped) == 0)
                return false;
            // (1)
            if (reverseMappedStack.Contains(propertySymbol))
                return true;
            // (2)
            if (reverseMappedStack.Count > 0)
            {
                var last = reverseMappedStack[^1];
                if (c.reverseMappedSymbolLinks.TryGetValue(last, out var links))
                {
                    var propertyType = links.PropertyType;
                    if (propertyType is not null && (propertyType.ObjectFlags & ObjectFlags.Anonymous) == 0)
                        return true;
                }
            }
            // (3) - we only inspect the last MAX_REVERSE_MAPPED_NESTING_INSPECTION_DEPTH elements of the
            // stack for approximate matches to catch tight infinite loops
            if (reverseMappedStack.Count < MaxReverseMappedNestingInspectionDepth)
                return false;
            if (!c.reverseMappedSymbolLinks.TryGetValue(propertySymbol, out var propertyLinks))
                return false;
            var propMappedType = propertyLinks.MappedType;
            if (propMappedType?.Symbol is null)
                return false;
            for (var i = 0; i < reverseMappedStack.Count; i++)
            {
                if (i > MaxReverseMappedNestingInspectionDepth)
                    break;
                var prop = reverseMappedStack[reverseMappedStack.Count - 1 - i];
                if (c.reverseMappedSymbolLinks.TryGetValue(prop, out var links) && links.MappedType is { } mappedType && mappedType.Symbol == propMappedType.Symbol)
                    return true;
            }
            return false;
        }

        private TypeMapper? annotationMapper;

        // typeToTypeNodeHelperWithPossibleReusableTypeNode and nodecopy.go.
        // Reuse the written shape of a constraint if it still denotes the
        // instantiated type. Substitute remapped references inside that shape.
        private string TypeToTextWithPossibleReusableTypeNode(Type t, Node? typeNode, TypeMapper? mapper = null)
        {
            if (typeNode is null || !IsReusableTypeNode(typeNode) || c.InstantiateType(c.GetTypeFromTypeNode(typeNode), mapper) != t)
                return TypeToText(t).Text;
            var oldMapper = annotationMapper;
            var startLength = approximateLength;
            annotationMapper = mapper;
            try
            {
                var text = TypeNodeToText(typeNode);
                // tryReuseExistingNodeHelper discards speculative visitor
                // costs and charges only the original source range.
                if (writingSignature && GetSourceFileOfNode(typeNode) is { } file &&
                    typeNode.Pos >= 0 && typeNode.End >= typeNode.Pos && typeNode.End <= file.SourceText.Length)
                    approximateLength = startLength + Encoding.UTF8.GetByteCount(file.SourceText.AsSpan(typeNode.Pos, typeNode.End - typeNode.Pos));
                return text;
            }
            finally
            {
                annotationMapper = oldMapper;
            }
        }

        // serializeTypeForDeclaration: a declared annotation whose type is the type being printed is
        // printed as written.
        private string SerializeTypeForDeclaration(Node? declaration, Type t, Symbol symbol, Node? enclosing)
        {
            // A mapped property has declarations but no ValueDeclaration.
            // As in serializeTypeForDeclaration, try its original annotation.
            if (!forAnnotation)
                declaration ??= symbol.ValueDeclaration ?? symbol.Declarations?.FirstOrDefault();
            // A recursive property can name its owner via typeof. For
            // display, reuse that name only if it still denotes the same
            // value (CanReuseTypeQuery). Source edits keep the recursion guard.
            if (enclosing is not null && declaration?.Type() is { } annotation &&
                (annotation.Kind != Kind.TypeQuery || declaration.Kind is not (Kind.PropertySignature or Kind.PropertyDeclaration) ||
                 !forAnnotation && annotation.Expression() is { } name &&
                 GetFirstIdentifier(name).Text != "this" && !c.IsErrorType(t)) &&
                CanReuseAnnotation(annotation))
            {
                // A mapped symbol can be optional even when the original
                // property is required, or is a method returning this type.
                var property = declaration.Kind is Kind.PropertySignature or Kind.PropertyDeclaration;
                var isOptional = declaration.Kind == Kind.Parameter ? c.IsOptionalParameter(declaration) :
                    !forAnnotation
                        ? property && IsOptionalDeclaration(declaration)
                        : (symbol.Flags & SymbolFlags.Optional) != 0;
                var reusable = IsReusableTypeNode(annotation);
                var optionalProperty = !forAnnotation &&
                    c.strictNullChecks && property && isOptional;
                if (reusable || optionalProperty && annotation.Kind == Kind.TypeLiteral)
                {
                    var annotated = c.GetTypeFromTypeNode(annotation);
                    // pseudoTypeEquivalentToType compares the original optional
                    // property against its read type with undefined removed,
                    // even when exact optional properties distinguish missing.
                    if (optionalProperty && annotated != t)
                    {
                        var present = c.GetTypeWithFacts(t, TypeFacts.NEUndefined);
                        if (annotated == present || (present.Flags & annotated.Flags & TypeFlags.Union) != 0 &&
                            c.IsTypeIdenticalTo(annotated, present))
                        {
                            // nodecopy.go reuseTypeNode falls back to the type
                            // of the annotation if e.g. a key is out of scope.
                            return reusable ? TypeNodeToText(annotation) : TypeToText(annotated).Text;
                        }
                    }
                    if (reusable && (annotated == t || isOptional && c.strictNullChecks && c.GetOptionalType(annotated, property) == t))
                        return TypeNodeToText(annotation);
                }
            }
            if (!forAnnotation && enclosing is not null &&
                declaration is { Kind: Kind.PropertyAssignment, InitializerSlot: { } initializer } &&
                (t.ObjectFlags & ObjectFlags.RequiresWidening) == 0)
            {
                if ((t.Flags & TypeFlags.StringLiteral) != 0 && (t.Flags & TypeFlags.EnumLiteral) == 0 &&
                    StringInitializerText(initializer, t) is { } literal)
                    return literal;
                if (IsTupleType(t) && ConstStringTupleText(initializer, t) is { } tuple)
                    return tuple;
            }
            return TypeToText(t).Text;
        }

        // A copied literal retains the source quotes and escapes. Use
        // the inferred type for contextual widening and substituted values.
        private string? StringInitializerText(Node initializer, Type type)
        {
            var value = SkipParentheses(initializer);
            if (IsAssertionExpression(value) && value.Type() is { Kind: Kind.LiteralType } assertion &&
                assertion.Expression() is { Kind: Kind.StringLiteral } asserted)
                value = asserted;
            else
            {
                if (IsConstAssertion(value))
                    value = SkipParentheses(value.Expression()!);
                if (value.Kind is not (Kind.StringLiteral or Kind.NoSubstitutionTemplateLiteral) || !c.IsConstContext(value))
                    return null;
            }
            if (value.Text != GetStringLiteralValue(type))
                return null;
            ChargeText(value.End - value.Pos);
            return ExpressionText(value);
        }

        // pseudochecker/lookup.go typeFromArrayLiteral and
        // pseudotypenodebuilder.go pseudoTypeEquivalentToType. A const
        // tuple's own string literals keep their spelling only when its
        // initializer accounts for every element in the inferred type.
        private string? ConstStringTupleText(Node initializer, Type t)
        {
            var target = t.TargetTupleType();
            if (!target.Readonly || (target.CombinedFlags & ElementFlags.NonRequired) != 0)
                return null;
            var value = SkipParentheses(initializer);
            if (IsConstAssertion(value))
                value = SkipParentheses(value.Expression()!);
            if (value.Kind != Kind.ArrayLiteralExpression || value.ElementsList is not { Count: > 0 } elements ||
                !c.IsConstContext(value) || FindAncestor(value.Parent, static n =>
                    n.Kind is Kind.CallExpression or Kind.SatisfiesExpression or Kind.JsxElement or Kind.JsxExpression ||
                    (n.Kind is Kind.VariableDeclaration or Kind.Parameter or Kind.PropertyDeclaration || IsAssertionExpression(n)) &&
                        n.Type() is not null && !IsConstAssertion(n)) is not null)
                return null;
            var types = c.GetTypeArguments(t);
            if (elements.Count != types.Count)
                return null;
            for (var i = 0; i < elements.Count; i++)
                if (elements[i].Kind != Kind.StringLiteral || (types[i].Flags & TypeFlags.StringLiteral) == 0 ||
                    GetStringLiteralValue(types[i]) != elements[i].Text)
                    return null;
            ChargeText(value.End - value.Pos);
            return "readonly [" + string.Join(", ", elements.Select(ExpressionText)) + "]";
        }

        // ---- the printer over declared type nodes ---------------------------------------------------------------

        // A parameter or result annotation belongs to its declaring scope. Reuse it
        // only when its identifiers still denote the same declarations at the edit.
        private bool CanReuseAnnotation(Node node)
        {
            if (!forAnnotation)
                return true;
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (node.Kind == Kind.Identifier && c.GetSymbolAtLocation(node, true) is { } original)
            {
                var visible = c.ResolveName(enclosingDeclaration!, node.Text, SymbolFlags.Type | SymbolFlags.Value, null, false, false);
                return visible != null && c.GetExportSymbolOfSymbol(visible) == c.GetExportSymbolOfSymbol(original);
            }
            return node.Children.All(CanReuseAnnotation);
        }

        // The leftmost name in a copied type query must still denote the
        // same value. An instantiated parameter can have the same name and
        // declaration as the original parameter but a different symbol.
        private bool CanReuseTypeQuery(Node name)
        {
            if (enclosingDeclaration is null)
                return true;
            var first = GetFirstIdentifier(name);
            if (first.Text == "this")
                return true;
            var original = c.ResolveEntityName(first, SymbolFlags.Value, true, true, null);
            if (original is null)
                return true;
            // A function declared in a block resolves lexically inside the
            // block, but cannot be named in a declaration outside it.
            if (!forAnnotation &&
                original.Declarations?.Any(static d => d.Kind == Kind.FunctionDeclaration &&
                    d.Parent?.Kind is Kind.Block or Kind.CaseBlock or Kind.CaseClause or Kind.DefaultClause) == true)
                return false;
            Symbol? visible = null;
            foreach (var scope in signatureScopes)
                if ((visible = scope.Parameters.FirstOrDefault(p => p.Name == first.Text)) is not null)
                    break;
            visible ??= c.ResolveEntityName(first, SymbolFlags.Value, true, true, enclosingDeclaration);
            return visible is not null && visible != c.unknownSymbol &&
                c.GetSymbolIfSameReference(c.GetExportSymbolOfValueSymbolIfExported(visible)!,
                    c.GetExportSymbolOfValueSymbolIfExported(original)!) is not null;
        }

        // emitsupport.go hasVisibleDeclarations. A block-local alias can
        // resolve at the query position but cannot be made visible in a
        // declaration. File and namespace declarations have visible parents.
        private bool HasVisibleAliasDeclaration(Symbol symbol) =>
            enclosingDeclaration is null || symbol.Declarations?.Any(static declaration =>
                IsTypeAlias(declaration) && declaration.Parent?.Kind is Kind.Block or Kind.CaseBlock or Kind.CaseClause or Kind.DefaultClause) != true;

        // nodecopy.go applies the same visibility test to copied annotations.
        private bool CanReuseTypeReference(Node node)
        {
            if (enclosingDeclaration is null || (flags & TypeFormatFlags.UseAliasDefinedOutsideCurrentScope) != 0)
                return true;
            var symbol = c.SymbolNodeLinksOf(node).ResolvedSymbol ?? c.ResolveTypeReferenceName(node, SymbolFlags.Type, true);
            return (symbol.Flags & SymbolFlags.TypeAlias) == 0 ||
                HasVisibleAliasDeclaration(symbol) && CanReuseModuleAlias(symbol, node);
        }

        private bool IsReusableTypeNode(Node node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            return node.Kind switch
            {
                Kind.AnyKeyword or Kind.UnknownKeyword or Kind.NumberKeyword or Kind.BigIntKeyword or Kind.ObjectKeyword or Kind.BooleanKeyword or
                Kind.StringKeyword or Kind.SymbolKeyword or Kind.VoidKeyword or Kind.UndefinedKeyword or Kind.NeverKeyword or Kind.ThisType => true,
                Kind.LiteralType => node.Expression()?.Kind is Kind.StringLiteral or Kind.NumericLiteral or Kind.TrueKeyword or Kind.FalseKeyword or Kind.NullKeyword or Kind.BigIntLiteral or Kind.PrefixUnaryExpression,
                Kind.TemplateLiteralType => node.Children.Count > 1 && node.Children[0].Kind == Kind.TemplateHead &&
                    node.Children.Skip(1).All(span => span.Kind == Kind.TemplateLiteralTypeSpan &&
                        span.Type() is { } substitution && IsReusableTypeNode(substitution)),
                Kind.TypeReference => CanReuseTypeReference(node) && node.TypeArguments().All(IsReusableTypeNode),
                Kind.ImportType => CanReuseImportType(node) && node.TypeArguments().All(IsReusableTypeNode),
                Kind.ArrayType => IsReusableTypeNode(node.Type()!),
                Kind.UnionType or Kind.IntersectionType => (node.TypesList ?? []).All(IsReusableTypeNode),
                Kind.ParenthesizedType => IsReusableTypeNode(node.Type()!),
                Kind.TypeOperator => node.OperatorKind is Kind.KeyOfKeyword or Kind.ReadonlyKeyword && IsReusableTypeNode(node.Type()!),
                Kind.TupleType => (node.ElementsList ?? []).All(e => e.Kind is Kind.OptionalType or Kind.RestType or Kind.NamedTupleMember ? IsReusableTypeNode(e.Type()!) : IsReusableTypeNode(e)),
                Kind.IndexedAccessType => IsReusableTypeNode(node.Type()!) && IsReusableTypeNode(node.Expression()!),
                Kind.TypeQuery => node.Expression() is { } e && IsEntityName(e) && (CanReuseTypeQuery(e) || CanSerializeTypeQuery(e)) && node.TypeArguments().All(IsReusableTypeNode),
                Kind.ConditionalType => IsReusableTypeNode(node.CheckTypeSlot!) && IsReusableTypeNode(node.ExtendsTypeSlot!) &&
                    IsReusableTypeNode(node.TrueTypeSlot!) && IsReusableTypeNode(node.FalseTypeSlot!),
                Kind.InferType => node.TypeParameterSlot is { } parameter &&
                    (parameter.ConstraintSlot is null || IsReusableTypeNode(parameter.ConstraintSlot)),
                Kind.MappedType => node.TypeParameterSlot is { NameSlot: not null, ConstraintSlot: { } keys } &&
                    node.Members().Count == 0 && IsReusableTypeNode(keys) &&
                    (node.NameTypeSlot is null || IsReusableTypeNode(node.NameTypeSlot)) &&
                    (node.Type() is not { } value || IsReusableTypeNode(value)),
                Kind.TypeLiteral => node.Members().All(IsReusableTypeElement),
                Kind.FunctionType or Kind.ConstructorType => IsReusableSignatureNode(node) && node.Type() is { } r && IsReusableTypeNode(r),
                _ => false,
            };
        }

        private bool IsReusableTypeElement(Node member) => member.Kind switch
        {
            Kind.PropertySignature => (member.Name()?.Kind is Kind.Identifier or Kind.StringLiteral or Kind.NumericLiteral ||
                CanReuseComputedName(member)) && (member.Type() is null || IsReusableTypeNode(member.Type()!)),
            Kind.MethodSignature => member.Name()?.Kind is Kind.Identifier or Kind.StringLiteral or Kind.NumericLiteral && IsReusableSignatureNode(member) && (member.Type() is null || IsReusableTypeNode(member.Type()!)),
            Kind.IndexSignature or Kind.CallSignature or Kind.ConstructSignature => IsReusableSignatureNode(member) && (member.Type() is null || IsReusableTypeNode(member.Type()!)),
            _ => false,
        };

        // nodecopy.go visits non-dynamic names directly. For a computed
        // entity name the destination must still see its original binding.
        private bool CanReuseComputedName(Node member)
        {
            if (enclosingDeclaration is null || member.Name() is not { Kind: Kind.ComputedPropertyName } name ||
                name.Expression() is not { } key)
                return false;
            if (!forAnnotation)
                return !HasDynamicName(member) || c.HasLateBindableName(member) && CanReuseTypeQuery(key);
            return key.Kind == Kind.Identifier && c.HasLateBindableName(member) &&
                c.ResolveName(key, key.Text, SymbolFlags.Value, null, false, false) is { } original &&
                c.ResolveName(enclosingDeclaration, key.Text, SymbolFlags.Value, null, false, false) is { } visible &&
                c.GetExportSymbolOfSymbol(visible) == c.GetExportSymbolOfSymbol(original);
        }

        private bool IsReusableSignatureNode(Node node) =>
            node.TypeParameters().All(tp => (tp.ConstraintSlot is null || IsReusableTypeNode(tp.ConstraintSlot)) && (tp.DefaultTypeSlot is null || IsReusableTypeNode(tp.DefaultTypeSlot))) &&
            node.Parameters().All(p => p.Name()?.Kind == Kind.Identifier &&
                (p.Type() is { } pt ? IsReusableTypeNode(pt) : !forAnnotation && p.Initializer() is null));

        private string TypeNodeToText(Node node) => TypeNodeToTypeText(node).Text;

        // printer.go emitPostfixTypeOperand preserves a parsed typeof X[K].
        // The node factory adds parentheses only for synthesized postfix types.
        private string PostfixOperandText(Node parent)
        {
            var operand = parent.Type()!;
            var text = TypeNodeToTypeText(operand);
            return !forAnnotation && (parent.Flags & NodeFlags.Synthesized) == 0 && operand.Kind == Kind.TypeQuery
                ? text.Text : ParenthesizeNonArrayTypeOfPostfixType(text);
        }

        private TypeText TypeNodeToTypeText(Node node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            switch (node.Kind)
            {
                case Kind.AnyKeyword: return TypeText.Of("any");
                case Kind.UnknownKeyword: return TypeText.Of("unknown");
                case Kind.NumberKeyword: return TypeText.Of("number");
                case Kind.BigIntKeyword: return TypeText.Of("bigint");
                case Kind.ObjectKeyword: return TypeText.Of("object");
                case Kind.BooleanKeyword: return TypeText.Of("boolean");
                case Kind.StringKeyword: return TypeText.Of("string");
                case Kind.SymbolKeyword: return TypeText.Of("symbol");
                case Kind.VoidKeyword: return TypeText.Of("void");
                case Kind.UndefinedKeyword: return TypeText.Of("undefined");
                case Kind.NeverKeyword: return TypeText.Of("never");
                case Kind.ThisType: return TypeText.Of("this");
                case Kind.LiteralType:
                {
                    var literal = node.Expression()!;
                    return TypeText.Of(literal.Kind switch
                    {
                        Kind.StringLiteral => ExpressionText(literal),
                        Kind.TrueKeyword => "true",
                        Kind.FalseKeyword => "false",
                        Kind.NullKeyword => "null",
                        Kind.PrefixUnaryExpression => "-" + literal.Expression()!.Text,
                        _ => literal.Text,
                    });
                }
                case Kind.TemplateLiteralType:
                {
                    // Preserve written mapping types such as Uppercase<`a${T}`>
                    // while still following any renaming inside the substitutions.
                    var head = GetTemplateHeadText(node);
                    ChargeText(head.Length + 2);
                    var text = new StringBuilder("`").Append(EscapeTemplate(head));
                    for (var i = 1; i < node.Children.Count; i++)
                    {
                        var span = node.Children[i];
                        var literal = GetTemplateSpanLiteralText(span);
                        ChargeText(literal.Length + 3);
                        text.Append("${").Append(TypeNodeToText(span.Type()!)).Append('}').Append(EscapeTemplate(literal));
                    }
                    return TypeText.Of(text.Append('`').ToString());
                }
                case Kind.TypeReference:
                {
                    var typeArguments = node.TypeArguments();
                    if (annotationMapper is not null && typeArguments.Count == 0 && c.GetTypeFromTypeNode(node) is { } original &&
                        (original.Flags & TypeFlags.TypeParameter) != 0 && TypeMapper.GetMappedType(original, annotationMapper) is { } mapped &&
                        mapped != original)
                        return TypeToText(mapped);
                    var name = node.TypeSlot ?? node.Children.First(static ch => ch.Kind is Kind.Identifier or Kind.QualifiedName);
                    var text = SerializeTypeName(name, SymbolFlags.Type);
                    // Reusing the written annotation still has to follow the
                    // same rename as its signature's type parameter.
                    if (GenerateTypeParameterNames && typeArguments.Count == 0 && typeParameterNames.Count != 0 &&
                        c.GetTypeFromTypeNode(node) is { } reference && reference.Symbol?.Name == text &&
                        typeParameterNames.TryGetValue(reference.Id, out var generated))
                        return TypeText.Of(generated);
                    if (typeArguments.Count > 0)
                        text += "<" + string.Join(", ", typeArguments.Select(TypeNodeToText)) + ">";
                    return TypeText.Of(text);
                }
                case Kind.ArrayType:
                    return TypeText.Of(PostfixOperandText(node) + "[]");
                case Kind.ImportType:
                    return CopiedImportTypeText(node);
                case Kind.UnionType:
                    return new TypeText(string.Join(" | ", (node.TypesList ?? []).Select(t => ParenthesizeConstituentTypeOfUnionType(TypeNodeToTypeText(t)))), TypeTextKind.Union);
                case Kind.IntersectionType:
                    return new TypeText(string.Join(" & ", (node.TypesList ?? []).Select(t => ParenthesizeConstituentTypeOfIntersectionType(TypeNodeToTypeText(t)))), TypeTextKind.Intersection);
                case Kind.ParenthesizedType:
                    return TypeText.Of("(" + TypeNodeToText(node.Type()!) + ")");
                case Kind.TypeOperator:
                    // nodecopy.go recovers the operator as a unit when its
                    // type parameter cannot be copied into the new scope.
                    // Substituting only the operand leaves an unreduced keyof.
                    if (node.OperatorKind == Kind.KeyOfKeyword && annotationMapper is { } mapper &&
                        node.Type() is { Kind: Kind.TypeReference } operand && c.GetTypeFromTypeNode(operand) is { } keyType &&
                        (keyType.Flags & TypeFlags.TypeParameter) != 0 && TypeMapper.GetMappedType(keyType, mapper) != keyType)
                        return TypeToText(c.InstantiateType(c.GetTypeFromTypeNode(node), mapper));
                    return new TypeText((node.OperatorKind == Kind.KeyOfKeyword ? "keyof " : "readonly ") + ParenthesizeOperandOfTypeOperator(TypeNodeToTypeText(node.Type()!)), TypeTextKind.TypeOperator);
                case Kind.TupleType:
                    return TypeText.Of("[" + string.Join(", ", (node.ElementsList ?? []).Select(TupleElementNodeText)) + "]");
                case Kind.IndexedAccessType:
                    return TypeText.Of(PostfixOperandText(node) + "[" + TypeNodeToText(node.Expression()!) + "]");
                case Kind.TypeQuery:
                {
                    var text = "typeof " + SerializeTypeName(node.Expression()!, SymbolFlags.Value);
                    if (node.TypeArguments() is { Count: > 0 } arguments)
                        text += "<" + string.Join(", ", arguments.Select(TypeNodeToText)) + ">";
                    return new TypeText(text, TypeTextKind.TypeQuery);
                }
                case Kind.ConditionalType:
                    return new TypeText(ParenthesizeCheckTypeOfConditionalType(TypeNodeToTypeText(node.CheckTypeSlot!)) +
                        " extends " + ParenthesizeExtendsTypeOfConditionalType(TypeNodeToTypeText(node.ExtendsTypeSlot!)) +
                        " ? " + TypeNodeToText(node.TrueTypeSlot!) + " : " + TypeNodeToText(node.FalseTypeSlot!), TypeTextKind.Conditional);
                case Kind.InferType:
                    return new TypeText("infer " + TypeParameterNodeText(node.TypeParameterSlot!), TypeTextKind.Infer);
                case Kind.MappedType:
                {
                    // Keep the declared key range, remapping and explicit signs
                    // when reusing an annotation. Expanding the resolved type
                    // would turn e.g. keyof any into a string index signature.
                    var parameter = node.TypeParameterSlot!;
                    var keys = parameter.Name()!.Text + " in " + TypeNodeToText(parameter.ConstraintSlot!);
                    var remap = node.NameTypeSlot is { } name ? " as " + TypeNodeToText(name) : "";
                    var value = node.Type() is { } type ? ": " + TypeNodeToText(type) : "";
                    var read = ModifierText(node.ReadonlyTokenSlot, "readonly ");
                    var optional = ModifierText(node.QuestionTokenSlot, "?");
                    return TypeText.Of("{ " + read + "[" + keys + remap + "]" + optional + value + "; }");

                    static string ModifierText(Node? token, string text) => token?.Kind switch
                    {
                        null => "",
                        Kind.MinusToken => "-" + text,
                        Kind.PlusToken => "+" + text,
                        _ => text,
                    };
                }
                case Kind.TypeLiteral:
                    return TypeText.Of(node.Members().Count == 0 ? "{}" : "{ " + string.Join(" ", node.Members().Select(TypeElementNodeText)) + " }");
                case Kind.FunctionType:
                    return new TypeText(SignatureNodeText(node) + " => " + TypeNodeToText(node.Type()!), TypeTextKind.Function);
                case Kind.ConstructorType:
                    return new TypeText((HasSyntacticModifier(node, ModifierFlags.Abstract) ? "abstract new " : "new ") + SignatureNodeText(node) + " => " + TypeNodeToText(node.Type()!), TypeTextKind.Function);
            }
            return TypeText.Of(ExpressionText(node));
        }

        private string TupleElementNodeText(Node element) => element.Kind switch
        {
            Kind.OptionalType => PostfixOperandText(element) + "?",
            Kind.RestType => "..." + TypeNodeToText(element.Type()!),
            Kind.NamedTupleMember => (element.DotDotDotTokenSlot is not null ? "..." : "") + element.Name()!.Text + (element.QuestionTokenSlot is not null ? "?" : "") + ": " + TypeNodeToText(element.Type()!),
            _ => TypeNodeToText(element),
        };

        private string TypeElementNodeText(Node member)
        {
            var readonlyPrefix = HasSyntacticModifier(member, ModifierFlags.Readonly) ? "readonly " : "";
            var question = member.PostfixTokenSlot?.Kind == Kind.QuestionToken || member.QuestionTokenSlot is not null ? "?" : "";
            var typeText = member.Type() is { } typeNode ? TypeNodeToText(typeNode) : "any";
            return member.Kind switch
            {
                Kind.PropertySignature => readonlyPrefix + PropertyNameText(member.Name()!) + question + ": " + typeText + ";",
                Kind.MethodSignature => PropertyNameText(member.Name()!) + question + SignatureNodeText(member) + ": " + typeText + ";",
                Kind.IndexSignature => readonlyPrefix + "[" + string.Join(", ", member.Parameters().Select(ParameterNodeText)) + "]: " + typeText + ";",
                Kind.CallSignature => SignatureNodeText(member) + ": " + typeText + ";",
                _ => "new " + SignatureNodeText(member) + ": " + typeText + ";",
            };
        }

        private string SignatureNodeText(Node node)
        {
            var typeParameters = node.TypeParameters();
            var prefix = typeParameters.Count == 0 ? "" : "<" + string.Join(", ", typeParameters.Select(TypeParameterNodeText)) + ">";
            return prefix + "(" + string.Join(", ", node.Parameters().Select(ParameterNodeText)) + ")";
        }

        private string TypeParameterNodeText(Node tp) =>
            tp.Name()!.Text + (tp.ConstraintSlot is { } constraint ? " extends " + TypeNodeToText(constraint) : "") + (tp.DefaultTypeSlot is { } d ? " = " + TypeNodeToText(d) : "");

        // nodecopy.go supplies 'any' for an unannotated parameter in a
        // copied signature. Inferred rest parameters still use the array type.
        private string ParameterNodeText(Node p) =>
            (p.DotDotDotTokenSlot is not null ? "..." : "") + ParameterNameText(p.Name()!) + (HasQuestionToken(p) ? "?" : "") +
            ": " + (p.Type() is { } t ? TypeNodeToText(t) : "any");

        private static string EntityNameText(Node name)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            return name.Kind == Kind.QualifiedName ? EntityNameText(name.LeftSlot!) + "." + name.RightSlot!.Text : name.Text;
        }

        // ---- symbols ------------------------------------------------------------------------------------------

        // symbolToTypeNode's entity name: the shortest chain of parents from a name that resolves to
        // the symbol at the enclosing declaration.
        public string SymbolName(Symbol symbol, SymbolFlags meaning, bool typeNode = true) =>
            SymbolName(symbol, meaning, typeNode, out _);

        private string SymbolName(Symbol symbol, SymbolFlags meaning, bool typeNode, out bool import)
        {
            import = false;
            if (forAnnotation && !signatureParameters.Contains(symbol) && !IsSymbolAccessible(symbol, meaning))
            {
                foreach (var (name, local) in GetSourceFileOfNode(enclosingDeclaration!)!.Locals()?.All() ?? [])
                {
                    if ((local.Flags & SymbolFlags.Alias) != 0 && c.ResolveAlias(local) == symbol &&
                        c.ResolveName(enclosingDeclaration, name, meaning, null, false, false) == local)
                        return name;
                }
                if (publish?.Invoke(symbol, meaning) is { } published)
                    return published;
                Refusal ??= $"the name '{symbol.Name}' is inaccessible at this declaration";
            }
            var allowImport = typeNode && !forAnnotation;
            var chain = GetSymbolChain(symbol, meaning, allowImport && (flags & TypeFormatFlags.UseAliasDefinedOutsideCurrentScope) == 0);
            import = allowImport && IsModuleRoot(chain[0]);
            var names = new string[chain.Count];
            for (var i = import ? 1 : 0; i < chain.Count; i++)
            {
                names[i] = DisplayName(chain[i], initial: i == 0);
                // createAccessFromSymbolChain counts the initial entity name
                // when entering it and again when accounting for each segment.
                if (writingSignature)
                    approximateLength += (Encoding.UTF8.GetByteCount(names[i]) + 1) * (i == 0 ? 2 : 1);
            }
            if (import)
                names[0] = ImportTypeText(chain[0]);
            return string.Join(".", names);
        }

        // getNameOfSymbolAsWritten
        private string DisplayName(Symbol symbol, bool initial)
        {
            // A context-free signature can start with the written name of a
            // named default declaration. Qualified accesses still use .default.
            static bool IsDefaultBindingContext(Node node) => node is SourceFile || IsAmbientModule(node);
            if (symbol.Name == InternalSymbolName.Default && (flags & TypeFormatFlags.UseAliasDefinedOutsideCurrentScope) == 0 &&
                (!initial || symbol.Declarations is not { Count: > 0 } || enclosingDeclaration is not null &&
                    FindAncestor(symbol.Declarations[0], IsDefaultBindingContext) != FindAncestor(enclosingDeclaration, IsDefaultBindingContext)))
                return "default";
            if (symbol.Declarations is { Count: > 0 } declarations)
            {
                var name = declarations.Select(GetNameOfDeclaration).FirstOrDefault(static n => n is not null);
                if (name is not null)
                    return DeclarationNameToString(name);
                var declaration = declarations[0];
                if (declaration.Parent?.Kind == Kind.VariableDeclaration && declaration.Parent.Name() is { } variableName)
                    return DeclarationNameToString(variableName);
                switch (declaration.Kind)
                {
                    case Kind.ClassExpression:
                        return "(Anonymous class)";
                    case Kind.FunctionExpression:
                    case Kind.ArrowFunction:
                        return "(Anonymous function)";
                }
            }
            if (c.ValueSymbolLinksOf(symbol).NameType is { } nameType && (nameType.Flags & (TypeFlags.StringLiteral | TypeFlags.NumberLiteral)) != 0)
                return (nameType.Flags & TypeFlags.StringLiteral) != 0 ? GetStringLiteralValue(nameType) : JsNumber.ToString(GetNumberLiteralValue(nameType));
            return EscapeInternalSymbolName(symbol.Name);
        }

        // scanner.DeclarationNameToString: an identifier's text, else the name as written.
        private static string DeclarationNameToString(Node name) =>
            name.Kind is Kind.Identifier or Kind.PrivateIdentifier ? name.Text : ExpressionText(name);

        private static string EscapeInternalSymbolName(string name) =>
            name.StartsWith(InternalSymbolName.Prefix, StringComparison.Ordinal) ? "__" + name[InternalSymbolName.Prefix.Length..] : name;

        private List<Symbol> GetSymbolChain(Symbol symbol, SymbolFlags meaning, bool yieldModule, bool asQualifier = false)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            // lookupSymbolChainWorker does not synthesize a namespace for
            // displays such as signatureToString that have no lexical context.
            if ((symbol.Flags & SymbolFlags.TypeParameter) != 0 ||
                enclosingDeclaration is null && (flags & TypeFormatFlags.UseFullyQualifiedType) == 0)
                return [symbol];
            // A quoted name may be present in the globals table. Its local
            // namespace import is in a closer scope and can name the module.
            if (yieldModule && IsModuleRoot(symbol))
                return [ImportName(symbol, meaning) ?? symbol];
            if (yieldModule && QualifiedImportChain(symbol, meaning) is { } imported)
                return imported;
            if (IsAccessibleByName(symbol, meaning))
            {
                // A namespace in an outer scope can also have a shorter
                // import-equals name in a scope closer to the query.
                if (yieldModule && (symbol.Flags & SymbolFlags.Namespace) != 0 &&
                    ImportName(symbol, meaning, asQualifier) is { } localName)
                    return [localName];
                return [symbol];
            }
            if (yieldModule && ImportName(symbol, meaning, asQualifier) is { } alias)
                return [alias];
            if (yieldModule && GlobalNamespaceAlias(symbol, meaning) is { } globalAlias)
                return [globalAlias];
            // trySymbolTable treats globalThis as an alias of the globals
            // table when a declaration in a nearer scope hides a global.
            if (yieldModule && symbol != c.globalThisSymbol && c.GetMergedSymbol(c.globals.Get(symbol.Name)) == symbol &&
                IsAccessibleByName(c.globalThisSymbol, SymbolFlags.Namespace))
                return [c.globalThisSymbol, symbol];
            if (yieldModule && ExportEqualsContainer(symbol) is { } container)
                return [container];
            var parent = c.GetParentOfSymbol(symbol) ?? (yieldModule ? ExportedLocalContainer(symbol) : null);
            if (parent is not null && (parent.Flags & (SymbolFlags.Namespace | SymbolFlags.Enum | SymbolFlags.Class | SymbolFlags.Interface)) != 0 &&
                (yieldModule || parent.ValueDeclaration is not SourceFile && !IsModuleRoot(parent)))
            {
                var leftMeaning = meaning == SymbolFlags.Value ? SymbolFlags.Value : SymbolFlags.Namespace;
                if (yieldModule && TypeReexportChain(symbol, parent, leftMeaning) is { } chain)
                    return chain;
                if (yieldModule)
                    parent = PreferredModuleParent(parent, leftMeaning);
                var parentChain = GetSymbolChain(parent, leftMeaning, yieldModule, asQualifier: true);
                parentChain.Add(symbol);
                return parentChain;
            }
            return [symbol];
        }

        private bool IsAccessibleByName(Symbol symbol, SymbolFlags meaning)
        {
            if (enclosingDeclaration is null)
                return c.GetParentOfSymbol(symbol) is not { } p || p.ValueDeclaration is SourceFile || (p.Flags & SymbolFlags.Namespace) == 0;
            var resolved = c.ResolveName(enclosingDeclaration, symbol.Name, meaning, null, false, false);
            // someSymbolTableInScope does not include the enum's exports.
            // A sibling member is in scope for initializer evaluation only.
            if (!forAnnotation && resolved is { } member && (member.Flags & SymbolFlags.EnumMember) != 0 &&
                FindAncestor(enclosingDeclaration, static node => node.Kind == Kind.EnumDeclaration) is { } declaration &&
                c.GetParentOfSymbol(member) == c.GetSymbolOfDeclaration(declaration))
                resolved = c.ResolveName(declaration.Parent, symbol.Name, meaning, null, false, false);
            if (resolved is null)
                return false;
            return resolved == symbol || c.GetMergedSymbol(resolved) == c.GetMergedSymbol(symbol) ||
                c.GetExportSymbolOfValueSymbolIfExported(resolved) == symbol || (resolved.Flags & SymbolFlags.Alias) != 0 && c.ResolveAlias(resolved) == c.GetMergedSymbol(symbol);
        }

        private bool IsSymbolAccessible(Symbol symbol, SymbolFlags meaning)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (enclosingDeclaration is null)
                return true;
            if (IsAccessibleByName(symbol, meaning) || !forAnnotation && IsModuleRoot(symbol))
                return true;
            var parent = c.GetParentOfSymbol(symbol) ?? ExportedLocalContainer(symbol);
            return parent is not null && (parent.Flags & (SymbolFlags.Namespace | SymbolFlags.Enum)) != 0 && IsSymbolAccessible(parent, SymbolFlags.Namespace);
        }

        // ---- escapes (printer utilities.go escapeString, with EFNoAsciiEscaping) ------------------------------

        internal static string QuoteString(string s, char quote = '"', bool escapeNonAscii = false)
        {
            var sb = new StringBuilder().Append(quote);
            for (var i = 0; i < s.Length; i++)
            {
                // Synthesized property keys lack EFNoAsciiEscaping.
                // Emit each UTF-16 unit, including both halves of a pair.
                if (escapeNonAscii && s[i] > 0x7f)
                    sb.Append("\\u").Append(((int)s[i]).ToString("X4", CultureInfo.InvariantCulture));
                else
                    AppendEscaped(sb, s, ref i, quote);
            }
            return sb.Append(quote).ToString();
        }

        private static string EscapeTemplate(string s)
        {
            var sb = new StringBuilder();
            for (var i = 0; i < s.Length; i++)
            {
                var ch = s[i];
                if (ch == '$' && i + 1 < s.Length && s[i + 1] == '{')
                    sb.Append("\\$");
                else
                    AppendEscaped(sb, s, ref i, '`');
            }
            return sb.ToString();
        }

        private static void AppendEscaped(StringBuilder sb, string text, ref int index, char quote)
        {
            var ch = text[index];
            // Keep a complete scalar verbatim. An isolated UTF-16 code
            // unit must be escaped before any UTF-8 or JSON serialization.
            if (char.IsSurrogatePair(text, index))
            {
                sb.Append(ch).Append(text[++index]);
                return;
            }
            switch (ch)
            {
                case '\t': sb.Append("\\t"); return;
                case '\n': sb.Append(quote == '`' ? "\n" : "\\n"); return;
                case '\r': sb.Append("\\r"); return;
                case '\b': sb.Append("\\b"); return;
                case '\f': sb.Append("\\f"); return;
                case '\v': sb.Append("\\v"); return;
                case '\\': sb.Append("\\\\"); return;
                case '\0':
                    // A decimal digit after \0 would create an octal escape.
                    sb.Append(index + 1 < text.Length && char.IsAsciiDigit(text[index + 1]) ? "\\x00" : "\\0");
                    return;
                case '\u2028': sb.Append("\\u2028"); return;
                case '\u2029': sb.Append("\\u2029"); return;
                case '\u0085': sb.Append("\\u0085"); return;
            }
            if (ch == quote)
            {
                sb.Append('\\').Append(ch);
                return;
            }
            if (ch < 0x20 || char.IsSurrogate(ch))
            {
                sb.Append("\\u").Append(((int)ch).ToString("X4", CultureInfo.InvariantCulture));
                return;
            }
            sb.Append(ch);
        }

        private static bool IsIdentifierText(string name)
        {
            if (name.Length == 0)
                return false;
            if (!(char.IsLetter(name[0]) || name[0] is '_' or '$'))
                return false;
            for (var i = 1; i < name.Length; i++)
            {
                var ch = name[i];
                if (!(char.IsLetterOrDigit(ch) || ch is '_' or '$' or '\u200C' or '\u200D' || CharUnicodeInfo.GetUnicodeCategory(ch) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.ConnectorPunctuation))
                    return false;
            }
            return true;
        }
    }

    // formatUnionTypes
    internal List<Type> FormatUnionTypes(IReadOnlyList<Type> types, bool expandingEnum)
    {
        var result = new List<Type>();
        var flags = TypeFlags.None;
        for (var i = 0; i < types.Count; i++)
        {
            var t = types[i];
            flags |= t.Flags;
            if ((t.Flags & TypeFlags.Nullable) == 0)
            {
                if ((t.Flags & TypeFlags.BooleanLiteral) != 0 || !expandingEnum && (t.Flags & TypeFlags.EnumLike) != 0)
                {
                    var baseType = (t.Flags & TypeFlags.BooleanLiteral) != 0 ? BooleanType : GetBaseTypeOfEnumLikeType(t);
                    if ((baseType.Flags & TypeFlags.Union) != 0)
                    {
                        var count = baseType.Types().Count;
                        if (i + count <= types.Count && GetRegularTypeOfLiteralType(types[i + count - 1]) == GetRegularTypeOfLiteralType(baseType.Types()[count - 1]))
                        {
                            result.Add(baseType);
                            i += count - 1;
                            continue;
                        }
                    }
                }
                result.Add(t);
            }
        }
        if ((flags & TypeFlags.Null) != 0)
            result.Add(NullType);
        if ((flags & TypeFlags.Undefined) != 0)
            result.Add(UndefinedType);
        return result;
    }
}
