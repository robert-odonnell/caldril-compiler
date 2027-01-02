// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/jsx.go.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C# for the analysis host. JS libraries come from the caller.
// Use the lexical, runtime or ambient JSX namespace without selecting an emit transform.
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private Symbol? GetJsxTypeSymbol(string name, Node location)
    {
        var ns = GetJsxNamespaceAt(location);
        return ns is null ? null : GetSymbol(GetExportsOfModule(ns), name, SymbolFlags.Type);
    }

    private Type? GetJsxType(string name, Node location) =>
        GetJsxTypeSymbol(name, location) is { } type ? GetDeclaredTypeOfSymbol(type) : null;

    // Library declarations can adapt the props exposed by a component, for
    // example by making properties with framework defaults optional.
    private Type? InstantiateJsxType(Symbol symbol, List<Type> arguments)
    {
        var type = GetDeclaredTypeOfSymbol(symbol);
        if (GetLocalTypeParametersOfClassOrInterfaceOrTypeAlias(symbol) is not { } parameters || parameters.Count < arguments.Count)
            return null;
        var args = FillMissingTypeArguments(arguments, parameters, false);
        if ((symbol.Flags & SymbolFlags.TypeAlias) != 0)
            return GetTypeAliasInstantiation(symbol, args, null);
        return (type.ObjectFlags & ObjectFlags.ClassOrInterface) != 0 ? CreateTypeReference(type, args) : null;
    }

    // Namespaced names are always intrinsic. A dotted tag, even <ui.Button>,
    // always resolves the left operand as a value in lexical scope.
    internal static bool IsIntrinsicJsxTag(Node node) =>
        node.Kind is Kind.Identifier or Kind.JsxNamespacedName && node.Parent is { Kind: Kind.JsxOpeningElement or Kind.JsxSelfClosingElement or Kind.JsxClosingElement } parent &&
        parent.Expression() == node && (node.Text is [>= 'a' and <= 'z', ..] || node.Text.Contains('-') || node.Text.Contains(':'));

    private Type? GetIntrinsicJsxProps(Node tag)
    {
        if (GetJsxType("IntrinsicElements", tag) is not { } elements)
            return null;
        return GetTypeOfPropertyOfType(elements, tag.Text) ?? GetApplicableIndexInfoForName(elements, tag.Text)?.ValueType;
    }

    private Type CheckIntrinsicJsxTag(Node tag)
    {
        if (GetIntrinsicJsxProps(tag) is { } props)
            return props;
        if (GetJsxType("IntrinsicElements", tag) is not null)
            Error(tag.Parent, Diagnostic.Property_0_does_not_exist_on_type_1, tag.Text, "JSX.IntrinsicElements");
        else if (noImplicitAny)
            Error(tag.Parent, Diagnostic.MissingJsxIntrinsicElements, "IntrinsicElements");
        // getIntrinsicAttributesTypeFromJsxOpeningLikeElement still supplies
        // a props parameter when the intrinsic tag has no known declaration.
        return ErrorType;
    }

    private Signature CreateJsxIntrinsicSignature(Type props, Node opening) =>
        NewSignature(SignatureFlags.None, null, null, null, [NewParameter("props", props)],
            GetJsxType("Element", opening) ?? ErrorType, null, 1);

    // An upper-case tag can refer to a variable containing an intrinsic tag
    // name. Keep the variable as the reference and derive props from its type.
    private IReadOnlyList<Signature> GetUninstantiatedJsxSignatures(Type type, Node opening)
    {
        if ((type.Flags & TypeFlags.String) != 0)
            return [anySignature];
        if ((type.Flags & TypeFlags.StringLiteral) != 0)
        {
            var name = GetStringLiteralValue(type);
            var props = GetJsxType("IntrinsicElements", opening) is { } elements
                ? GetTypeOfPropertyOfType(elements, name) ?? GetIndexTypeOfType(elements, StringType) : AnyType;
            if (props is not null)
                return [CreateJsxIntrinsicSignature(props, opening)];
            Error(opening, Diagnostic.Property_0_does_not_exist_on_type_1, name, "JSX.IntrinsicElements");
            return [];
        }
        var apparent = GetApparentType(type);
        var signatures = GetSignaturesOfType(apparent, SignatureKind.Construct);
        if (signatures.Count == 0)
            signatures = GetSignaturesOfType(apparent, SignatureKind.Call);
        if (signatures.Count == 0 && (apparent.Flags & TypeFlags.Union) != 0)
            return GetUnionSignatures([.. apparent.Types().Select(t => GetUninstantiatedJsxSignatures(t, opening))]) ?? [];
        return signatures;
    }

    private Type CheckJsxExpression(Node node, CheckMode mode)
    {
        if (node.Expression() is not { } expression)
            return ErrorType;
        if (expression is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.CommaToken })
            Error(expression, Diagnostic.JsxCommaExpression);
        var value = CheckExpressionEx(expression, mode);
        if (node.DotDotDotTokenSlot is not null && !IsTypeAny(value) && !IsArrayType(value))
            Error(node, Diagnostic.NonArrayJsxSpreadChild);
        return value;
    }

    // getJSXFragmentType resolves a factory once per source file. A local
    // Fragment can itself be the callable. Namespace factories expose it as
    // the exported variable Fragment, including through the runtime import.
    private readonly Dictionary<SourceFile, Type> jsxFragmentTypes = [];

    private Type GetJsxFragmentType(Node opening)
    {
        var file = GetSourceFileOfNode(opening);
        if (jsxFragmentTypes.TryGetValue(file, out var type))
            return type;
        var context = GetJsxContextAt(opening);
        if (context.FragmentFactory == "null" ||
            compilerOptions.Jsx != "react" && string.IsNullOrEmpty(compilerOptions.JsxFragmentFactory))
            return jsxFragmentTypes[file] = AnyType;
        var flags = SymbolFlags.Value;
        if (compilerOptions.Jsx is "preserve" or "react-native")
            flags &= ~SymbolFlags.Enum;
        var factory = context.Runtime ?? ResolveName(opening, context.FragmentFactory, flags,
            Diagnostic.Using_JSX_fragments_requires_fragment_factory_0_to_be_in_scope_but_it_could_not_be_found, true, false);
        if (factory is null)
            return jsxFragmentTypes[file] = ErrorType;
        if (factory.Name == "Fragment")
            return jsxFragmentTypes[file] = GetTypeOfSymbol(factory);
        var resolved = (factory.Flags & SymbolFlags.Alias) != 0 ? ResolveAlias(factory) : factory;
        var fragment = GetSymbol(GetExportsOfSymbol(resolved), "Fragment", SymbolFlags.BlockScopedVariable);
        return jsxFragmentTypes[file] = fragment is null ? ErrorType : GetTypeOfSymbol(fragment);
    }

    private Type CheckJsxFragment(Node node)
    {
        var opening = node.Children[0];
        CheckJsxPreconditions(opening);
        MarkJsxAliasReferenced(opening);
        GetResolvedSignature(opening, CheckMode.Normal);
        if (compilerOptions.Jsx is "react" or "react-jsx" or "react-jsxdev" && GetJsxContextAt(opening).MissingFragmentFactory)
            Error(node, !string.IsNullOrEmpty(compilerOptions.JsxFactory)
                ? Diagnostic.MissingJsxFragmentFactory
                : Diagnostic.MissingJsxFragmentPragma);
        foreach (var child in node.ElementsList ?? [])
            if (IsSemanticJsxChild(child) && child.Kind != Kind.JsxText)
                CheckExpressionForMutableLocation(child, CheckMode.Normal);
        var element = GetJsxType("Element", node);
        return element is null || IsErrorType(element) ? AnyType : element;
    }

    // jsx.go: checkJsxPreconditions. The file extension enables parsing.
    // Each opening tag still requires a JSX mode, even with noEmit.
    private void CheckJsxPreconditions(Node opening)
    {
        if (string.IsNullOrEmpty(compilerOptions.Jsx))
            Error(opening, Diagnostic.JsxDisabled);
    }

    // checker.go: markJsxAliasReferenced. The classic factory is a lexical
    // value read even if emit is disabled. A fragment uses both factories.
    private void MarkJsxAliasReferenced(Node opening)
    {
        var context = GetJsxContextAt(opening);
        if (context.Runtime is not null)
            return;
        var fragment = opening.Kind == Kind.JsxOpeningFragment;
        var location = fragment ? opening : opening.Expression()!;
        var flags = SymbolFlags.Value;
        if (compilerOptions.Jsx is "preserve" or "react-native")
            flags &= ~SymbolFlags.Enum;
        var message = compilerOptions.Jsx == "react" ? Diagnostic.This_JSX_tag_requires_0_to_be_in_scope_but_it_could_not_be_found : null;
        var factory = fragment ? context.FragmentFactory : context.Factory;
        if (!(fragment && factory == "null") && ResolveName(location, factory, flags, message, true, false) is { } symbol)
            SymbolReferenced(symbol, SymbolFlags.All);
        if (fragment && factory != context.Factory)
            ResolveName(location, context.Factory, flags, message, true, false);
    }

    // Check nested elements after the enclosing declarations have types. This
    // is also where the closing name gets its own reference for rename.
    private void CheckJsxElementDeferred(Node node)
    {
        var opening = node.Kind == Kind.JsxSelfClosingElement ? node : node.Children[0];
        CheckJsxPreconditions(opening);
        MarkJsxAliasReferenced(opening);
        if (node.Kind != Kind.JsxFragment)
        {
            CheckGrammarJsxName(opening.Expression()!);
            CheckGrammarTypeArguments(opening, opening.TypeArgumentsList);
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var prop in opening.Initializer()!.PropertiesList ?? [])
            {
                if (prop.Name() is { } name && !names.Add(name.Text))
                    Error(name, Diagnostic.DuplicateJsxAttribute);
                if (prop.Initializer() is { Kind: Kind.JsxExpression, ExpressionSlot: null } empty)
                    Error(empty, Diagnostic.EmptyJsxAttribute);
            }
            GetResolvedSignature(opening, CheckMode.Normal);
            if (node.Kind == Kind.JsxElement && node.Children[^1].Expression() is { } closing)
            {
                if (IsIntrinsicJsxTag(closing))
                    CheckIntrinsicJsxTag(closing);
                else
                    CheckExpression(closing);
            }
        }
        foreach (var child in node.ElementsList ?? [])
            CheckExpression(child);
    }

    private Signature ResolveJsxOpeningLikeElement(Node node, CheckMode checkMode)
    {
        var fragment = node.Kind == Kind.JsxOpeningFragment;
        var tag = fragment ? node : node.Expression()!;
        if (!fragment && IsIntrinsicJsxTag(tag))
        {
            // ElementType may permit only a subset of the declared intrinsics.
            if (GetJsxType("ElementType", node) is { } allowed && !IsTypeAssignableTo(GetStringLiteralType(tag.Text), allowed))
                Error(tag, Diagnostic.InvalidJsxComponent, tag.Text);
            var props = CheckIntrinsicJsxTag(tag);
            if (node.TypeArguments().Count != 0)
            {
                CheckSourceElements(node.TypeArguments());
                Error(node, Diagnostic.Expected_0_type_arguments_but_got_1, 0, node.TypeArguments().Count);
            }
            var attrs = node.Initializer()!;
            var actual = CheckExpressionWithContextualType(attrs, props, null, checkMode);
            CheckTypeAssignableToAndOptionallyElaborate(actual, props, tag, attrs, null, null);
            return CreateJsxIntrinsicSignature(props, node);
        }

        var type = fragment ? GetJsxFragmentType(node) : CheckExpression(tag);
        var apparent = GetApparentType(type);
        if (IsErrorType(apparent))
            return ResolveErrorCall(node);
        var signatures = GetUninstantiatedJsxSignatures(type, node);
        if ((type.Flags & TypeFlags.StringLiteral) == 0 && IsUntypedFunctionCall(type, apparent, signatures.Count, 0))
            return ResolveUntypedCall(node);
        if (signatures.Count == 0)
        {
            Error(tag, Diagnostic.JsxElementWithoutSignatures, GetTextOfNode(tag));
            return ResolveErrorCall(node);
        }
        var signature = ResolveCall(node, signatures, checkMode, SignatureFlags.None, null);
        if (fragment)
            return signature;
        var constraint = GetJsxType("ElementType", node);
        var result = constraint is not null ? type : GetReturnTypeOfSignature(signature);
        if (constraint is null)
        {
            var classType = GetJsxType("ElementClass", node);
            var functionType = GetJsxType("Element", node) is { } element ? GetUnionType([element, NullType]) : null;
            if (GetSignaturesOfType(apparent, SignatureKind.Construct).Count != 0)
                constraint = classType;
            else if (GetSignaturesOfType(apparent, SignatureKind.Call).Count != 0)
                constraint = functionType;
            else if (classType is not null && functionType is not null)
                constraint = GetUnionType([classType, functionType]);
        }
        if (constraint is not null && !IsTypeAssignableTo(result, constraint))
            Error(tag, Diagnostic.InvalidJsxComponent, GetTextOfNode(tag));
        return signature;
    }

    private Type GetJsxPropsType(Signature signature, Node opening)
    {
        var fragment = opening.Kind == Kind.JsxOpeningFragment;
        if (!fragment && IsIntrinsicJsxTag(opening.Expression()!))
            return GetTypeOfFirstParameterOfSignatureWithFallback(signature, ErrorType);
        var props = GetTypeOfFirstParameterOfSignatureWithFallback(signature, UnknownType);
        var component = fragment ? GetJsxFragmentType(opening) : GetTypeOfExpression(opening.Expression()!);
        var isClass = !fragment && GetSignaturesOfType(component, SignatureKind.Construct).Count != 0;
        if (isClass && GetJsxMarkerName("ElementAttributesProperty", opening) is { } name)
        {
            if (name.Length == 0)
                props = GetReturnTypeOfSignature(signature);
            else if (GetJsxClassProps(signature, name) is { } declared)
                props = declared;
            else
            {
                if (opening.Initializer()?.PropertiesList is { Count: > 0 })
                    Error(opening, Diagnostic.JsxElementWithoutAttributes, name);
                return UnknownType;
            }
        }
        if (GetJsxTypeSymbol("LibraryManagedAttributes", opening) is { } managed)
            props = InstantiateJsxType(managed, [component, props]) ?? props;
        if (isClass && GetJsxTypeSymbol("IntrinsicClassAttributes", opening) is { } classAttributes)
        {
            var extra = InstantiateJsxType(classAttributes, [GetReturnTypeOfSignature(signature)]) ?? GetDeclaredTypeOfSymbol(classAttributes);
            props = GetIntersectionType([extra, props]);
        }
        return GetJsxType("IntrinsicAttributes", opening) is { } intrinsic ? GetIntersectionType([intrinsic, props]) : props;
    }

    private Type? GetContextualJsxProps(Node opening, ContextFlags flags)
    {
        // During overload selection, the candidate props are attached to the
        // enclosing element so that inference also reaches callback children.
        if (opening.Kind == Kind.JsxOpeningElement && flags != ContextFlags.IgnoreNodeInferences)
        {
            var index = FindContextualNode(opening.Parent!, flags == ContextFlags.None);
            if (index >= 0)
                return contextualInfos[index].Type;
        }
        if (SignatureLinksOf(opening).ResolvedSignature == resolvingSignature)
            return null;
        return GetJsxPropsType(GetResolvedSignature(opening, CheckMode.Normal), opening);
    }

    // A union of constructors accepts only props suitable for every possible
    // instance, even though we find those props on the signature's output.
    private Type? GetJsxClassProps(Signature signature, string name)
    {
        if (signature.Composite is not { } composite)
        {
            var instance = GetReturnTypeOfSignature(signature);
            return IsTypeAny(instance) ? instance : GetTypeOfPropertyOfType(instance, name);
        }
        var types = new List<Type>();
        foreach (var candidate in composite.Signatures)
        {
            var instance = GetReturnTypeOfSignature(candidate);
            if (IsTypeAny(instance))
                return instance;
            if (GetTypeOfPropertyOfType(instance, name) is not { } props)
                return null;
            types.Add(props);
        }
        return GetIntersectionType(types);
    }

    private string? GetJsxMarkerName(string name, Node location)
    {
        if (GetJsxTypeSymbol(name, location) is not { } marker)
            return null;
        var members = GetPropertiesOfType(GetDeclaredTypeOfSymbol(marker));
        if (members.Count == 0)
            return "";
        if (members.Count == 1)
            return members[0].Name;
        if (marker.Declarations is [var declaration, ..])
            Error(declaration, Diagnostic.MultipleJsxProperties, name);
        return null;
    }

    // getJsxElementChildrenPropertyName: both automatic emit modes use a
    // fixed property, independent of the namespace marker and factory pragma.
    private string? JsxChildrenName(Node location) =>
        compilerOptions.Jsx is "react-jsx" or "react-jsxdev" ? "children" :
        GetJsxMarkerName("ElementChildrenAttribute", location) is { Length: > 0 } name ? name : null;

    // A space between tags is a child. Indentation containing a line break
    // and empty expression containers such as JSX comments do not count.
    private static bool IsSemanticJsxChild(Node child) => child.Kind switch
    {
        Kind.JsxExpression => child.Expression() is not null,
        Kind.JsxText => !string.IsNullOrWhiteSpace(child.Text) || child.Text.AsSpan().IndexOfAny("\r\n\u2028\u2029") < 0,
        _ => true,
    };

    private Type? GetContextualJsxChildrenType(Node element, ContextFlags flags) =>
        JsxChildrenName(element) is { } name && GetApparentTypeOfContextualType(element.Children[0].Initializer()!, flags) is { } props &&
        !IsTypeAny(props) ? GetTypeOfPropertyOfContextualType(props, name) : null;

    private Type? GetContextualJsxChildType(Node element, Node child, ContextFlags flags)
    {
        var field = GetContextualJsxChildrenType(element, flags);
        if (field is null || element.ElementsList is not { Count: > 1 } children)
            return field;
        // For a lone child the property itself supplies the context, even
        // when the child is an array. Multiple children occupy separate slots.
        var index = 0;
        var count = 0;
        foreach (var sibling in children)
        {
            if (!IsSemanticJsxChild(sibling))
                continue;
            if (sibling == child)
                index = count;
            count++;
        }
        if (count == 1)
            return field;
        return MapTypeEx(field, t => IsArrayLikeType(t) ? GetIndexedAccessType(t, GetNumberLiteralType(index)) : t, true);
    }

    private Type CheckJsxAttributes(Node attributes, CheckMode mode) => CreateJsxAttributesType(attributes.Parent!, mode);

    private Type CreateJsxAttributesType(Node opening, CheckMode mode)
    {
        // An opening fragment has no JsxAttributes node, only implicit children.
        var attributes = opening.Initializer() ?? opening;
        var table = new SymbolTable();
        var explicitProps = strictNullChecks ? new SymbolTable() : null;
        var childName = JsxChildrenName(opening);
        var hasExplicitChildren = false;
        var hasAnySpread = false;
        var spread = emptyJsxObjectType;
        var flags = ObjectFlags.JsxAttributes;
        Type AttributeType()
        {
            flags |= ObjectFlags.FreshLiteral;
            var type = NewAnonymousType(attributes.Symbol(), table, null, null, null);
            type.ObjectFlags |= flags | ObjectFlags.ObjectLiteral | ObjectFlags.ContainsObjectOrArrayLiteral;
            return type;
        }
        foreach (var attribute in attributes.PropertiesList ?? [])
        {
            if (attribute.Kind == Kind.JsxSpreadAttribute)
            {
                if (table.Count != 0)
                {
                    spread = GetSpreadType(spread, AttributeType(), attributes.Symbol(), flags, false);
                    table = new SymbolTable();
                }
                var source = GetReducedType(CheckExpressionEx(attribute.Expression()!, mode & CheckMode.Inferential));
                hasAnySpread |= IsTypeAny(source);
                if (!IsValidSpreadType(source))
                    Error(attribute.Expression(), Diagnostic.Spread_types_may_only_be_created_from_object_types);
                else
                {
                    spread = GetSpreadType(spread, source, attributes.Symbol(), flags, false);
                    if (explicitProps is not null)
                        CheckSpreadPropOverrides(source, explicitProps, attribute);
                }
                continue;
            }
            var value = attribute.Initializer() is { } initializer ? CheckExpressionForMutableLocation(initializer, mode) : trueType;
            flags |= value.ObjectFlags & ObjectFlags.PropagatingFlags;
            var member = attribute.Symbol()!;
            var prop = NewProperty(member.Name, value);
            prop.Parent = member.Parent;
            prop.Declarations = member.Declarations;
            prop.ValueDeclaration = member.ValueDeclaration;
            ValueSymbolLinksOf(prop).Target = member;
            table.Set(member.Name, prop);
            explicitProps?.Set(member.Name, prop);
            hasExplicitChildren |= member.Name == childName;
            if ((mode & (CheckMode.Inferential | CheckMode.SkipContextSensitive)) == CheckMode.Inferential &&
                attribute.Initializer()?.Expression() is { } expr && IsContextSensitive(expr) && GetInferenceContext(attributes) is { } context)
                AddIntraExpressionInferenceSite(context, expr, value);
        }

        if (!hasAnySpread && table.Count != 0)
            spread = GetSpreadType(spread, AttributeType(), attributes.Symbol(), flags, false);

        if (opening.Kind is Kind.JsxOpeningElement or Kind.JsxOpeningFragment &&
            opening.Parent?.ElementsList is { Count: > 0 } children)
        {
            var types = new List<Type>();
            foreach (var child in children)
            {
                if (IsSemanticJsxChild(child))
                    types.Add(child.Kind == Kind.JsxText ? StringType : CheckExpressionForMutableLocation(child, mode));
            }
            if (types.Count > 0 && !hasAnySpread && childName is { } name)
            {
                if (hasExplicitChildren)
                    Error(attributes, Diagnostic.OverwrittenJsxAttribute, name);
                var value = types.Count == 1 ? types[0]
                    : opening.Kind == Kind.JsxOpeningElement && GetContextualJsxChildrenType(opening.Parent, ContextFlags.None) is { } contextual && SomeType(contextual, IsTupleLikeType)
                        ? CreateTupleType(types) : CreateArrayType(GetUnionType(types));
                // createJsxAttributesTypeFromAttributesProperty spreads children last.
                // In particular, a callback skipped during the first inference pass
                // must carry NonInferrableType into the resulting props object.
                var childProps = new SymbolTable();
                childProps.Set(name, NewProperty(name, value));
                var childType = NewAnonymousType(attributes.Symbol(), childProps, null, null, null);
                spread = GetSpreadType(spread, childType, attributes.Symbol(),
                    flags | GetPropagatingFlagsOfTypes(types, TypeFlags.None), false);
            }
        }
        if (hasAnySpread)
            return AnyType;
        return spread == emptyJsxObjectType ? AttributeType() : spread;
    }
}
