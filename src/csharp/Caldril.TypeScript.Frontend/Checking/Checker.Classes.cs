// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// checkClassDeclaration, checkClassExpressionDeferred, checkClassLikeDeclaration,
// checkClassForStaticPropertyNameConflicts, checkTypeParameterListsIdentical,
// getClassOrInterfaceDeclarationsOfSymbol, areTypeParametersIdentical, checkBaseTypeAccessibility, getFullyQualifiedName,
// issueMemberSpecificError,
// getTypeWithoutSignatures, checkKindsOfPropertyMemberOverrides,
// arePropertiesAbstractOrInterface, isPropertyAbstractOrInterface, checkMembersForOverrideModifier,
// checkMemberForOverrideModifier, checkMemberForOverrideModifierWorker,
// getSuggestedSymbolForNonexistentClassMember, checkIndexConstraints,
// checkIndexConstraintForProperty, checkIndexConstraintForIndexSignature,
// checkClassOrInterfaceForDuplicateIndexSignatures, checkTypeForDuplicateIndexSignatures,
// checkPropertyInitialization, isPropertyWithoutInitializer, isPropertyInitializedInConstructor,
// isPropertyInitializedInStaticBlocks,
// checkInterfaceDeclaration, checkInheritedPropertiesAreIdentical, isPropertyIdenticalTo,
// checkObjectTypeForDuplicateDeclarations, reportDuplicateMemberErrors, getApplicableIndexInfos;
// utilities.go: quotedAndCommaSeparated, getImplementsHeritageClauseElements.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Constructors and static blocks share the synthetic
// property reference for definite assignment. The JS-only checks are not translated.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal enum MemberOverrideStatus
{
    None,
    NeedsOverride,
    HasInvalidOverride,
}

internal sealed partial class Checker
{
    private void CheckClassDeclaration(Node node)
    {
        if (node.Name() is null && !HasSyntacticModifier(node, ModifierFlags.Default))
            GrammarErrorOnFirstToken(node, Diagnostic.A_class_declaration_without_the_default_modifier_must_have_a_name);
        if (!ContainerAllowsBlockScopedVariable(node.Parent!))
            GrammarErrorOnNode(node, Diagnostic.X_0_declarations_can_only_be_declared_inside_a_block, "class");
        CheckClassLikeDeclaration(node);
        CheckSourceElements(node.Members());
        RegisterForUnusedIdentifiersCheck(node);
    }

    private void CheckClassExpressionDeferred(Node node)
    {
        CheckSourceElements(node.Members());
        RegisterForUnusedIdentifiersCheck(node);
    }

    private void CheckClassLikeDeclaration(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        CheckGrammarClassLikeDeclaration(node);
        CheckDecorators(node);
        CheckCollisionsForDeclarationName(node, node.Name());
        CheckTypeParameters(node.TypeParameters());
        CheckExportsOnMergedDeclarations(node);
        var symbol = GetSymbolOfDeclaration(node)!;
        var classType = GetDeclaredTypeOfSymbol(symbol);
        var typeWithThis = GetTypeWithThisArgument(classType, null, false);
        var staticType = GetTypeOfSymbol(symbol);
        CheckTypeParameterListsIdentical(symbol);
        CheckFunctionOrConstructorSymbol(symbol);
        CheckObjectTypeForDuplicateDeclarations(node, true);
        // Only check for reserved static identifiers on non-ambient context.
        var nodeInAmbientContext = (node.Flags & NodeFlags.Ambient) != 0;
        if (!nodeInAmbientContext)
            CheckClassForStaticPropertyNameConflicts(node);
        var baseTypeNode = GetClassExtendsHeritageElement(node);
        if (baseTypeNode is not null)
        {
            CheckSourceElements(baseTypeNode.TypeArguments());
            var baseTypes = GetBaseTypes(classType);
            if (baseTypes.Count != 0)
            {
                var baseType = baseTypes[0];
                var baseConstructorType = GetBaseConstructorTypeOfClass(classType);
                var staticBaseType = GetApparentType(baseConstructorType);
                CheckBaseTypeAccessibility(staticBaseType, baseTypeNode);
                CheckSourceElement(baseTypeNode.Expression());
                if (baseTypeNode.TypeArguments().Count != 0)
                {
                    CheckSourceElements(baseTypeNode.TypeArguments());
                    foreach (var constructor in GetConstructorsForTypeArguments(staticBaseType, baseTypeNode.TypeArguments(), baseTypeNode))
                    {
                        if (!CheckTypeArgumentConstraints(baseTypeNode, constructor.TypeParameters ?? []))
                            break;
                    }
                }
                var baseWithThis = GetTypeWithThisArgument(baseType, classType.AsInterfaceType()!.ThisType, false);
                if (!CheckTypeAssignableTo(typeWithThis, baseWithThis, null, null))
                {
                    IssueMemberSpecificError(node, typeWithThis, baseWithThis, Diagnostic.Class_0_incorrectly_extends_base_class_1);
                }
                else
                {
                    // Report static side error only when instance type is assignable
                    CheckTypeAssignableTo(staticType, GetTypeWithoutSignatures(staticBaseType), node.Name() ?? node, Diagnostic.Class_static_side_0_incorrectly_extends_base_class_static_side_1);
                }
                if ((baseConstructorType.Flags & TypeFlags.TypeVariable) != 0)
                {
                    if (!IsMixinConstructorType(staticType))
                    {
                        Error(node.Name() ?? node, Diagnostic.A_mixin_class_must_have_a_constructor_with_a_single_rest_parameter_of_type_any);
                    }
                    else
                    {
                        var constructSignatures = GetSignaturesOfType(baseConstructorType, SignatureKind.Construct);
                        if (constructSignatures.Any(static signature => (signature.Flags & SignatureFlags.Abstract) != 0) && !HasSyntacticModifier(node, ModifierFlags.Abstract))
                            Error(node.Name() ?? node, Diagnostic.A_mixin_class_that_extends_from_a_type_variable_containing_an_abstract_construct_signature_must_also_be_declared_abstract);
                    }
                }
                if (!(staticBaseType.Symbol is not null && (staticBaseType.Symbol.Flags & SymbolFlags.Class) != 0) && (baseConstructorType.Flags & TypeFlags.TypeVariable) == 0)
                {
                    // When the static base type is a "class-like" constructor function (but not actually a class), we verify
                    // that all instantiated base constructor signatures return the same type.
                    var constructors = GetInstantiatedConstructorsForTypeArguments(staticBaseType, baseTypeNode.TypeArguments(), baseTypeNode);
                    if (!constructors.All(sig => IsTypeIdenticalTo(GetReturnTypeOfSignature(sig), baseType)))
                        Error(baseTypeNode.Expression(), Diagnostic.Base_constructors_must_all_have_the_same_return_type);
                }
                CheckKindsOfPropertyMemberOverrides(classType, baseType);
            }
        }
        CheckMembersForOverrideModifier(node, classType, typeWithThis, staticType);
        foreach (var typeRefNode in GetImplementsHeritageClauseElements(node))
        {
            if (typeRefNode.Kind == Kind.ExpressionWithTypeArguments)
            {
                var expr = typeRefNode.Expression()!;
                if (!IsEntityNameExpression(expr) || IsOptionalChain(expr))
                    Error(expr, Diagnostic.A_class_can_only_implement_an_identifier_Slashqualified_name_with_optional_type_arguments);
            }
            CheckTypeReferenceNode(typeRefNode);
            var t = GetReducedType(GetTypeFromTypeNode(typeRefNode));
            if (!IsErrorType(t))
            {
                if (IsValidBaseType(t))
                {
                    var genericDiag = t.Symbol is not null && (t.Symbol.Flags & SymbolFlags.Class) != 0
                        ? Diagnostic.Class_0_incorrectly_implements_class_1_Did_you_mean_to_extend_1_and_inherit_its_members_as_a_subclass
                        : Diagnostic.Class_0_incorrectly_implements_interface_1;
                    var baseWithThis = GetTypeWithThisArgument(t, classType.AsInterfaceType()!.ThisType, false);
                    if (!CheckTypeAssignableTo(typeWithThis, baseWithThis, null, null))
                        IssueMemberSpecificError(node, typeWithThis, baseWithThis, genericDiag);
                }
                else
                {
                    Error(typeRefNode, Diagnostic.A_class_can_only_implement_an_object_type_or_intersection_of_object_types_with_statically_known_members);
                }
            }
        }
        CheckIndexConstraints(classType, symbol, false);
        CheckIndexConstraints(staticType, symbol, true);
        CheckClassOrInterfaceForDuplicateIndexSignatures(node);
        CheckPropertyInitialization(node);
    }

    internal static IReadOnlyList<Node> GetImplementsHeritageClauseElements(Node node) =>
        node.HeritageClausesList?.Where(static c => c.OperatorKind == Kind.ImplementsKeyword).SelectMany(static c => c.TypesList ?? []).ToList() ?? [];

    private void CheckClassForStaticPropertyNameConflicts(Node node)
    {
        if (EmitStandardClassFields)
            return;
        foreach (var member in node.Members())
        {
            var memberNameNode = member.Name();
            var isStaticMember = IsStatic(member);
            if (isStaticMember && memberNameNode is not null)
            {
                var memberName = memberNameNode.Kind is Kind.Identifier or Kind.StringLiteral or Kind.NumericLiteral or Kind.NoSubstitutionTemplateLiteral or Kind.PrivateIdentifier
                    ? memberNameNode.Text
                    : null;
                switch (memberName)
                {
                    case "name" or "length" or "caller" or "arguments":
                        Error(memberNameNode, Diagnostic.Static_property_0_conflicts_with_built_in_property_Function_0_of_constructor_function_1,
                            memberName, SymbolToString(GetSymbolOfDeclaration(node)!));
                        break;
                }
            }
        }
    }

    // Check that type parameter lists are identical across multiple declarations
    private void CheckTypeParameterListsIdentical(Symbol symbol)
    {
        if ((symbol.Declarations?.Count ?? 0) == 1)
            return;
        var links = DeclaredTypeLinksOf(symbol);
        if (!links.TypeParametersChecked)
        {
            links.TypeParametersChecked = true;
            var declarations = GetClassOrInterfaceDeclarationsOfSymbol(symbol);
            if (declarations.Count <= 1)
                return;
            var t = GetDeclaredTypeOfSymbol(symbol);
            if (!AreTypeParametersIdentical(declarations, t.AsInterfaceType()!.LocalTypeParameters(), static n => n.TypeParameters()))
            {
                // Report an error on every conflicting declaration.
                var name = SymbolToString(symbol);
                foreach (var declaration in declarations)
                    Error(declaration.Name(), Diagnostic.All_declarations_of_0_must_have_identical_type_parameters, name);
            }
        }
    }

    private static List<Node> GetClassOrInterfaceDeclarationsOfSymbol(Symbol symbol) =>
        [.. (symbol.Declarations ?? []).Where(static d => IsClassDeclaration(d) || IsInterfaceDeclaration(d))];

    private bool AreTypeParametersIdentical(IReadOnlyList<Node> declarations, IReadOnlyList<Type> targetParameters, Func<Node, IReadOnlyList<Node>> getTypeParameterDeclarations)
    {
        var arity = GetTypeArgumentArity(targetParameters);
        foreach (var declaration in declarations)
        {
            // If this declaration has too few or too many type parameters, we report an error
            var sourceParameters = getTypeParameterDeclarations(declaration);
            if (!arity.Accepts(sourceParameters.Count))
                return false;
            for (var i = 0; i < sourceParameters.Count; i++)
            {
                var source = sourceParameters[i];
                var target = targetParameters[i];
                // If the type parameter node does not have the same name as the resolved type
                // parameter at this position, we report an error.
                if (source.Name()!.Text != target.Symbol!.Name)
                    return false;
                // If the type parameter node does not have an identical constraintNode as the resolved
                // type parameter at this position, we report an error.
                var constraintNode = source.ConstraintSlot;
                var targetConstraint = GetConstraintOfTypeParameter(target);
                // relax check if later interface augmentation has no constraint, it's more broad and is OK to merge with
                // a more constrained interface (this could be generalized to a full hierarchy check, but that's maybe overkill)
                if (constraintNode is not null && targetConstraint is not null && !IsTypeIdenticalTo(GetTypeFromTypeNode(constraintNode), targetConstraint))
                    return false;
                // If the type parameter node has a default and it is not identical to the default
                // for the type parameter at this position, we report an error.
                var defaultNode = source.DefaultTypeSlot;
                var targetDefault = GetDefaultFromTypeParameter(target);
                if (defaultNode is not null && targetDefault is not null && !IsTypeIdenticalTo(GetTypeFromTypeNode(defaultNode), targetDefault))
                    return false;
            }
        }
        return true;
    }

    private void CheckBaseTypeAccessibility(Type t, Node node)
    {
        var signatures = GetSignaturesOfType(t, SignatureKind.Construct);
        if (GetConstructorAccessibilityError(node, signatures, ModifierFlags.Private) is { } error)
            Error(node, Diagnostic.Cannot_extend_a_class_0_Class_constructor_is_marked_as_private,
                GetFullyQualifiedName(error.DeclaringClass.Symbol!));
    }

    private string GetFullyQualifiedName(Symbol symbol)
    {
        var parts = new Stack<string>();
        for (Symbol? current = symbol; current is not null; current = current.Parent)
            parts.Push(SymbolToString(current));
        return string.Join(".", parts);
    }

    private void IssueMemberSpecificError(Node node, Type typeWithThis, Type baseWithThis, Diagnostic broadDiag)
    {
        // iterate over all implemented properties and issue errors on each one which isn't compatible, rather than the class as a whole, if possible
        var issuedMemberError = false;
        foreach (var member in node.Members())
        {
            if (IsStatic(member))
                continue;
            if (GetSymbolOfDeclaration(member) is { } declaredProp && declaredProp.Name != InternalSymbolName.Computed)
            {
                var prop = GetPropertyOfType(typeWithThis, declaredProp.Name);
                var baseProp = GetPropertyOfType(baseWithThis, declaredProp.Name);
                if (prop is not null && baseProp is not null)
                {
                    var diags = new List<CheckerDiagnostic>();
                    if (!CheckTypeAssignableToEx(GetTypeOfSymbol(prop), GetTypeOfSymbol(baseProp), member.Name() ?? member, null, diags))
                    {
                        AddDiagnostic(CheckerDiagnostic.CreateChain(diags[0], Diagnostic.Property_0_in_type_1_is_not_assignable_to_the_same_property_in_base_type_2,
                            SymbolToString(declaredProp), TypeToString(typeWithThis), TypeToString(baseWithThis)));
                        issuedMemberError = true;
                    }
                }
            }
        }
        if (!issuedMemberError)
        {
            // check again with diagnostics to generate a less-specific error
            CheckTypeAssignableTo(typeWithThis, baseWithThis, node.Name() ?? node, broadDiag);
        }
    }

    private Type GetTypeWithoutSignatures(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & TypeFlags.Object) != 0)
        {
            var resolved = ResolveStructuredTypeMembers(t);
            if (resolved.Signatures is { Count: > 0 })
            {
                var result = NewObjectType(ObjectFlags.Anonymous, t.Symbol);
                var resultObject = (ObjectType)result;
                resultObject.ObjectFlags |= ObjectFlags.MembersResolved;
                resultObject.Members = resolved.Members;
                resultObject.Properties = resolved.Properties;
                return result;
            }
        }
        else if ((t.Flags & TypeFlags.Intersection) != 0)
        {
            return GetIntersectionType([.. t.Types().Select(GetTypeWithoutSignatures)]);
        }
        return t;
    }

    private sealed record MemberInfo(List<string> MissedProperties, string BaseTypeName, string TypeName);

    private void CheckKindsOfPropertyMemberOverrides(Type t, Type baseType)
    {
        // TypeScript 1.0 spec (April 2014): 8.2.3
        // A derived class inherits all members from its base class it doesn't override.
        // Inheritance means that a derived class implicitly contains all non - overridden members of the base class.
        // Both public and private property members are inherited, but only public property members can be overridden.
        // A property member in a derived class is said to override a property member in a base class
        // when the derived class property member has the same name and kind(instance or static)
        // as the base class property member.
        // The type of an overriding property member must be assignable(section 3.8.4)
        // to the type of the overridden property member, or otherwise a compile - time error occurs.
        // Base class instance member functions can be overridden by derived class instance member functions,
        // but not by other kinds of members.
        // Base class instance member variables and accessors can be overridden by
        // derived class instance member variables and accessors, but not by other kinds of members.
        // NOTE: assignability is checked in checkClassDeclaration
        var notImplementedInfo = new List<(Node? Node, MemberInfo Info)>();
        foreach (var baseProperty in GetPropertiesOfType(baseType))
        {
            var bas = GetTargetSymbol(baseProperty)!;
            if ((bas.Flags & SymbolFlags.Prototype) != 0)
                continue;
            var baseSymbol = GetPropertyOfObjectType(t, bas.Name);
            if (baseSymbol is null)
                continue;
            var derived = GetTargetSymbol(baseSymbol)!;
            var baseDeclarationFlags = GetDeclarationModifierFlagsFromSymbol(bas);
            // In order to resolve whether the inherited method was overridden in the base class or not,
            // we compare the Symbols obtained. Since getTargetSymbol returns the symbol on the *uninstantiated*
            // type declaration, derived and base resolve to the same symbol even in the case of generic classes.
            if (derived == bas)
            {
                // derived class inherits base without override/redeclaration.
                if ((baseDeclarationFlags & ModifierFlags.Abstract) != 0)
                {
                    // It is an error to inherit an abstract member without implementing it or being declared abstract.
                    // If there is no declaration for the derived class (as in the case of class expressions),
                    // then the class cannot be declared abstract.
                    var derivedClassDecl = GetClassLikeDeclarationOfSymbol(t.Symbol!);
                    if (derivedClassDecl is null || !HasSyntacticModifier(derivedClassDecl, ModifierFlags.Abstract))
                    {
                        // Searches other base types for a declaration that would satisfy the inherited abstract member.
                        // (The class may have more than one base type via declaration merging with an interface with the
                        // same name.)
                        var satisfied = false;
                        foreach (var otherBaseType in GetBaseTypes(t))
                        {
                            if (otherBaseType == baseType)
                                continue;
                            if (GetPropertyOfObjectType(otherBaseType, bas.Name) is { } otherSymbol && bas != GetTargetSymbol(otherSymbol))
                            {
                                // Derived property exists elsewhere.
                                satisfied = true;
                                break;
                            }
                        }
                        if (satisfied)
                            continue;
                        var baseTypeName = TypeToString(baseType);
                        var typeName = TypeToString(t);
                        var index = notImplementedInfo.FindIndex(e => e.Node == derivedClassDecl);
                        var missed = index >= 0 ? notImplementedInfo[index].Info.MissedProperties : [];
                        missed.Add(SymbolToString(baseProperty));
                        var info = new MemberInfo(missed, baseTypeName, typeName);
                        if (index >= 0)
                            notImplementedInfo[index] = (derivedClassDecl, info);
                        else
                            notImplementedInfo.Add((derivedClassDecl, info));
                    }
                }
            }
            else
            {
                // derived overrides base.
                var derivedDeclarationFlags = GetDeclarationModifierFlagsFromSymbol(derived);
                if ((baseDeclarationFlags & ModifierFlags.Private) != 0 || (derivedDeclarationFlags & ModifierFlags.Private) != 0)
                {
                    // either base or derived property is private - not override, skip it
                    continue;
                }
                Diagnostic errorMessage;
                var basePropertyFlags = bas.Flags & SymbolFlags.PropertyOrAccessor;
                var derivedPropertyFlags = derived.Flags & SymbolFlags.PropertyOrAccessor;
                if (basePropertyFlags != 0 && derivedPropertyFlags != 0)
                {
                    // property/accessor is overridden with property/accessor
                    if ((GetCheckFlags(bas) & CheckFlags.Mapped) != 0 ||
                        derived.ValueDeclaration is not null && IsBinaryExpression(derived.ValueDeclaration) ||
                        ArePropertiesAbstractOrInterface(bas, baseDeclarationFlags))
                    {
                        // when the base property is abstract or from an interface, base/derived flags don't need to match
                        // for intersection properties, this must be true of *any* of the declarations, for others it must be true of *all*
                        // same when the derived property is from an assignment
                        continue;
                    }
                    var overriddenInstanceProperty = basePropertyFlags != SymbolFlags.Property && derivedPropertyFlags == SymbolFlags.Property;
                    var overriddenInstanceAccessor = basePropertyFlags == SymbolFlags.Property && derivedPropertyFlags != SymbolFlags.Property;
                    if (overriddenInstanceProperty || overriddenInstanceAccessor)
                    {
                        var message = overriddenInstanceProperty
                            ? Diagnostic.X_0_is_defined_as_an_accessor_in_class_1_but_is_overridden_here_in_2_as_an_instance_property
                            : Diagnostic.X_0_is_defined_as_a_property_in_class_1_but_is_overridden_here_in_2_as_an_accessor;
                        Error(GetNameOfDeclaration(derived.ValueDeclaration) ?? derived.ValueDeclaration, message, SymbolToString(bas), TypeToString(baseType), TypeToString(t));
                    }
                    else if (EmitStandardClassFields)
                    {
                        var uninitialized = (derived.Declarations ?? []).FirstOrDefault(static d => d.Kind == Kind.PropertyDeclaration && d.Initializer() is null);
                        if (uninitialized is not null && (derived.Flags & SymbolFlags.Transient) == 0 && (baseDeclarationFlags & ModifierFlags.Abstract) == 0 &&
                            (derivedDeclarationFlags & ModifierFlags.Abstract) == 0 && !(derived.Declarations ?? []).Any(static d => (d.Flags & NodeFlags.Ambient) != 0))
                        {
                            var classDeclaration = GetClassLikeDeclarationOfSymbol(t.Symbol!);
                            var constructor = classDeclaration is null ? null : FindConstructorDeclaration(classDeclaration);
                            var propName = uninitialized.Name()!;
                            if (uninitialized.PostfixToken() is { Kind: Kind.ExclamationToken } || constructor is null || !IsIdentifier(propName) || !strictNullChecks ||
                                !IsPropertyInitializedAtExit(propName, t, constructor))
                            {
                                Error(GetNameOfDeclaration(derived.ValueDeclaration) ?? derived.ValueDeclaration,
                                    Diagnostic.Property_0_will_overwrite_the_base_property_in_1_If_this_is_intentional_add_an_initializer_Otherwise_add_a_declare_modifier_or_remove_the_redundant_declaration,
                                    SymbolToString(bas), TypeToString(baseType));
                            }
                        }
                    }
                    // correct case
                    continue;
                }
                if (IsPrototypeProperty(bas))
                {
                    if (IsPrototypeProperty(derived) || (derived.Flags & SymbolFlags.Property) != 0)
                    {
                        // method is overridden with method or property -- correct case
                        continue;
                    }
                    errorMessage = Diagnostic.Class_0_defines_instance_member_function_1_but_extended_class_2_defines_it_as_instance_member_accessor;
                }
                else if ((bas.Flags & SymbolFlags.Accessor) != 0)
                {
                    errorMessage = Diagnostic.Class_0_defines_instance_member_accessor_1_but_extended_class_2_defines_it_as_instance_member_function;
                }
                else
                {
                    errorMessage = Diagnostic.Class_0_defines_instance_member_property_1_but_extended_class_2_defines_it_as_instance_member_function;
                }
                Error(GetNameOfDeclaration(derived.ValueDeclaration) ?? derived.ValueDeclaration, errorMessage, TypeToString(baseType), SymbolToString(bas), TypeToString(t));
            }
        }
        foreach (var (errorNode, memberInfo) in notImplementedInfo)
        {
            if (memberInfo.MissedProperties.Count == 1)
            {
                var missedProperty = memberInfo.MissedProperties[0];
                if (errorNode is not null && IsClassExpression(errorNode))
                    Error(errorNode, Diagnostic.Non_abstract_class_expression_does_not_implement_inherited_abstract_member_0_from_class_1, missedProperty, memberInfo.BaseTypeName);
                else
                    Error(errorNode, Diagnostic.Non_abstract_class_0_does_not_implement_inherited_abstract_member_1_from_class_2, memberInfo.TypeName, missedProperty, memberInfo.BaseTypeName);
            }
            else if (memberInfo.MissedProperties.Count > 5)
            {
                var missedProperties = QuotedAndCommaSeparated(memberInfo.MissedProperties.Take(4));
                var remainingMissedProperties = memberInfo.MissedProperties.Count - 4;
                if (errorNode is not null && IsClassExpression(errorNode))
                    Error(errorNode, Diagnostic.Non_abstract_class_expression_is_missing_implementations_for_the_following_members_of_0_Colon_1_and_2_more, memberInfo.BaseTypeName, missedProperties, remainingMissedProperties);
                else
                    Error(errorNode, Diagnostic.Non_abstract_class_0_is_missing_implementations_for_the_following_members_of_1_Colon_2_and_3_more, memberInfo.TypeName, memberInfo.BaseTypeName, missedProperties, remainingMissedProperties);
            }
            else
            {
                var missedProperties = QuotedAndCommaSeparated(memberInfo.MissedProperties);
                if (errorNode is not null && IsClassExpression(errorNode))
                    Error(errorNode, Diagnostic.Non_abstract_class_expression_is_missing_implementations_for_the_following_members_of_0_Colon_1, memberInfo.BaseTypeName, missedProperties);
                else
                    Error(errorNode, Diagnostic.Non_abstract_class_0_is_missing_implementations_for_the_following_members_of_1_Colon_2, memberInfo.TypeName, memberInfo.BaseTypeName, missedProperties);
            }
        }
    }

    private static string QuotedAndCommaSeparated(IEnumerable<string> strings) => string.Join(", ", strings.Select(static s => "'" + s + "'"));

    private bool ArePropertiesAbstractOrInterface(Symbol bas, ModifierFlags baseDeclarationFlags)
    {
        if ((GetCheckFlags(bas) & CheckFlags.Synthetic) != 0)
            return (bas.Declarations ?? []).Any(d => IsPropertyAbstractOrInterface(d, baseDeclarationFlags));
        return (bas.Declarations ?? []).All(d => IsPropertyAbstractOrInterface(d, baseDeclarationFlags));
    }

    private static bool IsPropertyAbstractOrInterface(Node declaration, ModifierFlags baseDeclarationFlags) =>
        IsInterfaceDeclaration(declaration.Parent) ||
        (baseDeclarationFlags & ModifierFlags.Abstract) != 0 && (declaration.Kind != Kind.PropertyDeclaration || declaration.Initializer() is null);

    private void CheckMembersForOverrideModifier(Node node, Type t, Type typeWithThis, Type staticType)
    {
        Type? baseWithThis = null;
        var baseTypeNode = GetClassExtendsHeritageElement(node);
        if (baseTypeNode is not null)
        {
            var baseTypes = GetBaseTypes(t);
            if (baseTypes.Count > 0)
                baseWithThis = GetTypeWithThisArgument(baseTypes[0], t.AsInterfaceType()!.ThisType, false);
        }
        var baseStaticType = GetBaseConstructorTypeOfClass(t);
        foreach (var member in node.Members())
        {
            if (!HasSyntacticModifier(member, ModifierFlags.Ambient))
            {
                if (member.Kind == Kind.Constructor)
                {
                    foreach (var param in member.Parameters())
                    {
                        if (IsParameterPropertyDeclaration(param, member))
                            CheckMemberForOverrideModifier(node, staticType, baseStaticType, baseWithThis, t, typeWithThis, param);
                    }
                }
                else
                {
                    CheckMemberForOverrideModifier(node, staticType, baseStaticType, baseWithThis, t, typeWithThis, member);
                }
            }
        }
    }

    private void CheckMemberForOverrideModifier(Node node, Type staticType, Type baseStaticType, Type? baseWithThis, Type t, Type typeWithThis, Node member)
    {
        var symbol = GetSymbolOfDeclaration(member);
        if (symbol is null)
            return;
        CheckMemberForOverrideModifierWorker(node, staticType, baseStaticType, baseWithThis, t, typeWithThis,
            HasSyntacticModifier(member, ModifierFlags.Override), HasSyntacticModifier(member, ModifierFlags.Abstract), IsStatic(member),
            IsParameterDeclaration(member), symbol, member);
    }

    private MemberOverrideStatus CheckMemberForOverrideModifierWorker(Node node, Type staticType, Type baseStaticType, Type? baseWithThis, Type t, Type typeWithThis,
        bool memberHasOverrideModifier, bool memberHasAbstractModifier, bool memberIsStatic, bool memberIsParameterProperty, Symbol member, Node? errorNode)
    {
        if (memberHasOverrideModifier && member.ValueDeclaration is { } valueDeclaration && IsClassElement(valueDeclaration) &&
            valueDeclaration.Name() is { } valueName && IsNonBindableDynamicName(valueName))
        {
            if (errorNode is not null)
                Error(errorNode, Diagnostic.This_member_cannot_have_an_override_modifier_because_its_name_is_dynamic);
            return MemberOverrideStatus.HasInvalidOverride;
        }
        if (baseWithThis is not null && (memberHasOverrideModifier || compilerOptions.NoImplicitOverride == true))
        {
            var thisType = memberIsStatic ? staticType : typeWithThis;
            var baseType = memberIsStatic ? baseStaticType : baseWithThis;
            var prop = GetPropertyOfType(thisType, member.Name);
            var baseProp = GetPropertyOfType(baseType, member.Name);
            if (prop is not null && baseProp is null && memberHasOverrideModifier)
            {
                if (errorNode is not null)
                {
                    var suggestion = GetSuggestedSymbolForNonexistentClassMember(SymbolName(member), baseType);
                    if (suggestion is not null)
                        Error(errorNode, Diagnostic.This_member_cannot_have_an_override_modifier_because_it_is_not_declared_in_the_base_class_0_Did_you_mean_1, TypeToString(baseWithThis), SymbolToString(suggestion));
                    else
                        Error(errorNode, Diagnostic.This_member_cannot_have_an_override_modifier_because_it_is_not_declared_in_the_base_class_0, TypeToString(baseWithThis));
                }
                return MemberOverrideStatus.HasInvalidOverride;
            }
            if (prop is not null && baseProp is { Declarations.Count: > 0 } && compilerOptions.NoImplicitOverride == true && (node.Flags & NodeFlags.Ambient) == 0)
            {
                var baseHasAbstract = baseProp.Declarations!.Any(static d => HasSyntacticModifier(d, ModifierFlags.Abstract));
                if (memberHasOverrideModifier)
                    return MemberOverrideStatus.None;
                if (!baseHasAbstract)
                {
                    if (errorNode is not null)
                    {
                        var message = memberIsParameterProperty
                            ? Diagnostic.This_parameter_property_must_have_an_override_modifier_because_it_overrides_a_member_in_base_class_0
                            : Diagnostic.This_member_must_have_an_override_modifier_because_it_overrides_a_member_in_the_base_class_0;
                        Error(errorNode, message, TypeToString(baseWithThis));
                    }
                    return MemberOverrideStatus.NeedsOverride;
                }
                if (memberHasAbstractModifier)
                {
                    if (errorNode is not null)
                        Error(errorNode, Diagnostic.This_member_must_have_an_override_modifier_because_it_overrides_an_abstract_method_that_is_declared_in_the_base_class_0, TypeToString(baseWithThis));
                    return MemberOverrideStatus.NeedsOverride;
                }
            }
        }
        else if (memberHasOverrideModifier)
        {
            if (errorNode is not null)
                Error(errorNode, Diagnostic.This_member_cannot_have_an_override_modifier_because_its_containing_class_0_does_not_extend_another_class, TypeToString(t));
            return MemberOverrideStatus.HasInvalidOverride;
        }
        return MemberOverrideStatus.None;
    }

    // isNonBindableDynamicName
    private bool IsNonBindableDynamicName(Node node) => IsDynamicName(node) && !IsLateBindableName(node);

    private Symbol? GetSuggestedSymbolForNonexistentClassMember(string name, Type baseType) =>
        GetSpellingSuggestionForName(name, GetPropertiesOfType(baseType), SymbolFlags.ClassMember);

    // ---- index constraints ------------------------------------------------------------------------

    private void CheckIndexConstraints(Type t, Symbol symbol, bool isStaticIndex)
    {
        var indexInfos = GetIndexInfosOfType(t);
        if (indexInfos.Count == 0)
            return;
        foreach (var prop in GetPropertiesOfObjectType(t))
        {
            if (!(isStaticIndex && (prop.Flags & SymbolFlags.Prototype) != 0))
                CheckProperty(prop, GetLiteralTypeFromProperty(prop, TypeFlags.StringOrNumberLiteralOrUnique, true));
        }
        var typeDeclaration = symbol.ValueDeclaration;
        if (typeDeclaration is not null && IsClassLike(typeDeclaration))
        {
            foreach (var member in typeDeclaration.Members())
            {
                // Only process instance properties against instance index signatures and static properties against static index signatures
                if (IsStatic(member) == isStaticIndex && !HasBindableName(member) && GetSymbolOfDeclaration(member) is { } memberSymbol)
                    CheckProperty(memberSymbol, GetTypeOfExpression(member.Name()!.Expression()!));
            }
        }
        if (indexInfos.Count > 1)
        {
            foreach (var info in indexInfos)
                CheckIndexConstraint(t, new(info));
        }

        void CheckProperty(Symbol property, Type keyType) =>
            CheckIndexConstraint(t, new(property, keyType, GetNonMissingTypeOfSymbol(property)));
    }

    private List<IndexInfo> GetApplicableIndexInfos(Type t, Type keyType) =>
        [.. GetIndexInfosOfType(t).Where(info => IsApplicableIndexType(keyType, info.KeyType))];

    // A property contributes its resolved name and non-missing type. A signature
    // must retain its identity so it never checks against itself.
    private readonly struct IndexConstraint
    {
        public Symbol? Property { get; }
        public IndexInfo? Signature { get; }
        public Type KeyType { get; }
        public Type ValueType { get; }

        public IndexConstraint(Symbol property, Type keyType, Type valueType) =>
            (Property, KeyType, ValueType) = (property, keyType, valueType);

        public IndexConstraint(IndexInfo signature) =>
            (Signature, KeyType, ValueType) = (signature, signature.KeyType, signature.ValueType);
    }

    private Node? LocalIndexDeclaration(Type t, IndexInfo info) =>
        info.Declaration is { } declaration && GetParentOfSymbol(GetSymbolOfDeclaration(declaration)!) == t.Symbol
            ? declaration : null;

    private void CheckIndexConstraint(Type t, IndexConstraint subject)
    {
        var prop = subject.Property;
        var declaration = prop?.ValueDeclaration;
        var name = GetNameOfDeclaration(declaration);
        if (name is not null && IsPrivateIdentifier(name))
            return;
        var indexInfos = GetApplicableIndexInfos(t, subject.KeyType);
        if (indexInfos.Count == 0)
            return;
        var interfaceDeclaration = (t.ObjectFlags & ObjectFlags.Interface) != 0
            ? GetDeclarationOfKind(t.Symbol!, Kind.InterfaceDeclaration) : null;
        var localDeclaration = prop is not null
            ? (GetParentOfSymbol(prop) == t.Symbol ? declaration : null)
            : LocalIndexDeclaration(t, subject.Signature!);
        foreach (var info in indexInfos)
        {
            if (info == subject.Signature)
                continue;

            // Prefer the local subject, then the local index. An interface that
            // first brings two inherited members together owns their conflict.
            var errorNode = localDeclaration ?? LocalIndexDeclaration(t, info);
            if (errorNode is null && interfaceDeclaration is not null && !BaseContainsIndexConstraint(t, subject, info))
                errorNode = interfaceDeclaration;
            if (errorNode is null || IsTypeAssignableTo(subject.ValueType, info.ValueType))
                continue;

            if (prop is null)
            {
                Error(errorNode, Diagnostic.X_0_index_type_1_is_not_assignable_to_2_index_type_3,
                    TypeToString(subject.KeyType), TypeToString(subject.ValueType), TypeToString(info.KeyType), TypeToString(info.ValueType));
                continue;
            }
            var diagnostic = NewDiagnosticForNode(errorNode, Diagnostic.Property_0_of_type_1_is_not_assignable_to_2_index_type_3,
                SymbolToString(prop), TypeToString(subject.ValueType), TypeToString(info.KeyType), TypeToString(info.ValueType));
            if (declaration is not null && errorNode != declaration &&
                (IsBinaryExpression(declaration) || name is not null && IsComputedPropertyName(name)))
                diagnostic.AddRelatedInfo(NewDiagnosticForNode(declaration, Diagnostic.X_0_is_declared_here, SymbolToString(prop)));
            AddDiagnostic(diagnostic);
        }
    }

    private bool BaseContainsIndexConstraint(Type t, IndexConstraint subject, IndexInfo index)
    {
        foreach (var baseType in GetBaseTypes(t))
        {
            var hasSubject = subject.Property is { } prop
                ? GetPropertyOfObjectType(baseType, prop.Name) is not null
                : GetIndexInfoOfType(baseType, subject.KeyType) is not null;
            if (hasSubject && GetIndexTypeOfType(baseType, index.KeyType) is not null)
                return true;
        }
        return false;
    }

    private void CheckClassOrInterfaceForDuplicateIndexSignatures(Node node)
    {
        // Only check the type once
        var links = DeclaredTypeLinksOf(GetSymbolOfDeclaration(node)!);
        if (!links.IndexSignaturesChecked)
        {
            links.IndexSignaturesChecked = true;
            CheckTypeForDuplicateIndexSignatures(node);
        }
    }

    private void CheckTypeForDuplicateIndexSignatures(Node node)
    {
        // TypeScript 1.0 spec (April 2014)
        // 3.7.4: An object type can contain at most one string index signature and one numeric index signature.
        // 8.5: A class declaration can have at most one string index member declaration and one numeric index member declaration
        var indexSymbol = GetIndexSymbol(GetSymbolOfDeclaration(node)!);
        if (indexSymbol is null || (indexSymbol.Declarations?.Count ?? 0) <= 1)
            return;
        var indexSignatureMap = new List<(Type Type, List<Node> Declarations)>();
        foreach (var declaration in indexSymbol.Declarations!)
        {
            if (declaration.Kind == Kind.IndexSignature)
            {
                var parameters = declaration.Parameters();
                if (parameters.Count == 1 && parameters[0].Type() is { } parameterType)
                {
                    var keyType = GetTypeFromTypeNode(parameterType);
                    foreach (var t in (keyType.Flags & TypeFlags.Union) != 0 ? keyType.Types() : [keyType])
                    {
                        var index = indexSignatureMap.FindIndex(e => e.Type == t);
                        if (index < 0)
                            indexSignatureMap.Add((t, [declaration]));
                        else
                            indexSignatureMap[index].Declarations.Add(declaration);
                    }
                }
            }
            // Do nothing for late-bound index signatures: allow these to duplicate one another and explicit indexes
        }
        foreach (var (t, declarations) in indexSignatureMap)
        {
            if (declarations.Count > 1)
            {
                foreach (var declaration in declarations)
                    Error(declaration, Diagnostic.Duplicate_index_signature_for_type_0, TypeToString(t));
            }
        }
    }

    // ---- property initialization -------------------------------------------------------------------

    private void CheckPropertyInitialization(Node node)
    {
        if (!strictNullChecks || !strictPropertyInitialization || (node.Flags & NodeFlags.Ambient) != 0)
            return;
        var constructor = FindConstructorDeclaration(node);
        foreach (var member in node.Members())
        {
            if ((member.ModifierFlags() & ModifierFlags.Ambient) != 0)
                continue;
            if (!IsStatic(member) && IsPropertyWithoutInitializer(member))
            {
                var propName = member.Name()!;
                if (IsIdentifier(propName) || IsPrivateIdentifier(propName) || IsComputedPropertyName(propName))
                {
                    var t = GetTypeOfSymbol(GetSymbolOfDeclaration(member)!);
                    if (!((t.Flags & TypeFlags.AnyOrUnknown) != 0 || ContainsUndefinedType(t)))
                    {
                        if (constructor is null || !IsPropertyInitializedAtExit(propName, t, constructor))
                            Error(member.Name(), Diagnostic.Property_0_has_no_initializer_and_is_not_definitely_assigned_in_the_constructor, DeclarationNameToString(propName));
                    }
                }
            }
        }
    }

    private bool IsPropertyInitializedInStaticBlocks(Node declaration, Node initializer)
    {
        if (declaration.Name() is not { Kind: Kind.Identifier or Kind.PrivateIdentifier } name ||
            GetSymbolOfDeclaration(declaration) is not { } symbol)
            return false;
        // Members are in source order. Later static blocks cannot justify this read.
        foreach (var member in declaration.Parent!.Members())
        {
            if (member.Pos > initializer.Pos)
                break;
            if (IsClassStaticBlockDeclaration(member) && IsPropertyInitializedAtExit(name, GetTypeOfSymbol(symbol), member))
                return true;
        }
        return false;
    }

    private bool IsPropertyInitializedAtExit(Node propName, Type propType, Node container)
    {
        var flowType = GetFlowTypeOfReferenceEx(ThisProperty(propName, container), propType, GetOptionalType(propType, false), null);
        return !ContainsUndefinedType(flowType);
    }

    private static Node ThisProperty(Node propName, Node container)
    {
        // Query a synthetic `this.x` (or `this[x]`) at the container's return flow.
        var thisKeyword = new Node(Kind.ThisKeyword, -1, -1);
        Node reference;
        if (IsComputedPropertyName(propName))
        {
            reference = new Node(Kind.ElementAccessExpression, -1, -1) { ExpressionSlot = thisKeyword, ArgumentsList = [propName.Expression()!] };
        }
        else
        {
            reference = new Node(Kind.PropertyAccessExpression, -1, -1) { ExpressionSlot = thisKeyword, NameSlot = propName };
        }
        thisKeyword.Parent = reference;
        reference.Parent = container;
        reference.FlowNode = container.ReturnFlowNode;
        return reference;
    }

    // ---- interfaces ---------------------------------------------------------------------------------

    private void CheckInterfaceDeclaration(Node node)
    {
        if (!CheckGrammarModifiers(node))
            CheckGrammarInterfaceDeclaration(node);
        if (!ContainerAllowsBlockScopedVariable(node.Parent!))
            GrammarErrorOnNode(node, Diagnostic.X_0_declarations_can_only_be_declared_inside_a_block, "interface");
        CheckTypeParameters(node.TypeParameters());
        CheckTypeNameIsReserved(node.Name()!, Diagnostic.Interface_name_cannot_be_0);
        CheckExportsOnMergedDeclarations(node);
        var symbol = GetSymbolOfDeclaration(node)!;
        CheckTypeParameterListsIdentical(symbol);
        // Check once per checker, but report on the first interface declaration,
        // independently of which declaration is checked first.
        var links = DeclaredTypeLinksOf(symbol);
        if (!links.InterfaceChecked)
        {
            links.InterfaceChecked = true;
            var firstInterfaceDeclaration = GetDeclarationOfKind(symbol, Kind.InterfaceDeclaration)!;
            var t = GetDeclaredTypeOfSymbol(symbol);
            var typeWithThis = GetTypeWithThisArgument(t, null, false);
            // run subsequent checks only if first set succeeded
            if (CheckInheritedPropertiesAreIdentical(t, firstInterfaceDeclaration.Name()!))
            {
                foreach (var baseType in GetBaseTypes(t))
                {
                    var message = (baseType.Flags & TypeFlags.TypeParameter) != 0
                        ? Diagnostic.Interface_0_cannot_extend_type_parameter_1
                        : Diagnostic.Interface_0_incorrectly_extends_interface_1;
                    CheckTypeAssignableTo(typeWithThis, GetTypeWithThisArgument(baseType, t.AsInterfaceType()!.ThisType, false), firstInterfaceDeclaration.Name(), message);
                }
                CheckIndexConstraints(t, symbol, false);
            }
        }
        CheckObjectTypeForDuplicateDeclarations(node, false);
        foreach (var heritageElement in GetExtendsHeritageClauseElements(node))
        {
            if (heritageElement.Kind == Kind.ExpressionWithTypeArguments)
            {
                var expr = heritageElement.Expression()!;
                if (!IsEntityNameExpression(expr) || IsOptionalChain(expr))
                    Error(expr, Diagnostic.An_interface_can_only_extend_an_identifier_Slashqualified_name_with_optional_type_arguments);
            }
            CheckTypeReferenceNode(heritageElement);
        }
        CheckSourceElements(node.Members());
        CheckClassOrInterfaceForDuplicateIndexSignatures(node);
        RegisterForUnusedIdentifiersCheck(node);
    }

    private bool CheckInheritedPropertiesAreIdentical(Type t, Node typeNode)
    {
        var baseTypes = GetBaseTypes(t);
        if (baseTypes.Count < 2)
            return true;
        var seen = new Dictionary<string, (Symbol Prop, Type ContainingType)>(StringComparer.Ordinal);
        foreach (var (id, p) in ResolveDeclaredMembers(t).DeclaredMembers!.All())
        {
            if (IsNamedMember(p, id))
                seen[p.Name] = (p, t);
        }
        var identical = true;
        foreach (var bas in baseTypes)
        {
            var properties = GetPropertiesOfType(GetTypeWithThisArgument(bas, t.AsInterfaceType()!.ThisType, false));
            foreach (var prop in properties)
            {
                if (!seen.TryGetValue(prop.Name, out var existing))
                {
                    seen[prop.Name] = (prop, bas);
                }
                else
                {
                    var isInheritedProperty = existing.ContainingType != t;
                    if (isInheritedProperty && !IsPropertyIdenticalTo(existing.Prop, prop))
                    {
                        identical = false;
                        var typeName1 = TypeToString(existing.ContainingType);
                        var typeName2 = TypeToString(bas);
                        var errorInfo = NewDiagnosticForNode(typeNode, Diagnostic.Named_property_0_of_types_1_and_2_are_not_identical, SymbolToString(prop), typeName1, typeName2);
                        AddDiagnostic(CheckerDiagnostic.CreateChain(errorInfo, Diagnostic.Interface_0_cannot_simultaneously_extend_types_1_and_2, TypeToString(t), typeName1, typeName2));
                    }
                }
            }
        }
        return identical;
    }

    private bool IsPropertyIdenticalTo(Symbol sourceProp, Symbol targetProp) =>
        CompareProperties(sourceProp, targetProp, CompareTypesIdentical) != Ternary.False;

    // ---- duplicate members ----------------------------------------------------------------------------

    private void CheckObjectTypeForDuplicateDeclarations(Node node, bool checkPrivateNames)
    {
        var instanceNames = new Dictionary<string, int>(StringComparer.Ordinal);
        var staticNames = new Dictionary<string, int>(StringComparer.Ordinal);
        var privateNames = new Dictionary<string, int>(StringComparer.Ordinal);
        var nodeInAmbientContext = (node.Flags & NodeFlags.Ambient) != 0;
        void CheckPropertyOrAccessor(Symbol? symbol, int kind, bool isStatic)
        {
            if (symbol is null || (symbol.Declarations?.Count ?? 0) <= 1)
                return;
            var names = isStatic ? staticNames : instanceNames;
            var state = names.GetValueOrDefault(symbol.Name);
            if (state == 0)
            {
                // On first occurrence just record the kind
                names[symbol.Name] = kind;
            }
            else if (state == 1 || state == 2 && kind != 2)
            {
                // Error on second property or combination of property and accessor
                ReportDuplicateMemberErrors(node, symbol.Name, true, isStatic, Diagnostic.Duplicate_identifier_0);
                // Record that errors have been reported
                names[symbol.Name] = 3;
            }
        }
        foreach (var member in node.Members())
        {
            if (member.Kind == Kind.Constructor)
            {
                foreach (var param in member.Parameters())
                {
                    if (IsParameterPropertyDeclaration(param, member) && !IsBindingPattern(param.Name()))
                        CheckPropertyOrAccessor(GetSymbolOfDeclaration(param), 1, false);
                }
            }
            else
            {
                var symbol = GetSymbolOfDeclaration(member);
                var isStatic = HasStaticModifier(member);
                // In non-ambient contexts, check that static members are not named 'prototype'.
                if (!nodeInAmbientContext && isStatic && symbol is not null && symbol.Name == "prototype")
                    Error(member.Name(), Diagnostic.Static_property_0_conflicts_with_built_in_property_Function_0_of_constructor_function_1, symbol.Name, SymbolToString(GetSymbolOfDeclaration(node)!));
                // Check that this object type declaration doesn't contain multiple declarations of the same property,
                // or accessor and property declarations with the same name.
                if (member.Kind == Kind.PropertyDeclaration && !HasAccessorModifier(member) || member.Kind == Kind.PropertySignature)
                    CheckPropertyOrAccessor(symbol, 1, isStatic);
                else if (member.Kind is Kind.GetAccessor or Kind.SetAccessor || member.Kind == Kind.PropertyDeclaration && HasAccessorModifier(member))
                    CheckPropertyOrAccessor(symbol, 2, isStatic);
                // Check that each private identifier is used only for instance members or only for static members. It is an
                // error for an instance and a static member to have the same private identifier.
                if (checkPrivateNames && member.Name() is { } memberName && IsPrivateIdentifier(memberName) && symbol is not null)
                {
                    var flags = privateNames.GetValueOrDefault(symbol.Name);
                    if (flags != 3)
                    {
                        flags |= IsStatic(member) ? 2 : 1;
                        privateNames[symbol.Name] = flags;
                        if (flags == 3)
                            ReportDuplicateMemberErrors(node, symbol.Name, false, false, Diagnostic.Duplicate_identifier_0_Static_and_instance_elements_cannot_share_the_same_private_name);
                    }
                }
            }
        }
    }

    private void ReportDuplicateMemberErrors(Node node, string name, bool checkStatic, bool isStatic, Diagnostic message)
    {
        foreach (var member in node.Members())
        {
            if (member.Kind == Kind.Constructor)
            {
                foreach (var param in member.Parameters())
                {
                    if (IsParameterPropertyDeclaration(param, member) && !IsBindingPattern(param.Name()) && GetSymbolOfDeclaration(param) is { } symbol && symbol.Name == name)
                        Error(param.Name(), message, SymbolToString(symbol));
                }
            }
            else if (GetSymbolOfDeclaration(member) is { } symbol && symbol.Name == name && (!checkStatic || isStatic == IsStatic(member)))
            {
                Error(member.Name(), message, SymbolToString(symbol));
            }
        }
    }
}
