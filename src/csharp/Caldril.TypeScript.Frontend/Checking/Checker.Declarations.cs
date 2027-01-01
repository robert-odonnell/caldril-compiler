// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// checkTypeParameter, checkTypeParameterDeferred, checkParameter,
// checkPropertyDeclaration, checkPropertySignature, checkSignatureDeclaration,
// checkAsyncFunctionReturnType, checkMethodDeclaration, checkClassStaticBlockDeclaration,
// checkConstructorDeclaration, findFirstSuperCall, isInstancePropertyWithInitializerOrPrivateIdentifierProperty,
// superCallIsRootLevelInConstructor, nodeImmediatelyReferencesSuperOrThis, checkAccessorDeclaration,
// checkFunctionDeclaration, checkFunctionOrMethodDeclaration, checkFunctionOrConstructorSymbol,
// checkFunctionOrConstructorSymbolWorker, getEffectiveDeclarationFlags,
// isImplementationCompatibleWithOverload, checkAllCodePathsInNonVoidFunctionReturnOrThrow,
// checkVariableStatement, checkVariableDeclarationList, checkVariableDeclaration,
// checkVariableLikeDeclaration, errorNextVariableOrPropertyDeclarationMustHaveSameType,
// checkVarDeclaredNamesNotShadowed, checkBindingElement, areDeclarationFlagsIdentical,
// checkTypeAliasDeclaration, checkTypeNameIsReserved, checkExportsOnMergedDeclarations,
// getDeclarationSpaces, checkTypeParameters, checkTypeParametersNotReferenced,
// checkEnumDeclaration, checkEnumMember, checkModuleDeclaration (the namespace checks),
// getFirstNonAmbientClassOrFunctionDeclaration, checkImportDeclaration,
// checkExternalImportOrExportDeclaration, checkImportEqualsDeclaration, checkExportDeclaration,
// checkExportSpecifier, checkImportBinding,
// checkExportAssignment (the expression), checkExternalModuleExports,
// checkCollisionsForDeclarationName (the reserved-name checks), hasBindableName,
// classDeclarationExtendsNull, checkNonNullNonVoidType, getDeclarationNodeFlagsFromSymbol,
// getCombinedNodeFlagsCached, getCombinedModifierFlagsCached; utilities.go: isOptionalDeclaration,
// isPrivateWithinAmbient, getEnclosingContainer, getDeclarationsOfKind, isSuperCall;
// scanner/utilities.go: DeclarationNameToString, GetTextOfNode; scanner.go: TokenToString.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. The host supplies module resolution. Decorators
// are checked in Checker.Decorators.cs and Reflect collisions in Checker.GeneratedNames.cs.
// JavaScript module contexts use their own diagnostics. Check disposable declarations under the target options.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

[Flags]
internal enum DeclarationSpaces
{
    None = 0,
    ExportValue = 1 << 0,
    ExportType = 1 << 1,
    ExportNamespace = 1 << 2,
}

internal sealed partial class Checker
{
    private readonly HashSet<Symbol> constructorOrFunctionChecked = [];
    private readonly HashSet<Symbol> mergedExportsChecked = [];

    // ---- type parameters ------------------------------------------------------------------------

    private void CheckTypeParameter(Node node)
    {
        // Grammar Checking
        CheckGrammarModifiers(node);
        if (node.Expression() is { } expression)
            GrammarErrorOnFirstToken(expression, Diagnostic.TypeExpected);
        CheckSourceElement(node.ConstraintSlot);
        CheckSourceElement(node.DefaultTypeSlot);
        var typeParameter = GetDeclaredTypeOfTypeParameter(GetSymbolOfDeclaration(node)!);
        // Resolve base constraint to reveal circularity errors
        GetBaseConstraintOfType(typeParameter);
        if (GetResolvedTypeParameterDefault(typeParameter) == circularConstraintType)
            Error(node.DefaultTypeSlot, Diagnostic.Type_parameter_0_has_a_circular_default, TypeToString(typeParameter));
        var constraintType = GetConstraintOfTypeParameter(typeParameter);
        var defaultType = GetDefaultFromTypeParameter(typeParameter);
        if (constraintType is not null && defaultType is not null)
        {
            CheckTypeAssignableTo(defaultType, GetTypeWithThisArgument(InstantiateType(constraintType, new SimpleTypeMapper(typeParameter, defaultType))!, defaultType, false),
                node.DefaultTypeSlot, Diagnostic.Type_0_does_not_satisfy_the_constraint_1);
        }
        CheckTypeNameIsReserved(node.Name()!, Diagnostic.Type_parameter_name_cannot_be_0);
        CheckNodeDeferred(node);
    }

    private void CheckTypeParameterDeferred(Node node, Relation? relation = null)
    {
        var parent = node.Parent!;
        if (IsInterfaceDeclaration(parent) || IsClassLike(parent) || IsTypeAliasDeclaration(parent))
        {
            var modifiers = node.ModifierFlags() & (ModifierFlags.In | ModifierFlags.Out);
            if (modifiers != 0)
            {
                var symbol = GetSymbolOfDeclaration(parent)!;
                if (IsTypeAliasDeclaration(parent) && (GetDeclaredTypeOfSymbol(symbol).ObjectFlags & (ObjectFlags.Anonymous | ObjectFlags.Mapped)) == 0)
                    Error(node, Diagnostic.Variance_annotations_are_only_supported_in_type_aliases_for_object_function_constructor_and_mapped_types);
                else if (modifiers is ModifierFlags.In or ModifierFlags.Out)
                {
                    var parameter = GetDeclaredTypeOfTypeParameter(GetSymbolOfDeclaration(node)!);
                    var sub = CreateMarkerType(symbol, parameter, markerSubTypeForCheck);
                    var sup = CreateMarkerType(symbol, parameter, markerSuperTypeForCheck);
                    var covariant = modifiers == ModifierFlags.Out;
                    if (!IsTypeRelatedTo(covariant ? sub : sup, covariant ? sup : sub, relation ?? assignableRelation))
                        Error(node, Diagnostic.Invalid_variance_annotation, covariant ? "out" : "in", parameter.Symbol!.Name, symbol.Name);
                }
            }
        }
    }

    private void CheckTypeParameters(IReadOnlyList<Node> typeParameterDeclarations)
    {
        var seenDefault = false;
        for (var i = 0; i < typeParameterDeclarations.Count; i++)
        {
            var node = typeParameterDeclarations[i];
            CheckTypeParameter(node);
            if (node.DefaultTypeSlot is { } defaultTypeNode)
            {
                seenDefault = true;
                CheckTypeParametersNotReferenced(defaultTypeNode, typeParameterDeclarations, i);
            }
            else if (seenDefault)
            {
                Error(node, Diagnostic.Required_type_parameters_may_not_follow_optional_type_parameters);
            }
            for (var j = 0; j < i; j++)
            {
                if (typeParameterDeclarations[j].Symbol() == node.Symbol())
                    Error(node.Name(), Diagnostic.Duplicate_identifier_0, DeclarationNameToString(node.Name()));
            }
        }
    }

    // Check that type parameter defaults only reference previously declared type parameters
    private void CheckTypeParametersNotReferenced(Node root, IReadOnlyList<Node> typeParameters, int index)
    {
        bool Visit(Node node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (IsTypeReferenceNode(node))
            {
                var t = GetTypeFromTypeReference(node);
                if ((t.Flags & TypeFlags.TypeParameter) != 0)
                {
                    for (var i = index; i < typeParameters.Count; i++)
                    {
                        if (t.Symbol == GetSymbolOfDeclaration(typeParameters[i]))
                            Error(node, Diagnostic.Type_parameter_defaults_can_only_reference_previously_declared_type_parameters);
                    }
                }
            }
            return ForEachChildAny(node, Visit);
        }
        Visit(root);
    }

    private void CheckTypeNameIsReserved(Node name, Diagnostic message)
    {
        // TS 1.0 spec (April 2014): 3.6.1
        // The predefined type keywords are reserved and cannot be used as names of user defined types.
        switch (name.Text)
        {
            case "any" or "unknown" or "never" or "number" or "bigint" or "boolean" or "string" or "symbol" or "void" or "object" or "undefined":
                Error(name, message, name.Text);
                break;
        }
    }

    // ---- parameters and properties --------------------------------------------------------------

    private void CheckParameter(Node node)
    {
        // Grammar checking
        // It is a SyntaxError if the Identifier "eval" or the Identifier "arguments" occurs as the
        // Identifier in a PropertySetParameterList of a PropertyAssignment that is contained in strict code
        // or if its FunctionBody is strict code(11.1.5).
        CheckGrammarModifiers(node);
        CheckVariableLikeDeclaration(node);
        var fn = GetContainingFunction(node)!;
        var paramName = node.Name() is { Kind: Kind.Identifier } identifier ? identifier.Text : "";
        if (HasSyntacticModifier(node, ModifierFlags.ParameterPropertyModifier))
        {
            if (!(fn.Kind == Kind.Constructor && NodeIsPresent(fn.Body())))
                Error(node, Diagnostic.A_parameter_property_is_only_allowed_in_a_constructor_implementation);
            if (fn.Kind == Kind.Constructor && paramName == "constructor")
                Error(node.Name(), Diagnostic.X_constructor_cannot_be_used_as_a_parameter_property_name);
        }
        if (node.Initializer() is null && IsOptionalDeclaration(node) && IsBindingPattern(node.Name()) && fn.Body() is not null)
            Error(node, Diagnostic.A_binding_pattern_parameter_cannot_be_optional_in_an_implementation_signature);
        if (paramName is "this" or "new")
        {
            if (IndexOf(fn.Parameters(), node) != 0)
                Error(node, Diagnostic.A_0_parameter_must_be_the_first_parameter, paramName);
            if (fn.Kind is Kind.Constructor or Kind.ConstructSignature or Kind.ConstructorType)
                Error(node, Diagnostic.A_constructor_cannot_have_a_this_parameter);
            if (fn.Kind == Kind.ArrowFunction)
                Error(node, Diagnostic.An_arrow_function_cannot_have_a_this_parameter);
            if (fn.Kind is Kind.GetAccessor or Kind.SetAccessor)
                Error(node, Diagnostic.X_get_and_set_accessors_cannot_declare_this_parameters);
        }
        // Only check rest parameter type if it's not a binding pattern. Since binding patterns are
        // not allowed in a rest parameter, we already have an error from checkGrammarParameterList.
        if (node.DotDotDotTokenSlot is not null && !IsBindingPattern(node.Name()) &&
            !IsTypeAssignableTo(GetReducedType(GetTypeOfSymbol(node.Symbol()!)), anyReadonlyArrayType))
            Error(node, Diagnostic.A_rest_parameter_must_be_of_an_array_type);
    }

    private void CheckPropertyDeclaration(Node node)
    {
        // Grammar checking
        if (!CheckGrammarModifiers(node) && !CheckGrammarProperty(node))
            CheckGrammarComputedPropertyName(node.Name()!);
        CheckVariableLikeDeclaration(node);
        // property signatures already report "initializer not allowed in ambient context" elsewhere
        if (HasSyntacticModifier(node, ModifierFlags.Abstract) && node.Kind == Kind.PropertyDeclaration)
        {
            if (node.Initializer() is not null)
                Error(node, Diagnostic.Property_0_cannot_have_an_initializer_because_it_is_marked_abstract, DeclarationNameToString(node.Name()));
        }
    }

    private void CheckPropertySignature(Node node)
    {
        if (IsPrivateIdentifier(node.Name()!))
            Error(node, Diagnostic.Private_identifiers_are_not_allowed_outside_class_bodies);
        CheckPropertyDeclaration(node);
    }

    // ---- signatures -----------------------------------------------------------------------------

    private void CheckSignatureDeclaration(Node node)
    {
        // Grammar checking
        switch (node.Kind)
        {
            case Kind.IndexSignature:
                CheckGrammarIndexSignature(node);
                break;
            case Kind.FunctionType or Kind.FunctionDeclaration or Kind.ConstructorType or Kind.CallSignature or Kind.Constructor or Kind.ConstructSignature:
                CheckGrammarFunctionLikeDeclaration(node);
                break;
        }
        var functionFlags = GetFunctionFlags(node);
        CheckTypeParameters(node.TypeParameters());
        CheckSourceElements(node.Parameters());
        var returnTypeNode = node.Type();
        if (returnTypeNode is not null)
            CheckSourceElement(returnTypeNode);
        if (noImplicitAny && returnTypeNode is null)
        {
            switch (node.Kind)
            {
                case Kind.ConstructSignature:
                    Error(node, Diagnostic.Construct_signature_which_lacks_return_type_annotation_implicitly_has_an_any_return_type);
                    break;
                case Kind.CallSignature:
                    Error(node, Diagnostic.Call_signature_which_lacks_return_type_annotation_implicitly_has_an_any_return_type);
                    break;
                case Kind.IndexSignature:
                    Error(node, Diagnostic.Index_signature_which_lacks_type_annotation_implicitly_has_an_any_type);
                    break;
            }
        }
        if (returnTypeNode is not null)
        {
            if ((functionFlags & (FunctionFlags.Invalid | FunctionFlags.Generator)) == FunctionFlags.Generator)
            {
                var returnType = GetTypeFromTypeNode(returnTypeNode);
                if (returnType == VoidType)
                    Error(returnTypeNode, Diagnostic.A_generator_cannot_have_a_void_type_annotation);
                else
                    CheckGeneratorInstantiationAssignabilityToReturnType(returnType, functionFlags, returnTypeNode);
            }
            else if ((functionFlags & FunctionFlags.AsyncGenerator) == FunctionFlags.Async)
            {
                CheckAsyncFunctionReturnType(node, returnTypeNode);
            }
        }
        if (node.Kind != Kind.IndexSignature)
            RegisterForUnusedIdentifiersCheck(node);
    }

    private void CheckMethodDeclaration(Node node)
    {
        // Grammar checking
        if (!CheckGrammarMethod(node))
        {
            CheckGrammarComputedPropertyName(node.Name()!);
            if (node.Kind == Kind.MethodDeclaration && node.AsteriskTokenSlot is not null && node.Name() is { Kind: Kind.Identifier, Text: "constructor" })
                Error(node.Name(), Diagnostic.Class_constructor_may_not_be_a_generator);
        }
        // Grammar checking for modifiers is done inside the function checkGrammarFunctionLikeDeclaration
        CheckFunctionOrMethodDeclaration(node);
        // method signatures already report "implementation not allowed in ambient context" elsewhere
        if (HasSyntacticModifier(node, ModifierFlags.Abstract) && node.Kind == Kind.MethodDeclaration && node.Body() is not null)
            Error(node, Diagnostic.Method_0_cannot_have_an_implementation_because_it_is_marked_abstract, DeclarationNameToString(node.Name()));
        // Private named methods are only allowed in class declarations
        if (IsPrivateIdentifier(node.Name()!) && GetContainingClass(node) is null)
            Error(node, Diagnostic.Private_identifiers_are_not_allowed_outside_class_bodies);
    }

    private void CheckClassStaticBlockDeclaration(Node node)
    {
        // Grammar checking
        CheckGrammarModifiers(node);
        ForEachChildCheck(node);
        if (node.Locals() is { Count: > 0 })
            RegisterForUnusedIdentifiersCheck(node);
    }

    private void CheckConstructorDeclaration(Node node)
    {
        // Grammar check on signature of constructor and modifier of the constructor is done in checkSignatureDeclaration function.
        CheckSignatureDeclaration(node);
        // Grammar check for checking only related to constructorDeclaration
        if (!CheckGrammarConstructorTypeParameters(node))
            CheckGrammarConstructorTypeAnnotation(node);
        CheckSourceElement(node.Body());
        var symbol = GetSymbolOfDeclaration(node)!;
        CheckFunctionOrConstructorSymbol(symbol);
        // exit early in the case of signature - super checks are not relevant to them
        if (NodeIsMissing(node.Body()))
            return;
        // TS 1.0 spec (April 2014): 8.3.2
        // Constructors of classes with no extends clause may not contain super calls, whereas
        // constructors of derived classes must contain at least one super call somewhere in their function body.
        var containingClassDecl = node.Parent!;
        if (GetClassExtendsHeritageElement(containingClassDecl) is null)
            return;
        var classExtendsNull = ClassDeclarationExtendsNull(containingClassDecl);
        var superCall = FindFirstSuperCall(node.Body()!);
        if (superCall is not null)
        {
            if (classExtendsNull)
                Error(superCall, Diagnostic.A_constructor_cannot_contain_a_super_call_when_its_class_extends_null);
            // A super call must be root-level in a constructor if both of the following are true:
            // - The containing class is a derived class.
            // - The constructor declares parameter properties
            //   or the containing class declares instance member variables with initializers.
            var superCallShouldBeRootLevel = !EmitStandardClassFields &&
                (node.Parent!.Members().Any(IsInstancePropertyWithInitializerOrPrivateIdentifierProperty) ||
                 node.Parameters().Any(static p => HasSyntacticModifier(p, ModifierFlags.ParameterPropertyModifier)));
            if (superCallShouldBeRootLevel)
            {
                // Until we have better flow analysis, it is an error to place the super call within any kind of block or conditional
                // See GH #8277
                if (!SuperCallIsRootLevelInConstructor(superCall, node.Body()!))
                {
                    Error(superCall, Diagnostic.A_super_call_must_be_a_root_level_statement_within_a_constructor_of_a_derived_class_that_contains_initialized_properties_parameter_properties_or_private_identifiers);
                }
                else
                {
                    Node? superCallStatement = null;
                    foreach (var statement in node.Body()!.Statements())
                    {
                        if (statement.Kind == Kind.ExpressionStatement && IsSuperCall(SkipOuterExpressions(statement.Expression()!, OuterExpressionKinds.All)))
                        {
                            superCallStatement = statement;
                            break;
                        }
                        if (NodeImmediatelyReferencesSuperOrThis(statement))
                            break;
                    }
                    // Until we have better flow analysis, it is an error to place the super call within any kind of block or conditional
                    // See GH #8277
                    if (superCallStatement is null)
                        Error(node, Diagnostic.A_super_call_must_be_the_first_statement_in_the_constructor_to_refer_to_super_or_this_when_a_derived_class_contains_initialized_properties_parameter_properties_or_private_identifiers);
                }
            }
        }
        else if (!classExtendsNull)
        {
            Error(node, Diagnostic.Constructors_for_derived_classes_must_contain_a_super_call);
        }
    }

    // compilerOptions.GetEmitStandardClassFields. Older targets lower the
    // initializer into the constructor even with define semantics enabled.
    private bool EmitStandardClassFields => compilerOptions.UseDefineForClassFields != false &&
        compilerOptions.GetEmitScriptTarget() >= ScriptTarget.ES2022;

    private static Node? FindFirstSuperCall(Node node)
    {
        Node? superCall = null;
        bool Visit(Node n)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (IsSuperCall(n))
            {
                superCall = n;
                return true;
            }
            if (IsFunctionLike(n))
                return false;
            return ForEachChildAny(n, Visit);
        }
        Visit(node);
        return superCall;
    }

    private static bool IsInstancePropertyWithInitializerOrPrivateIdentifierProperty(Node n) =>
        IsPrivateIdentifierClassElementDeclaration(n) || n.Kind == Kind.PropertyDeclaration && !IsStatic(n) && n.Initializer() is not null;

    private static bool SuperCallIsRootLevelInConstructor(Node superCall, Node body)
    {
        var superCallParent = WalkUpParenthesizedExpressions(superCall.Parent!)!;
        return superCallParent.Kind == Kind.ExpressionStatement && superCallParent.Parent == body;
    }

    private static bool NodeImmediatelyReferencesSuperOrThis(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (node.Kind)
        {
            case Kind.SuperKeyword or Kind.ThisKeyword:
                return true;
            case Kind.ArrowFunction or Kind.FunctionDeclaration or Kind.FunctionExpression or Kind.PropertyDeclaration:
                return false;
            case Kind.Block:
                if (node.Parent!.Kind is Kind.Constructor or Kind.MethodDeclaration or Kind.GetAccessor or Kind.SetAccessor)
                    return false;
                break;
        }
        return ForEachChildAny(node, NodeImmediatelyReferencesSuperOrThis);
    }

    private void CheckAccessorDeclaration(Node node)
    {
        // Grammar checking accessors
        if (!CheckGrammarFunctionLikeDeclaration(node) && !CheckGrammarAccessor(node))
            CheckGrammarComputedPropertyName(node.Name()!);
        var name = node.Name()!;
        if (name is { Kind: Kind.Identifier, Text: "constructor" } && IsClassLike(node.Parent!))
            Error(node.Name(), Diagnostic.Class_constructor_may_not_be_an_accessor);
        CheckDecorators(node);
        CheckSignatureDeclaration(node);
        if (node.Kind == Kind.GetAccessor)
        {
            if ((node.Flags & NodeFlags.Ambient) == 0 && NodeIsPresent(node.Body()) && (node.Flags & NodeFlags.HasImplicitReturn) != 0)
            {
                if ((node.Flags & NodeFlags.HasExplicitReturn) == 0)
                    Error(name, Diagnostic.A_get_accessor_must_return_a_value);
            }
        }
        // Do not use hasDynamicName here, because that returns false for well known symbols.
        // We want to perform checkComputedPropertyName for all computed properties, including
        // well known symbols.
        if (IsComputedPropertyName(name))
            CheckComputedPropertyName(name);
        if (HasBindableName(node))
        {
            // TypeScript 1.0 spec (April 2014): 8.4.3
            // Accessors for the same member name must specify the same accessibility.
            var symbol = GetSymbolOfDeclaration(node)!;
            var getter = GetDeclarationOfKind(symbol, Kind.GetAccessor);
            var setter = GetDeclarationOfKind(symbol, Kind.SetAccessor);
            if (getter is not null && setter is not null && (NodeLinksOf(getter).Flags & NodeCheckFlags.TypeChecked) == 0)
            {
                NodeLinksOf(getter).Flags |= NodeCheckFlags.TypeChecked;
                var getterFlags = getter.ModifierFlags();
                var setterFlags = setter.ModifierFlags();
                if ((getterFlags & ModifierFlags.Abstract) != (setterFlags & ModifierFlags.Abstract))
                {
                    Error(getter.Name(), Diagnostic.Accessors_must_both_be_abstract_or_non_abstract);
                    Error(setter.Name(), Diagnostic.Accessors_must_both_be_abstract_or_non_abstract);
                }
                if ((getterFlags & ModifierFlags.Protected) != 0 && (setterFlags & (ModifierFlags.Protected | ModifierFlags.Private)) == 0 ||
                    (getterFlags & ModifierFlags.Private) != 0 && (setterFlags & ModifierFlags.Private) == 0)
                {
                    Error(getter.Name(), Diagnostic.A_get_accessor_must_be_at_least_as_accessible_as_the_setter);
                    Error(setter.Name(), Diagnostic.A_get_accessor_must_be_at_least_as_accessible_as_the_setter);
                }
            }
        }
        var returnType = GetTypeOfAccessors(GetSymbolOfDeclaration(node)!);
        if (node.Kind == Kind.GetAccessor)
            CheckAllCodePathsInNonVoidFunctionReturnOrThrow(node, returnType);
        CheckSourceElement(node.Body());
    }

    // ---- functions ------------------------------------------------------------------------------

    private void CheckFunctionDeclaration(Node node)
    {
        CheckFunctionOrMethodDeclaration(node);
        CheckGrammarForGenerator(node);
        CheckCollisionsForDeclarationName(node, node.Name());
    }

    private void CheckFunctionOrMethodDeclaration(Node node)
    {
        CheckDecorators(node);
        CheckSignatureDeclaration(node);
        var functionFlags = GetFunctionFlags(node);
        // Do not use hasDynamicName here, because that returns false for well known symbols.
        // We want to perform checkComputedPropertyName for all computed properties, including
        // well known symbols.
        if (node.Name() is { } name && IsComputedPropertyName(name))
        {
            // This check will account for methods in class/interface declarations,
            // as well as accessors in classes/object literals
            CheckComputedPropertyName(name);
        }
        if (HasBindableName(node))
        {
            // first we want to check the local symbol that contain this declaration
            // - if node.localSymbol !== undefined - this is current declaration is exported and localSymbol points to the local symbol
            // - if node.localSymbol === undefined - this node is non-exported so we can just pick the result of getSymbolOfNode
            var symbol = GetSymbolOfDeclaration(node)!;
            var localSymbol = node.LocalSymbol() ?? symbol;
            CheckFunctionOrConstructorSymbol(localSymbol);
            if (symbol.Parent is not null)
            {
                // run check on export symbol to check that modifiers agree across all exported declarations
                CheckFunctionOrConstructorSymbol(symbol);
            }
        }
        var body = node.Body();
        CheckSourceElement(body);
        CheckAllCodePathsInNonVoidFunctionReturnOrThrow(node, GetReturnTypeFromAnnotation(node));
        if (node.Type() is null)
        {
            // Report an implicit any error if there is no body, no explicit return type, and node is not a private method
            // in an ambient context
            if (NodeIsMissing(body) && !IsPrivateWithinAmbient(node))
                ReportImplicitAny(node, AnyType, WideningKind.Normal);
            if ((functionFlags & FunctionFlags.Generator) != 0 && NodeIsPresent(body))
            {
                // A generator with a body and no type annotation can still cause errors. It can error if the
                // yielded values have no common supertype, or it can give an implicit any error if it has no
                // yielded values. The only way to trigger these errors is to try checking its return type.
                GetReturnTypeOfSignature(GetSignatureFromDeclaration(node));
            }
        }
    }

    private void CheckFunctionOrConstructorSymbol(Symbol symbol)
    {
        // Only check the symbol once
        if (constructorOrFunctionChecked.Add(symbol))
            CheckFunctionOrConstructorSymbolWorker(symbol);
    }

    private void CheckFunctionOrConstructorSymbolWorker(Symbol symbol)
    {
        const ModifierFlags flagsToCheck = ModifierFlags.Export | ModifierFlags.Ambient | ModifierFlags.Private | ModifierFlags.Protected | ModifierFlags.Abstract;
        var someNodeFlags = ModifierFlags.None;
        var allNodeFlags = flagsToCheck;
        var someHaveQuestionToken = false;
        var allHaveQuestionToken = true;
        var hasOverloads = false;
        Node? bodyDeclaration = null;
        Node? lastSeenNonAmbientDeclaration = null;
        Node? previousDeclaration = null;
        var declarations = symbol.Declarations ?? [];
        var isConstructor = (symbol.Flags & SymbolFlags.Constructor) != 0;
        var duplicateFunctionDeclaration = false;
        var multipleConstructorImplementation = false;
        var hasNonAmbientClass = false;
        var functionDeclarations = new List<Node>();

        Node GetCanonicalOverload(IReadOnlyList<Node> overloads, Node? implementation)
        {
            // Consider the canonical set of flags to be the flags of the bodyDeclaration or the first declaration
            // Error on all deviations from this canonical set of flags
            // The caveat is that if some overloads are defined in lib.d.ts, we don't want to
            // report the errors on those. To achieve this, we will say that the implementation is
            // the canonical signature only if it is in the same container as the first overload
            var implementationSharesContainerWithFirstOverload = implementation is not null && implementation.Parent == overloads[0].Parent;
            return implementationSharesContainerWithFirstOverload ? implementation! : overloads[0];
        }

        void CheckFlagAgreementBetweenOverloads(IReadOnlyList<Node> overloads, Node? implementation, ModifierFlags someOverloadFlags, ModifierFlags allOverloadFlags)
        {
            // Error if some overloads have a flag that is not shared by all overloads. To find the
            // deviations, we XOR someOverloadFlags with allOverloadFlags
            var someButNotAllOverloadFlags = someOverloadFlags ^ allOverloadFlags;
            if (someButNotAllOverloadFlags == 0)
                return;
            var canonicalFlags = GetEffectiveDeclarationFlags(GetCanonicalOverload(overloads, implementation), flagsToCheck);
            var groups = new List<(SourceFile File, List<Node> Overloads)>();
            foreach (var overload in overloads)
            {
                var sourceFile = GetSourceFileOfNode(overload);
                var index = groups.FindIndex(g => g.File == sourceFile);
                if (index < 0)
                    groups.Add((sourceFile, [overload]));
                else
                    groups[index].Overloads.Add(overload);
            }
            foreach (var (_, overloadsInFile) in groups)
            {
                var canonicalFlagsForFile = GetEffectiveDeclarationFlags(GetCanonicalOverload(overloadsInFile, implementation), flagsToCheck);
                foreach (var overload in overloadsInFile)
                {
                    var deviation = GetEffectiveDeclarationFlags(overload, flagsToCheck) ^ canonicalFlags;
                    var deviationInFile = GetEffectiveDeclarationFlags(overload, flagsToCheck) ^ canonicalFlagsForFile;
                    if ((deviationInFile & ModifierFlags.Export) != 0)
                        Error(GetNameOfDeclaration(overload), Diagnostic.Overload_signatures_must_all_be_exported_or_non_exported);
                    else if ((deviationInFile & ModifierFlags.Ambient) != 0)
                        Error(GetNameOfDeclaration(overload), Diagnostic.Overload_signatures_must_all_be_ambient_or_non_ambient);
                    else if ((deviation & (ModifierFlags.Private | ModifierFlags.Protected)) != 0)
                        Error(GetNameOfDeclaration(overload) ?? overload, Diagnostic.Overload_signatures_must_all_be_public_private_or_protected);
                    else if ((deviation & ModifierFlags.Abstract) != 0)
                        Error(GetNameOfDeclaration(overload), Diagnostic.Overload_signatures_must_all_be_abstract_or_non_abstract);
                }
            }
        }

        void CheckQuestionTokenAgreementBetweenOverloads(IReadOnlyList<Node> overloads, Node? implementation)
        {
            if (someHaveQuestionToken != allHaveQuestionToken)
            {
                var canonicalHasQuestionToken = IsOptionalDeclaration(GetCanonicalOverload(overloads, implementation));
                foreach (var o in overloads)
                {
                    if (IsOptionalDeclaration(o) != canonicalHasQuestionToken)
                        Error(GetNameOfDeclaration(o), Diagnostic.Overload_signatures_must_all_be_optional_or_required);
                }
            }
        }

        void ReportImplementationExpectedError(Node node)
        {
            var name = node.Name();
            if (name is not null && NodeIsMissing(name))
                return;
            var seen = false;
            Node? subsequentNode = null;
            foreach (var child in node.Parent!.Children)
            {
                if (seen)
                {
                    subsequentNode = child;
                    break;
                }
                seen = child == node;
            }
            // We may be here because of some extra nodes between overloads that could not be parsed into a valid node.
            // In this case the subsequent node is not really consecutive (.pos !== node.end), and we must ignore it here.
            if (subsequentNode is not null && subsequentNode.Pos == node.End)
            {
                if (subsequentNode.Kind == node.Kind)
                {
                    var subsequentName = subsequentNode.Name();
                    var errorNode = subsequentName ?? subsequentNode;
                    if (name is not null && subsequentName is not null &&
                        (IsPrivateIdentifier(name) && IsPrivateIdentifier(subsequentName) && name.Text == subsequentName.Text ||
                         IsComputedPropertyName(name) && IsComputedPropertyName(subsequentName) && IsTypeIdenticalTo(CheckComputedPropertyName(name), CheckComputedPropertyName(subsequentName)) ||
                         IsPropertyNameLiteral(name) && IsPropertyNameLiteral(subsequentName) && name.Text == subsequentName.Text))
                    {
                        var reportError = node.Kind is Kind.MethodDeclaration or Kind.MethodSignature && IsStatic(node) != IsStatic(subsequentNode);
                        // we can get here in two cases
                        // 1. mixed static and instance class members
                        // 2. something with the same name was defined before the set of overloads that prevents them from merging
                        // here we'll report error only for the first case since for second we should already report error in binder
                        if (reportError)
                            Error(errorNode, IsStatic(node) ? Diagnostic.Function_overload_must_be_static : Diagnostic.Function_overload_must_not_be_static);
                        return;
                    }
                    // Abstract methods can't have an implementation in the same class, so the next method can't be a misnamed one.
                    if (NodeIsPresent(subsequentNode.Body()) && !HasSyntacticModifier(node, ModifierFlags.Abstract))
                    {
                        Error(errorNode, Diagnostic.Function_implementation_name_must_be_0, DeclarationNameToString(name));
                        return;
                    }
                }
            }
            var reportNode = name ?? node;
            if (isConstructor)
            {
                Error(reportNode, Diagnostic.Constructor_implementation_is_missing);
            }
            else
            {
                // Report different errors regarding non-consecutive blocks of declarations depending on whether
                // the node in question is abstract.
                if (HasSyntacticModifier(node, ModifierFlags.Abstract))
                    Error(reportNode, Diagnostic.All_declarations_of_an_abstract_method_must_be_consecutive);
                else
                    Error(reportNode, Diagnostic.Function_implementation_is_missing_or_not_immediately_following_the_declaration);
            }
        }

        foreach (var node in declarations)
        {
            var inAmbientContext = (node.Flags & NodeFlags.Ambient) != 0;
            var inAmbientContextOrInterface = inAmbientContext || node.Parent is not null && (IsInterfaceDeclaration(node.Parent) || node.Parent.Kind == Kind.TypeLiteral);
            if (inAmbientContextOrInterface)
            {
                // check if declarations are consecutive only if they are non-ambient
                // 1. ambient declarations can be interleaved
                // 2. mixing ambient and non-ambient declarations is a separate error that will be reported - do not want to report an extra one
                previousDeclaration = null;
            }
            if (IsClassLike(node) && !inAmbientContext)
                hasNonAmbientClass = true;
            if (node.Kind is Kind.FunctionDeclaration or Kind.MethodDeclaration or Kind.MethodSignature or Kind.Constructor)
            {
                functionDeclarations.Add(node);
                var currentNodeFlags = GetEffectiveDeclarationFlags(node, flagsToCheck);
                someNodeFlags |= currentNodeFlags;
                allNodeFlags &= currentNodeFlags;
                someHaveQuestionToken = someHaveQuestionToken || IsOptionalDeclaration(node);
                allHaveQuestionToken = allHaveQuestionToken && IsOptionalDeclaration(node);
                var bodyIsPresent = NodeIsPresent(node.Body());
                if (bodyIsPresent && bodyDeclaration is not null)
                {
                    if (isConstructor)
                        multipleConstructorImplementation = true;
                    else
                        duplicateFunctionDeclaration = true;
                }
                else if (previousDeclaration is not null && previousDeclaration.Parent == node.Parent && previousDeclaration.End != node.Pos)
                {
                    ReportImplementationExpectedError(previousDeclaration);
                }
                if (bodyIsPresent)
                    bodyDeclaration ??= node;
                else
                    hasOverloads = true;
                previousDeclaration = node;
                if (!inAmbientContextOrInterface)
                    lastSeenNonAmbientDeclaration = node;
            }
        }
        if (multipleConstructorImplementation)
        {
            foreach (var declaration in functionDeclarations)
                Error(declaration, Diagnostic.Multiple_constructor_implementations_are_not_allowed);
        }
        if (duplicateFunctionDeclaration)
        {
            foreach (var declaration in functionDeclarations)
                Error(GetNameOfDeclaration(declaration) ?? declaration, Diagnostic.Duplicate_function_implementation);
        }
        if (hasNonAmbientClass && !isConstructor && (symbol.Flags & SymbolFlags.Function) != 0 && declarations.Count != 0)
        {
            var relatedDiagnostics = new List<CheckerDiagnostic>();
            foreach (var declaration in declarations)
            {
                if (IsClassDeclaration(declaration))
                    relatedDiagnostics.Add(CreateDiagnosticForNode(declaration, Diagnostic.Consider_adding_a_declare_modifier_to_this_class));
            }
            foreach (var declaration in declarations)
            {
                var diagnostic = declaration.Kind switch
                {
                    Kind.ClassDeclaration => Diagnostic.Class_declaration_cannot_implement_overload_list_for_0,
                    Kind.FunctionDeclaration => Diagnostic.Function_with_bodies_can_only_merge_with_classes_that_are_ambient,
                    _ => null,
                };
                if (diagnostic is not null)
                    Error(GetNameOfDeclaration(declaration) ?? declaration, diagnostic, symbol.Name).SetRelatedInfo(relatedDiagnostics.Count == 0 ? null : relatedDiagnostics);
            }
        }
        // Abstract methods can't have an implementation -- in particular, they don't need one.
        if (lastSeenNonAmbientDeclaration is not null && lastSeenNonAmbientDeclaration.Body() is null &&
            !HasSyntacticModifier(lastSeenNonAmbientDeclaration, ModifierFlags.Abstract) && !IsOptionalDeclaration(lastSeenNonAmbientDeclaration))
            ReportImplementationExpectedError(lastSeenNonAmbientDeclaration);
        if (hasOverloads)
        {
            CheckFlagAgreementBetweenOverloads(declarations, bodyDeclaration, someNodeFlags, allNodeFlags);
            CheckQuestionTokenAgreementBetweenOverloads(declarations, bodyDeclaration);
            if (bodyDeclaration is not null)
            {
                var signatures = GetSignaturesOfSymbol(symbol);
                var bodySignature = GetSignatureFromDeclaration(bodyDeclaration);
                foreach (var signature in signatures)
                {
                    if (!IsImplementationCompatibleWithOverload(bodySignature, signature))
                    {
                        var errorNode = signature.Declaration;
                        Error(errorNode, Diagnostic.This_overload_signature_is_not_compatible_with_its_implementation_signature)
                            .AddRelatedInfo(CreateDiagnosticForNode(bodyDeclaration, Diagnostic.The_implementation_signature_is_declared_here));
                        break;
                    }
                }
            }
        }
    }

    private static ModifierFlags GetEffectiveDeclarationFlags(Node n, ModifierFlags flagsToCheck)
    {
        var flags = GetCombinedModifierFlags(n);
        // children of classes (even ambient classes) should not be marked as ambient or export
        // because those flags have no useful semantics there.
        if (!IsInterfaceDeclaration(n.Parent) && !IsClassDeclaration(n.Parent) && !IsClassExpression(n.Parent) && (n.Flags & NodeFlags.Ambient) != 0)
        {
            var container = GetEnclosingContainer(n);
            if (container is not null && (container.Flags & NodeFlags.ExportContext) != 0 && (flags & ModifierFlags.Ambient) == 0 &&
                !(IsModuleBlock(n.Parent!) && IsGlobalScopeAugmentation(n.Parent!.Parent!)))
            {
                // It is nested in an ambient export context, which means it is automatically exported
                flags |= ModifierFlags.Export;
            }
            flags |= ModifierFlags.Ambient;
        }
        return flags & flagsToCheck;
    }

    private bool IsImplementationCompatibleWithOverload(Signature implementation, Signature overload)
    {
        var erasedSource = GetErasedSignature(implementation);
        var erasedTarget = GetErasedSignature(overload);
        // First see if the return types are compatible in either direction.
        var sourceReturnType = GetReturnTypeOfSignature(erasedSource);
        var targetReturnType = GetReturnTypeOfSignature(erasedTarget);
        if (targetReturnType == VoidType || IsTypeRelatedTo(targetReturnType, sourceReturnType, RelationKind.Assignable) ||
            IsTypeRelatedTo(sourceReturnType, targetReturnType, RelationKind.Assignable))
            return IsSignatureAssignableTo(erasedSource, erasedTarget, true);
        return false;
    }

    internal void CheckAllCodePathsInNonVoidFunctionReturnOrThrow(Node fn, Type? returnType)
    {
        var functionFlags = GetFunctionFlags(fn);
        Type? t = null;
        if (returnType is not null)
            t = UnwrapReturnType(returnType, functionFlags);
        // Functions with an explicitly specified return type that includes `void` or is exactly `any` or `undefined` don't
        // need any return statements.
        // `function* f(): Iterable<T>` says nothing of what it returns: the profile's library has `unknown` where TypeScript's has `any`.
        if (t is not null && (MaybeTypeOfKind(t, TypeFlags.Void) || (t.Flags & (TypeFlags.Any | TypeFlags.Undefined)) != 0 ||
            (t.Flags & TypeFlags.Unknown) != 0 && (functionFlags & FunctionFlags.Generator) != 0 && fn.Type() is { Kind: Kind.TypeReference } named && (named.TypeArgumentsList?.Count ?? 0) < 2 &&
                returnType!.Symbol?.Name is "Iterable" or "AsyncIterable" or "Iterator" or "AsyncIterator" && named.NameSlot is { Kind: Kind.Identifier } said && said.Text == returnType.Symbol.Name))
            return;
        // `function* f(): Iterator<number>`: what TypeScript's library leaves as any is unknown in the profile's.
        if (t is not null && (t.Flags & TypeFlags.Unknown) != 0 && (functionFlags & FunctionFlags.Generator) != 0 && fn.Type() is { } declared && (declared.TypeArgumentsList?.Count ?? 0) < 2)
            return;
        // If all we have is a function signature, or an arrow function with an expression body, then there is nothing to check.
        // also if HasImplicitReturn flag is not set this means that all codepaths in function body end with return or throw
        if (fn.Kind == Kind.MethodSignature || NodeIsMissing(fn.Body()) || !IsBlock(fn.Body()!) || !FunctionHasImplicitReturn(fn))
            return;
        var hasExplicitReturn = (fn.Flags & NodeFlags.HasExplicitReturn) != 0;
        var errorNode = fn.Type() ?? fn;
        if (t is not null && (t.Flags & TypeFlags.Never) != 0)
        {
            Error(errorNode, Diagnostic.A_function_returning_never_cannot_have_a_reachable_end_point);
        }
        else if (t is not null && !hasExplicitReturn)
        {
            // minimal check: function has syntactic return type annotation and no explicit return statements in the body
            // this function does not conform to the specification.
            Error(errorNode, Diagnostic.A_function_whose_declared_type_is_neither_undefined_void_nor_any_must_return_a_value);
        }
        else if (t is not null && strictNullChecks && !IsTypeAssignableTo(UndefinedType, t))
        {
            Error(errorNode, Diagnostic.Function_lacks_ending_return_statement_and_return_type_does_not_include_undefined);
        }
        else if (compilerOptions.NoImplicitReturns == true)
        {
            if (t is null)
            {
                // If return type annotation is omitted check if function has any explicit return statements.
                // If it does not have any - its inferred return type is void - don't do any checks.
                // Otherwise get inferred return type from function body and report error only if it is not void / anytype
                if (!hasExplicitReturn)
                    return;
                var inferredReturnType = GetReturnTypeOfSignature(GetSignatureFromDeclaration(fn));
                if (IsUnwrappedReturnTypeUndefinedVoidOrAny(fn, inferredReturnType))
                    return;
            }
            Error(errorNode, Diagnostic.Not_all_code_paths_return_a_value);
        }
    }

    // ---- variables ------------------------------------------------------------------------------

    private void CheckVariableStatement(Node node)
    {
        var declarationList = node.DeclarationListSlot!;
        if (!CheckGrammarModifiers(node) && !CheckGrammarVariableDeclarationList(declarationList))
            CheckGrammarForDisallowedBlockScopedVariableStatement(node);
        CheckVariableDeclarationList(declarationList);
    }

    private void CheckVariableDeclarationList(Node node) => CheckSourceElements(node.DeclarationsList ?? []);

    private void CheckVariableDeclaration(Node node)
    {
        CheckGrammarVariableDeclaration(node);
        CheckVariableLikeDeclaration(node);
    }

    private void CheckBindingElement(Node node)
    {
        CheckGrammarBindingElement(node);
        CheckVariableLikeDeclaration(node);
    }

    // Check variable, parameter, or property declaration
    private void CheckVariableLikeDeclaration(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        CheckDecorators(node);
        var name = node.Name();
        if (name is null)
            return; // Missing array binding elements have no name
        var typeNode = node.Type();
        var initializer = node.Initializer();
        if (!IsBindingElement(node))
            CheckSourceElement(typeNode);
        // For a computed property, just check the initializer and exit
        // Do not use hasDynamicName here, because that returns false for well known symbols.
        // We want to perform checkComputedPropertyName for all computed properties, including
        // well known symbols.
        if (IsComputedPropertyName(name))
        {
            CheckComputedPropertyName(name);
            if (initializer is not null)
                CheckExpressionCached(initializer);
        }
        if (IsBindingElement(node))
        {
            var propName = node.PropertyName();
            if (propName is not null && IsPrivateIdentifier(propName))
                GrammarErrorOnNode(propName, Diagnostic.Private_identifiers_cannot_be_used_in_destructuring_patterns);
            if (propName is not null && IsIdentifier(node.Name()) && IsPartOfParameterDeclaration(node) && NodeIsMissing(GetContainingFunction(node)!.Body()))
            {
                // type F = ({a: string}) => void;
                //               ^^^^^^
                // A return type can reference this name. Check after all references are known,
                // independently of the optional noUnusedLocals and noUnusedParameters checks.
                (SourceFileLinksOf(GetSourceFileOfNode(node)).RenamedBindingElementsInTypes ??= []).Add(node);
                GetTypeOfSymbol(GetSymbolOfDeclaration(node)!);
                return;
            }
            // check computed properties inside property names of binding elements
            if (propName is not null && IsComputedPropertyName(propName))
                CheckComputedPropertyName(propName);
            // check private/protected variable access
            var parent = node.Parent!.Parent!;
            var parentCheckMode = node.DotDotDotTokenSlot is not null ? CheckMode.RestBindingElement : CheckMode.Normal;
            var parentType = GetTypeForBindingElementParent(parent, parentCheckMode);
            var propNameName = propName ?? node.Name()!;
            if (parentType is not null && !IsBindingPattern(propNameName))
            {
                var exprType = GetLiteralTypeFromPropertyName(propNameName);
                if (IsTypeUsableAsPropertyName(exprType))
                {
                    var nameText = GetPropertyNameFromType(exprType);
                    var property = GetPropertyOfType(parentType, nameText);
                    if (property is not null)
                    {
                        // A destructuring is never a write-only reference.
                        MarkPropertyAsReferenced(property);
                        CheckPropertyAccessibility(node, parent.Initializer() is { Kind: Kind.SuperKeyword }, false, parentType, property);
                    }
                }
            }
        }
        // For a binding pattern, check contained binding elements
        if (IsBindingPattern(name))
            CheckSourceElements(name.ElementsList ?? []);
        // For a parameter declaration with an initializer, error and exit if the containing function doesn't have a body
        if (initializer is not null && IsPartOfParameterDeclaration(node) && NodeIsMissing(GetContainingFunction(node)!.Body()))
        {
            Error(node, Diagnostic.A_parameter_initializer_is_only_allowed_in_a_function_or_constructor_implementation);
            return;
        }
        // For a binding pattern, validate the initializer and exit
        if (IsBindingPattern(name))
        {
            if (IsInAmbientOrTypeNode(node))
                return;
            var needCheckInitializer = initializer is not null && node.Parent!.Parent!.Kind != Kind.ForInStatement;
            var needCheckWidenedType = !(name.ElementsList ?? []).Any(static n => n.Name() is not null);
            if (needCheckInitializer || needCheckWidenedType)
            {
                // Don't validate for-in initializer as it is already an error
                var widenedType = GetWidenedTypeForVariableLikeDeclaration(node, false);
                if (needCheckInitializer)
                {
                    var initializerType = CheckExpressionCached(initializer!);
                    if (strictNullChecks && needCheckWidenedType)
                        CheckNonNullNonVoidType(initializerType, node);
                    else
                        CheckInitializer(initializerType, GetWidenedTypeForVariableLikeDeclaration(node, false));
                }
                // check the binding pattern with empty elements
                if (needCheckWidenedType)
                {
                    if (name.Kind == Kind.ArrayBindingPattern)
                        CheckIteratedTypeOrElementType(IterationUse.Destructuring, widenedType, UndefinedType, node);
                    else if (strictNullChecks)
                        CheckNonNullNonVoidType(widenedType, node);
                }
            }
            return;
        }
        var symbol = GetSymbolOfDeclaration(node)!;
        if (name.Kind == Kind.BigIntLiteral)
            Error(name, Diagnostic.A_bigint_literal_cannot_be_used_as_a_property_name);
        var t = ConvertAutoToAny(GetTypeOfSymbol(symbol));
        if (node == symbol.ValueDeclaration)
        {
            // Node is the primary declaration of the symbol, just validate the initializer
            // Don't validate for-in initializer as it is already an error
            if (initializer is not null && node.Parent?.Parent?.Kind != Kind.ForInStatement)
            {
                var initializerType = CheckExpressionCached(initializer);
                CheckInitializer(initializerType, t);
                if (node.Kind == Kind.VariableDeclaration && (node.Parent!.Flags & NodeFlags.Using) != 0)
                    CheckDisposableInitializer(node, initializer, initializerType);
            }
            if ((symbol.Declarations?.Count ?? 0) > 1)
            {
                if (symbol.Declarations!.Any(d => d != node && IsVariableLike(d) && !AreDeclarationFlagsIdentical(d, node)))
                    Error(name, Diagnostic.All_declarations_of_0_must_have_identical_modifiers, DeclarationNameToString(name));
            }
        }
        else
        {
            // Node is a secondary declaration, check that type is identical to primary declaration and check that
            // initializer is consistent with type associated with the node
            var declarationType = ConvertAutoToAny(GetWidenedTypeForVariableLikeDeclaration(node, false));
            if (!IsErrorType(t) && !IsErrorType(declarationType) && !IsTypeIdenticalTo(t, declarationType) && (symbol.Flags & SymbolFlags.Assignment) == 0)
                ErrorNextVariableOrPropertyDeclarationMustHaveSameType(symbol.ValueDeclaration, t, node, declarationType);
            if (initializer is not null)
                CheckInitializer(CheckExpressionCached(initializer), declarationType);
            if (symbol.ValueDeclaration is not null && !AreDeclarationFlagsIdentical(node, symbol.ValueDeclaration))
                Error(name, Diagnostic.All_declarations_of_0_must_have_identical_modifiers, DeclarationNameToString(name));
        }
        if (node.Kind is not (Kind.PropertyDeclaration or Kind.PropertySignature))
        {
            // We know we don't have a binding pattern or computed name here
            CheckExportsOnMergedDeclarations(node);
            if (node.Kind is Kind.VariableDeclaration or Kind.BindingElement)
                CheckVarDeclaredNamesNotShadowed(node);
            CheckCollisionsForDeclarationName(node, node.Name());
        }

        // spec: TypeScript profile sections 2 and 3. Only the relation of
        // the default to the binding owns these errors. Checking expressions
        // nested inside the default may produce unrelated diagnostics.
        void CheckInitializer(Type source, Type target)
        {
            List<CheckerDiagnostic>? errors = IsBindingElement(node) ? [] : null;
            CheckTypeAssignableToAndOptionallyElaborate(source, target, node, initializer, null, errors);
            if (errors is null)
                return;
            foreach (var error in errors)
            {
                error.IsBindingDefaultError = true;
                AddDiagnostic(error);
            }
        }
    }

    private static bool IsVariableLike(Node node) => node.Kind is Kind.BindingElement or Kind.EnumMember or Kind.Parameter or
        Kind.PropertyAssignment or Kind.PropertyDeclaration or Kind.PropertySignature or Kind.ShorthandPropertyAssignment or Kind.VariableDeclaration;

    private void ErrorNextVariableOrPropertyDeclarationMustHaveSameType(Node? firstDeclaration, Type firstType, Node nextDeclaration, Type nextType)
    {
        var nextDeclarationName = GetNameOfDeclaration(nextDeclaration);
        var message = nextDeclaration.Kind is Kind.PropertyDeclaration or Kind.PropertySignature
            ? Diagnostic.Subsequent_property_declarations_must_have_the_same_type_Property_0_must_be_of_type_1_but_here_has_type_2
            : Diagnostic.Subsequent_variable_declarations_must_have_the_same_type_Variable_0_must_be_of_type_1_but_here_has_type_2;
        var declName = DeclarationNameToString(nextDeclarationName);
        var err = Error(nextDeclarationName, message, declName, TypeToString(firstType), TypeToString(nextType));
        if (firstDeclaration is not null)
            err.AddRelatedInfo(CreateDiagnosticForNode(firstDeclaration, Diagnostic.X_0_was_also_declared_here, declName));
    }

    private void CheckVarDeclaredNamesNotShadowed(Node node)
    {
        // skip block-scoped variables and parameters
        if ((GetCombinedNodeFlags(node) & NodeFlags.BlockScoped) != 0 || IsPartOfParameterDeclaration(node))
            return;
        // NOTE: in ES6 spec initializer is required in variable declarations where name is binding pattern
        // so we'll always treat binding elements as initialized
        var symbol = GetSymbolOfDeclaration(node)!;
        var name = node.Name()!;
        if ((symbol.Flags & SymbolFlags.FunctionScopedVariable) != 0)
        {
            if (!IsIdentifier(name))
                return;
            var localDeclarationSymbol = ResolveName(node, name.Text, SymbolFlags.Variable, null, false, false);
            if (localDeclarationSymbol is not null && localDeclarationSymbol != symbol && (localDeclarationSymbol.Flags & SymbolFlags.BlockScopedVariable) != 0)
            {
                if ((GetDeclarationNodeFlagsFromSymbol(localDeclarationSymbol) & NodeFlags.BlockScoped) != 0)
                {
                    var varDeclList = FindAncestor(localDeclarationSymbol.ValueDeclaration, static n => n.Kind == Kind.VariableDeclarationList);
                    Node? container = null;
                    if (varDeclList?.Parent is { Kind: Kind.VariableStatement } statement && statement.Parent is not null)
                        container = statement.Parent;
                    // names of block-scoped and function scoped variables can collide only
                    // if block scoped variable is defined in the function\module\source file scope (because of variable hoisting)
                    var namesShareScope = container is not null && (IsBlock(container) && IsFunctionLike(container.Parent) ||
                        IsModuleBlock(container) || IsModuleDeclaration(container) || IsSourceFile(container));
                    // here we know that function scoped variable is "shadowed" by block scoped one
                    // a var declaration can't hoist past a lexical declaration and it results in a SyntaxError at runtime
                    if (!namesShareScope)
                    {
                        var shadowedName = SymbolToString(localDeclarationSymbol);
                        Error(node, Diagnostic.Cannot_initialize_outer_scoped_variable_0_in_the_same_scope_as_block_scoped_declaration_1, shadowedName, shadowedName);
                    }
                }
            }
        }
    }

    private static bool AreDeclarationFlagsIdentical(Node left, Node right)
    {
        if (IsParameterDeclaration(left) && IsVariableDeclaration(right) || IsVariableDeclaration(left) && IsParameterDeclaration(right))
        {
            // Differences in optionality between parameters and variables are allowed.
            return true;
        }
        if (IsOptionalDeclaration(left) != IsOptionalDeclaration(right))
            return false;
        const ModifierFlags interestingFlags = ModifierFlags.Private | ModifierFlags.Protected | ModifierFlags.Async | ModifierFlags.Abstract | ModifierFlags.Readonly | ModifierFlags.Static;
        return (left.ModifierFlags() & interestingFlags) == (right.ModifierFlags() & interestingFlags);
    }

    internal Type CheckNonNullNonVoidType(Type t, Node node)
    {
        var nonNullType = CheckNonNullType(t, node);
        if ((nonNullType.Flags & TypeFlags.Void) != 0)
        {
            if (IsEntityNameExpression(node))
            {
                var nodeText = EntityNameToString(node);
                if (IsIdentifier(node) && nodeText == "undefined")
                {
                    Error(node, Diagnostic.The_value_0_cannot_be_used_here, nodeText);
                    return nonNullType;
                }
                if (nodeText.Length < 100)
                {
                    Error(node, Diagnostic.X_0_is_possibly_undefined, nodeText);
                    return nonNullType;
                }
            }
            Error(node, Diagnostic.Object_is_possibly_undefined);
        }
        return nonNullType;
    }

    // ---- type aliases, enums, namespaces ------------------------------------------------------------

    private void CheckTypeAliasDeclaration(Node node)
    {
        // Grammar checking
        CheckGrammarModifiers(node);
        CheckTypeNameIsReserved(node.Name()!, Diagnostic.Type_alias_name_cannot_be_0);
        if (!ContainerAllowsBlockScopedVariable(node.Parent!))
            GrammarErrorOnNode(node, Diagnostic.X_0_declarations_can_only_be_declared_inside_a_block, "type");
        CheckExportsOnMergedDeclarations(node);
        var typeNode = node.Type();
        var typeParameters = node.TypeParameters();
        CheckTypeParameters(typeParameters);
        if (typeNode is { Kind: Kind.IntrinsicKeyword })
        {
            if (!(typeParameters.Count == 0 && node.Name()!.Text == "BuiltinIteratorReturn" ||
                  typeParameters.Count == 1 && node.Name()!.Text is "Uppercase" or "Lowercase" or "Capitalize" or "Uncapitalize" or "NoInfer"))
                Error(typeNode, Diagnostic.The_intrinsic_keyword_can_only_be_used_to_declare_compiler_provided_intrinsic_types);
            return;
        }
        CheckSourceElement(typeNode);
        RegisterForUnusedIdentifiersCheck(node);
    }

    private void CheckExportsOnMergedDeclarations(Node node)
    {
        // If localSymbol is defined on node then node itself is exported - check is required.
        var symbol = node.LocalSymbol();
        if (symbol is null)
        {
            // Local symbol is undefined => this declaration is non-exported.
            // However, symbol might contain other declarations that are exported.
            symbol = GetSymbolOfDeclaration(node);
            if (symbol?.ExportSymbol is null)
            {
                // This is a pure local symbol (all declarations are non-exported) - no need to check anything.
                return;
            }
        }
        if ((symbol.Declarations?.Count ?? 0) < 2 || !mergedExportsChecked.Add(symbol))
            return;
        var exportedDeclarationSpaces = DeclarationSpaces.None;
        var nonExportedDeclarationSpaces = DeclarationSpaces.None;
        var defaultExportedDeclarationSpaces = DeclarationSpaces.None;
        foreach (var d in symbol.Declarations!)
        {
            var declarationSpaces = GetDeclarationSpaces(d);
            var effectiveDeclarationFlags = GetEffectiveDeclarationFlags(d, ModifierFlags.Export | ModifierFlags.Default);
            if ((effectiveDeclarationFlags & ModifierFlags.Export) != 0)
            {
                if ((effectiveDeclarationFlags & ModifierFlags.Default) != 0)
                    defaultExportedDeclarationSpaces |= declarationSpaces;
                else
                    exportedDeclarationSpaces |= declarationSpaces;
            }
            else
            {
                nonExportedDeclarationSpaces |= declarationSpaces;
            }
        }
        // Spaces for anything not declared a 'default export'.
        var nonDefaultExportedDeclarationSpaces = exportedDeclarationSpaces | nonExportedDeclarationSpaces;
        var commonDeclarationSpacesForExportsAndLocals = exportedDeclarationSpaces & nonExportedDeclarationSpaces;
        var commonDeclarationSpacesForDefaultAndNonDefault = defaultExportedDeclarationSpaces & nonDefaultExportedDeclarationSpaces;
        if (commonDeclarationSpacesForExportsAndLocals != 0 || commonDeclarationSpacesForDefaultAndNonDefault != 0)
        {
            // declaration spaces for exported and non-exported declarations intersect
            foreach (var d in symbol.Declarations!)
            {
                var declarationSpaces = GetDeclarationSpaces(d);
                var name = GetNameOfDeclaration(d);
                // Only error on the declarations that contributed to the intersecting spaces.
                if ((declarationSpaces & commonDeclarationSpacesForDefaultAndNonDefault) != 0)
                    Error(name, Diagnostic.Merged_declaration_0_cannot_include_a_default_export_declaration_Consider_adding_a_separate_export_default_0_declaration_instead, DeclarationNameToString(name));
                else if ((declarationSpaces & commonDeclarationSpacesForExportsAndLocals) != 0)
                    Error(name, Diagnostic.Individual_declarations_in_merged_declaration_0_must_be_all_exported_or_all_local, DeclarationNameToString(name));
            }
        }
    }

    private DeclarationSpaces GetDeclarationSpaces(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (node.Kind)
        {
            case Kind.InterfaceDeclaration or Kind.TypeAliasDeclaration or Kind.JSTypeAliasDeclaration:
                return DeclarationSpaces.ExportType;
            case Kind.ModuleDeclaration:
                if (IsAmbientModule(node) || GetModuleInstanceState(node) != ModuleInstanceState.NonInstantiated)
                    return DeclarationSpaces.ExportNamespace | DeclarationSpaces.ExportValue;
                return DeclarationSpaces.ExportNamespace;
            case Kind.ClassDeclaration or Kind.EnumDeclaration or Kind.EnumMember:
                return DeclarationSpaces.ExportType | DeclarationSpaces.ExportValue;
            case Kind.SourceFile:
                return DeclarationSpaces.ExportType | DeclarationSpaces.ExportValue | DeclarationSpaces.ExportNamespace;
            case Kind.ExportAssignment or Kind.BinaryExpression:
            {
                var expression = node.Kind == Kind.ExportAssignment ? node.Expression()! : node.RightSlot!;
                // Export assigned entity name expressions act as aliases and should fall through, otherwise they export values.
                if (!IsEntityNameExpression(expression) || (GetSymbolOfDeclaration(node)!.Flags & SymbolFlags.Alias) == 0)
                    return DeclarationSpaces.ExportValue;
                return GetAliasDeclarationSpaces(node);
            }
            case Kind.ImportEqualsDeclaration or Kind.NamespaceImport or Kind.ImportClause:
                return GetAliasDeclarationSpaces(node);
            case Kind.VariableDeclaration or Kind.BindingElement or Kind.FunctionDeclaration or Kind.ImportSpecifier:
                return DeclarationSpaces.ExportValue;
            case Kind.MethodSignature or Kind.PropertySignature:
                return DeclarationSpaces.ExportType;
        }
        return DeclarationSpaces.None;
    }

    // The alias case of getDeclarationSpaces (its fallthrough target).
    private DeclarationSpaces GetAliasDeclarationSpaces(Node node)
    {
        var result = DeclarationSpaces.None;
        var target = ResolveAlias(GetSymbolOfDeclaration(node)!);
        foreach (var d in target.Declarations ?? [])
            result |= GetDeclarationSpaces(d);
        return result;
    }

    private void CheckEnumDeclaration(Node node)
    {
        CheckGrammarModifiers(node);
        CheckCollisionsForDeclarationName(node, node.Name());
        CheckExportsOnMergedDeclarations(node);
        CheckSourceElements(node.Members());
        ComputeEnumMemberValues(node);
        // Spec 2014 - Section 9.3:
        // It isn't possible for one enum declaration to continue the automatic numbering sequence of another,
        // and when an enum type has multiple declarations, only one declaration is permitted to omit a value
        // for the first member.
        //
        // Only perform this check once per symbol
        var enumSymbol = GetSymbolOfDeclaration(node)!;
        var links = DeclaredTypeLinksOf(enumSymbol);
        if (!links.EnumChecked)
        {
            links.EnumChecked = true;
            if ((enumSymbol.Declarations?.Count ?? 0) > 1)
            {
                var firstEnumDeclaration = GetDeclarationOfKind(enumSymbol, Kind.EnumDeclaration)!;
                var enumIsConst = IsEnumConst(firstEnumDeclaration);
                // check that const is placed\omitted on all enum declarations
                foreach (var decl in enumSymbol.Declarations!)
                {
                    if (IsEnumDeclaration(decl) && IsEnumConst(decl) != enumIsConst)
                        Error(GetNameOfDeclaration(decl), Diagnostic.Enum_declarations_must_all_be_const_or_non_const);
                }
            }
            var seenEnumMissingInitialInitializer = false;
            foreach (var declaration in enumSymbol.Declarations ?? [])
            {
                // return true if we hit a violation of the rule, false otherwise
                if (declaration.Kind != Kind.EnumDeclaration)
                    continue;
                var members = declaration.Members();
                if (members.Count == 0)
                    continue;
                var firstEnumMember = members[0];
                if (firstEnumMember.Initializer() is null)
                {
                    if (seenEnumMissingInitialInitializer)
                        Error(firstEnumMember.Name(), Diagnostic.In_an_enum_with_multiple_declarations_only_one_declaration_can_omit_an_initializer_for_its_first_enum_element);
                    else
                        seenEnumMissingInitialInitializer = true;
                }
            }
        }
    }

    private void CheckEnumMember(Node node)
    {
        if (IsPrivateIdentifier(node.Name()!))
            Error(node, Diagnostic.An_enum_member_cannot_be_named_with_a_private_identifier);
        if (IsComputedPropertyName(node.Name()!))
            CheckExpression(node.Name()!.Expression()!);
        if (node.Initializer() is { } initializer)
            CheckExpression(initializer);
    }

    private void CheckModuleDeclaration(Node node)
    {
        if (node.Body() is { } body)
        {
            CheckSourceElement(body);
            if (!IsGlobalScopeAugmentation(node))
                RegisterForUnusedIdentifiersCheck(node);
        }
        var isGlobalAugmentation = IsGlobalScopeAugmentation(node);
        var inAmbientContext = (node.Flags & NodeFlags.Ambient) != 0;
        if (isGlobalAugmentation && !inAmbientContext)
            Error(node.Name(), Diagnostic.Augmentations_for_the_global_scope_should_have_declare_modifier_unless_they_appear_in_already_ambient_context);
        var isAmbientExternalModule = IsAmbientModule(node);
        var contextErrorMessage = isAmbientExternalModule
            ? Diagnostic.An_ambient_module_declaration_is_only_allowed_at_the_top_level_in_a_file
            : Diagnostic.A_namespace_declaration_is_only_allowed_at_the_top_level_of_a_namespace_or_module;
        if (CheckGrammarModuleElementContext(node, contextErrorMessage))
        {
            // If we hit a module declaration in an illegal context, just bail out to avoid cascading errors.
            return;
        }
        if (!CheckGrammarModifiers(node))
        {
            if (!inAmbientContext && node.Name()!.Kind == Kind.StringLiteral)
                GrammarErrorOnNode(node.Name()!, Diagnostic.Only_ambient_modules_can_use_quoted_names);
        }
        if (IsIdentifier(node.Name()))
        {
            CheckCollisionsForDeclarationName(node, node.Name());
            if (IsModuleKeywordDeclaration(node))
                Error(node.Name(), Diagnostic.A_namespace_declaration_should_not_be_declared_using_the_module_keyword_Please_use_the_namespace_keyword_instead);
        }
        CheckExportsOnMergedDeclarations(node);
        var symbol = GetSymbolOfDeclaration(node)!;
        // The following checks only apply on a non-ambient instantiated module declaration.
        if ((symbol.Flags & SymbolFlags.ValueModule) != 0 && !inAmbientContext && IsInstantiatedModule(node, compilerOptions.ShouldPreserveConstEnums()))
        {
            if (VerbatimCommonJsExport(node) && node.Modifiers()?.FirstOrDefault(static m => m.Kind == Kind.ExportKeyword) is { } export)
                Error(export, Diagnostic.VerbatimCommonJsExportError);
            if (compilerOptions.GetIsolatedModules() && GetSourceFileOfNode(node).ExternalModuleIndicator is null)
                Error(node.Name(), Diagnostic.Namespaces_are_not_allowed_in_global_script_files_when_0_is_enabled_If_this_file_is_not_intended_to_be_a_global_script_set_moduleDetection_to_force_or_add_an_empty_export_statement,
                    GetIsolatedModulesLikeFlagName());
            if ((symbol.Declarations?.Count ?? 0) > 1)
            {
                var firstNonAmbientClassOrFunc = GetFirstNonAmbientClassOrFunctionDeclaration(symbol);
                if (firstNonAmbientClassOrFunc is not null)
                {
                    if (GetSourceFileOfNode(node) != GetSourceFileOfNode(firstNonAmbientClassOrFunc))
                        Error(node.Name(), Diagnostic.A_namespace_declaration_cannot_be_in_a_different_file_from_a_class_or_function_with_which_it_is_merged);
                    else if (node.Pos < firstNonAmbientClassOrFunc.Pos)
                        Error(node.Name(), Diagnostic.A_namespace_declaration_cannot_be_located_prior_to_a_class_or_function_with_which_it_is_merged);
                }
            }
        }
        if (isAmbientExternalModule)
        {
            if (IsExternalModuleAugmentation(node))
            {
                // Only check an applied augmentation. Failed resolution already
                // diagnoses its target and must not cause cascading errors.
                if ((isGlobalAugmentation || (symbol.Flags & SymbolFlags.Transient) != 0) &&
                    node.Body() is { } augmentationBody)
                    foreach (var statement in augmentationBody.Statements())
                        CheckModuleAugmentationElement(statement);
            }
            else if (IsGlobalSourceFile(node.Parent!))
            {
                if (isGlobalAugmentation)
                    Error(node.Name(), Diagnostic.Augmentations_for_the_global_scope_can_only_be_directly_nested_in_external_modules_or_ambient_module_declarations);
                else if (IsExternalModuleNameRelative(node.Name()!.Text))
                    Error(node.Name(), Diagnostic.Ambient_module_declaration_cannot_specify_relative_module_name);
            }
            else
            {
                if (isGlobalAugmentation)
                    Error(node.Name(), Diagnostic.Augmentations_for_the_global_scope_can_only_be_directly_nested_in_external_modules_or_ambient_module_declarations);
                else
                    // Node is not an augmentation and is not located on the script level.
                    // This means that this is declaration of ambient module that is located in other module or namespace which is prohibited.
                    Error(node.Name(), Diagnostic.Ambient_modules_cannot_be_nested_in_other_modules_or_namespaces);
            }
        }
    }

    // ModuleDeclaration.Keyword == KindModuleKeyword: the adapter keeps the keyword in the text.
    private static bool IsModuleKeywordDeclaration(Node node)
    {
        if (node.Name() is not { Kind: Kind.Identifier } || IsGlobalScopeAugmentation(node))
            return false;
        var text = GetSourceFileOfNode(node).SourceText;
        // A dotted namespace's inner declarations start after the dot (the implicit export): no keyword.
        if (node.Parent is { Kind: Kind.ModuleDeclaration })
            return false;
        var namePos = ErrorRanges.SkipTrivia(text, node.Name()!.Pos);
        var pos = ErrorRanges.SkipTrivia(text, node.Pos);
        while (pos < namePos)
        {
            var end = ErrorRanges.ScanTokenEnd(text, pos);
            if (end <= pos)
                break;
            if (text.AsSpan(pos, end - pos) is "module")
                return true;
            if (text.AsSpan(pos, end - pos) is "namespace")
                return false;
            pos = ErrorRanges.SkipTrivia(text, end);
        }
        return false;
    }

    // tspath.IsExternalModuleNameRelative
    internal static bool IsExternalModuleNameRelative(string moduleName) =>
        moduleName.StartsWith("./", StringComparison.Ordinal) || moduleName.StartsWith("../", StringComparison.Ordinal) ||
        moduleName is "." or ".." || moduleName.StartsWith('/') || moduleName.Length >= 2 && moduleName[1] == ':';

    private static Node? GetFirstNonAmbientClassOrFunctionDeclaration(Symbol symbol)
    {
        foreach (var declaration in symbol.Declarations ?? [])
        {
            if ((declaration.Kind == Kind.ClassDeclaration || declaration.Kind == Kind.FunctionDeclaration && NodeIsPresent(declaration.Body())) &&
                (declaration.Flags & NodeFlags.Ambient) == 0)
                return declaration;
        }
        return null;
    }

    // ---- imports and exports ----------------------------------------------------------------------

    private void CheckImportDeclaration(Node node)
    {
        // Grammar checking
        if (CheckGrammarModuleElementContext(node, IsJavaScriptSource(GetSourceFileOfNode(node))
            ? Diagnostic.ImportDeclarationNotAtTopLevel
            : Diagnostic.An_import_declaration_can_only_be_used_at_the_top_level_of_a_namespace_or_module))
        {
            // If we hit an import declaration in an illegal context, just bail out to avoid cascading errors.
            return;
        }
        if (!CheckGrammarModifiers(node) && node.Modifiers() is not null)
            GrammarErrorOnFirstToken(node, Diagnostic.An_import_declaration_cannot_have_modifiers);
        if (CheckExternalImportOrExportDeclaration(node) && node.ImportClauseSlot is { } clause)
        {
            if (clause.IsTypeOnly && clause.NamedBindingsSlot is { } named)
            {
                if (clause.Name() is not null && (clause.Flags & NodeFlags.JSDoc) == 0)
                {
                    GrammarErrorOnNode(clause, Diagnostic.CombinedTypeOnlyImport);
                    return;
                }
                if (named.Kind == Kind.NamedImports && CheckGrammarTypeOnlyNamedImportsOrExports(named))
                    return;
            }
            if (GetImportPhaseError(clause) is { } error)
            {
                GrammarErrorOnNode(clause, error);
                return;
            }
            if (clause.Name() is not null)
                CheckImportBinding(clause);
            if (clause.NamedBindingsSlot is { } bindings)
            {
                if (bindings.Kind == Kind.NamespaceImport)
                    CheckImportBinding(bindings);
                else if (ResolveExternalModuleName(node, node.ModuleSpecifierSlot) is not null)
                    foreach (var binding in bindings.ElementsList ?? [])
                        CheckImportBinding(binding);
            }
            CheckJsonImportAttributes(node);
        }
    }

    private void CheckImportBinding(Node node)
    {
        CheckCollisionsForDeclarationName(node, node.Name());
        CheckAliasSymbol(node);
        if (node.Kind == Kind.ImportSpecifier)
            CheckModuleExportName(node.PropertyName(), allowStringLiteral: true);
    }

    private bool CheckExternalImportOrExportDeclaration(Node node)
    {
        var moduleName = node.Kind == Kind.ImportEqualsDeclaration ? node.ModuleSpecifierSlot?.Expression() : node.ModuleSpecifierSlot;
        if (moduleName is null || NodeIsMissing(moduleName))
        {
            // Should be a parse error.
            return false;
        }
        if (!IsStringLiteral(moduleName))
        {
            Error(moduleName, Diagnostic.String_literal_expected);
            return false;
        }
        var inAmbientExternalModule = IsModuleBlock(node.Parent!) && IsAmbientModule(node.Parent!.Parent!);
        if (!IsSourceFile(node.Parent) && !inAmbientExternalModule)
        {
            Error(moduleName, IsExportDeclaration(node) ? Diagnostic.Export_declarations_are_not_permitted_in_a_namespace : Diagnostic.Import_declarations_in_a_namespace_cannot_reference_a_module);
            return false;
        }
        // Top-level imports and exports of an augmentation have their own
        // TS2666/TS2667 checks. Keep resolving the reference for other errors.
        if (inAmbientExternalModule && IsExternalModuleNameRelative(moduleName.Text) &&
            !IsExternalModuleAugmentation(node.Parent!.Parent!))
        {
            // TypeScript 1.0 spec (April 2013): 12.1.6
            // An ExternalImportDeclaration in an AmbientExternalModuleDeclaration may reference
            // other external modules only through top - level external module names.
            // Relative external module names are not permitted.
            Error(node, Diagnostic.Import_or_export_declaration_in_an_ambient_module_declaration_cannot_reference_module_through_relative_module_name);
            return false;
        }
        // Resolve unused declarations as well as references. This includes
        // imports and re-exports nested in ambient modules. Import assignments
        // resolve their own external reference through the alias target.
        if (node.Kind != Kind.ImportEqualsDeclaration)
            ResolveImportModule(moduleName);
        return true;
    }

    private void CheckImportEqualsDeclaration(Node node)
    {
        if (CheckGrammarModuleElementContext(node, Diagnostic.An_import_declaration_can_only_be_used_at_the_top_level_of_a_namespace_or_module))
            return; // If we hit an import declaration in an illegal context, just bail out to avoid cascading errors.
        CheckGrammarModifiers(node);
        var external = node.ModuleSpecifierSlot?.Kind == Kind.ExternalModuleReference;
        if (external && !CheckExternalImportOrExportDeclaration(node))
            return;
        CheckImportBinding(node);
        if (external)
            CheckImportAssignmentFormat(node);
        else
            CheckInternalImportEquals(node);
    }

    private void CheckExportDeclaration(Node node)
    {
        if (CheckGrammarModuleElementContext(node, IsJavaScriptSource(GetSourceFileOfNode(node))
            ? Diagnostic.ExportDeclarationNotAtTopLevel
            : Diagnostic.An_export_declaration_can_only_be_used_at_the_top_level_of_a_namespace_or_module))
            return; // If we hit an export in an illegal context, just bail out to avoid cascading errors.
        if (!CheckGrammarModifiers(node) && node.Modifiers() is not null)
            GrammarErrorOnFirstToken(node, Diagnostic.An_export_declaration_cannot_have_modifiers);
        if (node.IsTypeOnly && node.ExportClauseSlot is { Kind: Kind.NamedExports } named)
            CheckGrammarTypeOnlyNamedImportsOrExports(named);
        var moduleSpecifier = node.ModuleSpecifierSlot;
        if (moduleSpecifier is null || CheckExternalImportOrExportDeclaration(node))
        {
            var exportClause = node.ExportClauseSlot;
            if (exportClause is not null && !IsNamespaceExport(exportClause))
            {
                // export { x, y }
                // export { x, y } from "foo"
                foreach (var binding in exportClause.ElementsList ?? [])
                    CheckExportSpecifier(binding);
                var inAmbientExternalModule = IsModuleBlock(node.Parent!) && IsAmbientModule(node.Parent!.Parent!);
                var inAmbientNamespaceDeclaration = !inAmbientExternalModule && IsModuleBlock(node.Parent!) && moduleSpecifier is null && (node.Flags & NodeFlags.Ambient) != 0;
                if (!IsSourceFile(node.Parent) && !inAmbientExternalModule && !inAmbientNamespaceDeclaration)
                    Error(node, Diagnostic.Export_declarations_are_not_permitted_in_a_namespace);
            }
            else if (moduleSpecifier is not null &&
                ResolveExternalModuleName(node, moduleSpecifier) is { } module &&
                module.Exports?.Get(InternalSymbolName.ExportEquals) is not null)
                Error(moduleSpecifier, Diagnostic.Module_0_uses_export_and_cannot_be_used_with_export_Asterisk, SymbolToString(module));
            else if (exportClause is not null)
            {
                CheckAliasSymbol(exportClause);
                CheckModuleExportName(exportClause.Name(), allowStringLiteral: true);
            }
        }
    }

    private void CheckExportSpecifier(Node node)
    {
        // Resolve the target even when nobody imports this export. The local
        // lookup below keeps the alias and deliberately omits missing-name errors.
        CheckAliasSymbol(node);
        var hasModuleSpecifier = node.Parent!.Parent!.ModuleSpecifierSlot is not null;
        CheckModuleExportName(node.PropertyName(), allowStringLiteral: hasModuleSpecifier);
        CheckModuleExportName(node.Name(), allowStringLiteral: true);
        if (!hasModuleSpecifier)
        {
            var exportedName = node.PropertyName() ?? node.Name()!;
            if (exportedName.Kind == Kind.StringLiteral)
                return; // Skip for invalid syntax like this: export { "x" }
            // find immediate value referenced by exported name (SymbolFlags.Alias is set so we don't chase down aliases)
            var symbol = ResolveName(exportedName, exportedName.Text, SymbolFlags.Value | SymbolFlags.Type | SymbolFlags.Namespace | SymbolFlags.Alias, null, true, false);
            if (symbol is not null && !Projects.NativeStatics.CanExport(symbol, node) &&
                (symbol == undefinedSymbol || symbol == globalThisSymbol || symbol.Declarations is { Count: > 0 } declarations && IsGlobalSourceFile(GetDeclarationContainer(declarations[0]))))
                Error(exportedName, Diagnostic.Cannot_export_0_Only_local_declarations_can_be_exported_from_a_module, exportedName.Text);
        }
    }

    // ast.GetDeclarationContainer
    private static Node GetDeclarationContainer(Node node)
    {
        var current = FindAncestor(GetRootDeclaration(node), static n => n.Kind switch
        {
            Kind.VariableDeclaration or Kind.VariableDeclarationList or Kind.ImportSpecifier or Kind.NamedImports or Kind.NamespaceImport or Kind.ImportClause => false,
            _ => true,
        })!;
        return current.Parent!;
    }

    private void CheckExportAssignment(Node node)
    {
        // Always check the exported expression so its identifiers are resolved even when the
        // export assignment is misplaced (grammar error), keeping diagnostics stable
        // regardless of traversal order.
        CheckExpressionCached(node.Expression()!);
        var illegalContextMessage = node.IsExportEquals
            ? Diagnostic.An_export_assignment_must_be_at_the_top_level_of_a_file_or_module_declaration
            : Diagnostic.A_default_export_must_be_at_the_top_level_of_a_file_or_module_declaration;
        if (CheckGrammarModuleElementContext(node, illegalContextMessage))
            return;
        // The remaining checks resolve the exported entity as an alias (checkAliasSymbol, module
        // resolution), deferred.
        if (!CheckGrammarModifiers(node) && node.Modifiers() is not null)
            GrammarErrorOnFirstToken(node, Diagnostic.An_export_assignment_cannot_have_modifiers);
        // checkExportAssignment. Ordinary namespaces have no ambient
        // external module export to validate here.
        if ((node.Flags & NodeFlags.Ambient) != 0 &&
            (IsSourceFile(node.Parent) || node.Parent?.Parent is { } container && IsAmbientModule(container)) &&
            node.Expression() is { } expression && !IsEntityNameExpression(expression))
            GrammarErrorOnNode(expression, Diagnostic.AmbientExportAssignmentExpression);
        if (node.IsExportEquals)
            CheckExportAssignmentFormat(node);
    }

    private void CheckExternalModuleExports(Node node)
    {
        if (GetSymbolOfDeclaration(node) is not { } module)
            return;
        var links = ModuleSymbolLinksOf(module);
        if (links.ExportsChecked)
            return;
        if (module.Exports?.Get(InternalSymbolName.ExportEquals) is { } assignment)
            CheckExportAssignmentConflicts(module, assignment);
        CheckDuplicateExports(module);
        links.ExportsChecked = true;
    }

    private void CheckExportAssignmentConflicts(Symbol module, Symbol assignment)
    {
        var shadowed = (assignment.Flags & (SymbolFlags.NamespaceModule | SymbolFlags.Alias)) == (SymbolFlags.NamespaceModule | SymbolFlags.Alias)
            && ResolveAlias(assignment) is { } target && (target.Flags & SymbolFlags.Namespace) != 0
            && HasExports(target, SymbolFlags.Type | SymbolFlags.Namespace);
        if ((shadowed || HasExports(module, SymbolFlags.Value)) &&
            (GetDeclarationOfAliasSymbol(assignment) ?? assignment.ValueDeclaration) is { } declaration)
            Error(declaration, Diagnostic.An_export_assignment_cannot_be_used_in_a_module_with_other_exported_elements);

        bool HasExports(Symbol owner, SymbolFlags meaning) => owner.Exports?.All().Any(pair =>
            pair.Key != InternalSymbolName.ExportEquals && (GetSymbolFlags(pair.Value) & meaning) != 0) == true;
    }

    // ---- collisions and names ---------------------------------------------------------------------

    private void CheckCollisionsForDeclarationName(Node node, Node? name)
    {
        if (name is null)
            return;
        CheckModuleNameCollision(node, name);
        if (name is { Kind: Kind.Identifier, Text: "Reflect" } && compilerOptions.GetEmitScriptTarget() <= ScriptTarget.ES2021)
            RecordPotentialReflectCollision(node);
        if (IsClassLike(node))
        {
            CheckTypeNameIsReserved(name, Diagnostic.Class_name_cannot_be_0);
            if ((node.Flags & NodeFlags.Ambient) == 0)
                CheckClassNameCollisionWithObject(name);
        }
        else if (IsEnumDeclaration(node))
            CheckTypeNameIsReserved(name, Diagnostic.Enum_name_cannot_be_0);
    }

    private bool ClassDeclarationExtendsNull(Node classDecl)
    {
        var classSymbol = GetSymbolOfDeclaration(classDecl)!;
        var classInstanceType = GetDeclaredTypeOfSymbol(classSymbol);
        var baseConstructorType = GetBaseConstructorTypeOfClass(classInstanceType);
        return baseConstructorType == nullWideningType;
    }

    private static bool IsPrivateWithinAmbient(Node node) =>
        (HasSyntacticModifier(node, ModifierFlags.Private) || IsPrivateIdentifierClassElementDeclaration(node)) && (node.Flags & NodeFlags.Ambient) != 0;

    // A module block owns control flow. Its enclosing declaration owns the export context.
    private static Node? GetEnclosingContainer(Node node) =>
        FindAncestor(node.Parent, static n => (Binding.Binder.GetContainerFlags(n) & Binding.ContainerFlags.IsContainer) != 0);

    internal static List<Node> GetDeclarationsOfKind(Symbol symbol, Kind kind) => [.. (symbol.Declarations ?? []).Where(d => d.Kind == kind)];

    // scanner.DeclarationNameToString
    internal static string DeclarationNameToString(Node? name)
    {
        if (name is null || name.Pos == name.End)
            return "(Missing)";
        return GetTextOfNode(name);
    }

    // scanner.GetTextOfNode
    internal static string GetTextOfNode(Node node)
    {
        var text = GetSourceFileOfNode(node).SourceText;
        var start = ErrorRanges.SkipTrivia(text, node.Pos);
        return start < node.End ? text[start..node.End] : "";
    }

    // entityNameToString
    internal static string EntityNameToString(Node name)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return name.Kind switch
        {
            Kind.ThisKeyword => "this",
            Kind.Identifier or Kind.PrivateIdentifier => GetTextOfNode(name),
            Kind.QualifiedName => EntityNameToString(name.LeftSlot!) + "." + EntityNameToString(name.RightSlot!),
            Kind.PropertyAccessExpression => EntityNameToString(name.Expression()!) + "." + EntityNameToString(name.Name()!),
            _ => GetTextOfNode(name),
        };
    }

    // scanner.TokenToString
    internal static string TokenToString(Kind token) => token switch
    {
        Kind.OpenBraceToken => "{",
        Kind.CloseBraceToken => "}",
        Kind.OpenParenToken => "(",
        Kind.CloseParenToken => ")",
        Kind.OpenBracketToken => "[",
        Kind.CloseBracketToken => "]",
        Kind.DotToken => ".",
        Kind.DotDotDotToken => "...",
        Kind.SemicolonToken => ";",
        Kind.CommaToken => ",",
        Kind.QuestionDotToken => "?.",
        Kind.LessThanToken => "<",
        Kind.GreaterThanToken => ">",
        Kind.LessThanEqualsToken => "<=",
        Kind.GreaterThanEqualsToken => ">=",
        Kind.EqualsEqualsToken => "==",
        Kind.ExclamationEqualsToken => "!=",
        Kind.EqualsEqualsEqualsToken => "===",
        Kind.ExclamationEqualsEqualsToken => "!==",
        Kind.EqualsGreaterThanToken => "=>",
        Kind.PlusToken => "+",
        Kind.MinusToken => "-",
        Kind.AsteriskToken => "*",
        Kind.AsteriskAsteriskToken => "**",
        Kind.SlashToken => "/",
        Kind.PercentToken => "%",
        Kind.PlusPlusToken => "++",
        Kind.MinusMinusToken => "--",
        Kind.LessThanLessThanToken => "<<",
        Kind.GreaterThanGreaterThanToken => ">>",
        Kind.GreaterThanGreaterThanGreaterThanToken => ">>>",
        Kind.AmpersandToken => "&",
        Kind.BarToken => "|",
        Kind.CaretToken => "^",
        Kind.ExclamationToken => "!",
        Kind.TildeToken => "~",
        Kind.AmpersandAmpersandToken => "&&",
        Kind.AmpersandAmpersandEqualsToken => "&&=",
        Kind.BarBarToken => "||",
        Kind.BarBarEqualsToken => "||=",
        Kind.QuestionQuestionToken => "??",
        Kind.QuestionQuestionEqualsToken => "??=",
        Kind.QuestionToken => "?",
        Kind.ColonToken => ":",
        Kind.AtToken => "@",
        Kind.EqualsToken => "=",
        Kind.PlusEqualsToken => "+=",
        Kind.MinusEqualsToken => "-=",
        Kind.AsteriskEqualsToken => "*=",
        Kind.AsteriskAsteriskEqualsToken => "**=",
        Kind.SlashEqualsToken => "/=",
        Kind.PercentEqualsToken => "%=",
        Kind.LessThanLessThanEqualsToken => "<<=",
        Kind.GreaterThanGreaterThanEqualsToken => ">>=",
        Kind.GreaterThanGreaterThanGreaterThanEqualsToken => ">>>=",
        Kind.AmpersandEqualsToken => "&=",
        Kind.BarEqualsToken => "|=",
        Kind.CaretEqualsToken => "^=",
        Kind.InKeyword => "in",
        Kind.InstanceOfKeyword => "instanceof",
        Kind.TypeOfKeyword => "typeof",
        Kind.VoidKeyword => "void",
        Kind.DeleteKeyword => "delete",
        _ => KeywordText(token),
    };

    // The keyword kinds' text: the enum member name without "Keyword", lower-cased first letter.
    private static string KeywordText(Kind token)
    {
        var name = token.ToString();
        if (!name.EndsWith("Keyword", StringComparison.Ordinal))
            return "";
        name = name[..^"Keyword".Length];
        return char.ToLowerInvariant(name[0]) + name[1..];
    }
}
