// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// checkPropertyAccessExpressionOrQualifiedName, checkPrivateIdentifierPropertyAccess,
// reportNonexistentProperty, typeHasStaticProperty, getSuggestedSymbolForNonexistentProperty,
// isValidPropertyAccessForCompletions, isPropertyAccessible, containerSeemsToBeEmptyDomElement,
// checkPropertyNotUsedBeforeDeclaration, isOptionalPropertyDeclaration,
// isPropertyDeclaredInAncestorClass, isInPropertyInitializerOrClassStaticBlock,
// checkPropertyAccessibility, checkPropertyAccessibilityEx, checkPropertyAccessibilityAtLocation,
// symbolHasNonMethodDeclaration, forEachProperty, isNodeUsedDuringClassInitialization,
// isNodeWithinClass, forEachEnclosingClass, isClassDerivedFromDeclaringClasses,
// getEnclosingClassFromThisParameter, getThisParameterFromNodeContext,
// isAssignmentToReadonlyEntity; utilities.go: isClassInstanceProperty,
// isThisInitializedObjectBindingExpression, isThisInitializedDeclaration.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. This replaces wave 1's type path of
// checkPropertyAccessExpressionOrQualifiedName. Not translated: the emit-helper checks, the
// deprecation suggestions, JS files (expando and unchecked-JS suggestions), and elaborateNeverIntersection.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private readonly HashSet<(Node, Type)> nonExistentProperties = [];

    private Type CheckPropertyAccessExpressionOrQualifiedName(Node node, Node left, Type leftType, Node right, CheckMode checkMode, bool writeOnly)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var assignmentKind = GetAssignmentTargetKind(node);
        var widenedType = assignmentKind != AssignmentKind.None || IsMethodAccessForCall(node) ? GetWidenedType(leftType) : leftType;
        var apparentType = GetApparentType(widenedType);
        var isAnyLike = IsTypeAny(apparentType) || apparentType == silentNeverType;
        Symbol? prop;
        if (IsPrivateIdentifier(right))
        {
            var lexicallyScopedSymbol = LookupSymbolForPrivateIdentifierDeclaration(right.Text, right);
            if (assignmentKind != AssignmentKind.None && lexicallyScopedSymbol?.ValueDeclaration is { Kind: Kind.MethodDeclaration })
                GrammarErrorOnNode(right, Diagnostic.Cannot_assign_to_private_method_0_Private_methods_are_not_writable, right.Text);
            if (isAnyLike)
            {
                if (lexicallyScopedSymbol is not null)
                    return IsErrorType(apparentType) ? ErrorType : apparentType;
                if (GetContainingClassExcludingClassDecorators(right) is null)
                {
                    GrammarErrorOnNode(right, Diagnostic.Private_identifiers_are_not_allowed_outside_class_bodies);
                    return AnyType;
                }
            }
            prop = lexicallyScopedSymbol is not null ? GetPropertyOfType(leftType, lexicallyScopedSymbol.Name) : null;
            if (prop is null)
            {
                // Check for private-identifier-specific shadowing and lexical-scoping errors.
                if (CheckPrivateIdentifierPropertyAccess(leftType, right, lexicallyScopedSymbol))
                    return ErrorType;
                if (GetContainingClassExcludingClassDecorators(right) is { } owner && IsPlainJsFile(GetSourceFileOfNode(owner)))
                    GrammarErrorOnNode(right, Diagnostic.PrivateFieldOutsideClass, right.Text);
            }
            else
            {
                var isSetonlyAccessor = (prop.Flags & SymbolFlags.SetAccessor) != 0 && (prop.Flags & SymbolFlags.GetAccessor) == 0;
                if (isSetonlyAccessor && assignmentKind != AssignmentKind.Definite)
                    Error(node, Diagnostic.Private_accessor_was_defined_without_a_getter);
            }
        }
        else
        {
            if (isAnyLike)
                return IsErrorType(apparentType) ? ErrorType : apparentType;
            prop = GetPropertyOfTypeEx(apparentType, right.Text, IsConstEnumObjectType(apparentType), node.Kind == Kind.QualifiedName);
        }
        Type propType;
        if (prop is null)
        {
            var indexInfo = !IsPrivateIdentifier(right) && (assignmentKind == AssignmentKind.None || !IsGenericObjectType(leftType) || IsThisTypeParameter(leftType))
                ? GetApplicableIndexInfoForName(apparentType, right.Text)
                : null;
            if (indexInfo is null)
            {
                if (leftType.Symbol == globalThisSymbol)
                {
                    var globalSymbol = globalThisSymbol.Exports?.Get(right.Text);
                    if (globalSymbol is not null && (globalSymbol.Flags & SymbolFlags.BlockScoped) != 0)
                        Error(right, Diagnostic.Property_0_does_not_exist_on_type_1, right.Text, TypeToString(leftType));
                    else if (noImplicitAny)
                        Error(right, Diagnostic.Element_implicitly_has_an_any_type_because_type_0_has_no_index_signature, TypeToString(leftType));
                    return AnyType;
                }
                if (right.Text != "" && !CheckAndReportErrorForExtendingInterface(node))
                {
                    var containingType = IsThisTypeParameter(leftType) ? apparentType : leftType;
                    // must be deferred because reporting this error can cause us to materialize the containing type completely (to print it), leading to erroneous circularity errors
                    AddDeferredDiagnostic(() => ReportNonexistentProperty(right, containingType));
                }
                return ErrorType;
            }
            if (indexInfo.IsReadonly && (IsAssignmentTarget(node) || IsDeleteTarget(node)))
                Error(node, Diagnostic.Index_signature_in_type_0_only_permits_reading, TypeToString(apparentType));
            propType = indexInfo.ValueType;
            if (compilerOptions.NoUncheckedIndexedAccess && assignmentKind != AssignmentKind.Definite)
                propType = GetUnionType([propType, missingType]);
            if (compilerOptions.NoPropertyAccessFromIndexSignature && IsPropertyAccessExpression(node))
                Error(right, Diagnostic.Property_0_comes_from_an_index_signature_so_it_must_be_accessed_with_0, right.Text);
        }
        else
        {
            CheckPropertyNotUsedBeforeDeclaration(prop, node, right);
            MarkPropertyAsReferenced(prop, node, left, GetResolvedSymbolOrNil(left));
            resolvedSymbols.Set(node.Id, prop);
            CheckPropertyAccessibility(node, left.Kind == Kind.SuperKeyword, IsWriteAccess(node), apparentType, prop);
            if (IsAssignmentToReadonlyEntity(node, prop, assignmentKind))
            {
                Error(right, Diagnostic.Cannot_assign_to_0_because_it_is_a_read_only_property, right.Text);
                return ErrorType;
            }
            if (IsThisPropertyAccessInConstructor(node, prop))
                propType = autoType;
            else if (writeOnly || IsWriteOnlyAccess(node))
                propType = GetWriteTypeOfSymbol(prop);
            else
                propType = GetTypeOfSymbol(prop);
        }
        return GetFlowTypeOfAccessExpression(node, prop, propType, right, checkMode);
    }

    // ast.IsDeleteTarget
    private static bool IsDeleteTarget(Node node)
    {
        if (!IsAccessExpression(node))
            return false;
        var parent = WalkUpParenthesizedExpressions(node.Parent!);
        return parent is { Kind: Kind.DeleteExpression };
    }

    private bool CheckPrivateIdentifierPropertyAccess(Type leftType, Node right, Symbol? lexicallyScopedIdentifier)
    {
        // Either the identifier could not be looked up in the lexical scope OR the lexically scoped identifier did not exist on the type.
        // Find a private identifier with the same description on the type.
        Symbol? propertyOnType = null;
        foreach (var symbol in GetPropertiesOfType(leftType))
        {
            var decl = symbol.ValueDeclaration;
            if (decl?.Name() is { Kind: Kind.PrivateIdentifier } declName && declName.Text == right.Text)
            {
                propertyOnType = symbol;
                break;
            }
        }
        var diagName = DeclarationNameToString(right);
        if (propertyOnType is not null)
        {
            var typeValueDecl = propertyOnType.ValueDeclaration!;
            var typeClass = GetContainingClass(typeValueDecl);
            // We found a private identifier property with the same description.
            // Either:
            // - There is a lexically scoped private identifier AND it shadows the one we found on the type.
            // - It is an attempt to access the private identifier outside of the class.
            if (lexicallyScopedIdentifier?.ValueDeclaration is { } lexicalValueDecl)
            {
                var lexicalClass = GetContainingClass(lexicalValueDecl);
                if (FindAncestor(lexicalClass, n => typeClass == n) is not null)
                {
                    var diagnostic = Error(right, Diagnostic.The_property_0_cannot_be_accessed_on_type_1_within_this_class_because_it_is_shadowed_by_another_private_identifier_with_the_same_spelling, diagName, TypeToString(leftType));
                    diagnostic.AddRelatedInfo(CreateDiagnosticForNode(lexicalValueDecl, Diagnostic.The_shadowing_declaration_of_0_is_defined_here, diagName));
                    diagnostic.AddRelatedInfo(CreateDiagnosticForNode(typeValueDecl, Diagnostic.The_declaration_of_0_that_you_probably_intended_to_use_is_defined_here, diagName));
                    return true;
                }
            }
            Error(right, Diagnostic.Property_0_is_not_accessible_outside_class_1_because_it_has_a_private_identifier, diagName, SymbolToString(typeClass!.Symbol()!));
            return true;
        }
        return false;
    }

    internal void ReportNonexistentProperty(Node propNode, Type containingType)
    {
        if (!nonExistentProperties.Add((propNode, containingType)))
            return;
        var links = NodeLinksOf(propNode);
        if ((links.Flags & NodeCheckFlags.TypeChecked) != 0)
            return; // error already made/in progress
        links.Flags |= NodeCheckFlags.TypeChecked;
        CheckerDiagnostic? diagnostic = null;
        if (!IsPrivateIdentifier(propNode) && (containingType.Flags & TypeFlags.Union) != 0 && (containingType.Flags & TypeFlags.Primitive) == 0)
        {
            foreach (var subtype in containingType.Types())
            {
                if (GetPropertyOfType(subtype, propNode.Text) is null && GetApplicableIndexInfoForName(subtype, propNode.Text) is null)
                {
                    diagnostic = NewDiagnosticChainForNode(diagnostic, propNode, Diagnostic.Property_0_does_not_exist_on_type_1, DeclarationNameToString(propNode), TypeToString(subtype));
                    break;
                }
            }
        }
        if (TypeHasStaticProperty(propNode.Text, containingType))
        {
            var propName = DeclarationNameToString(propNode);
            var typeName = TypeToString(containingType);
            diagnostic = NewDiagnosticChainForNode(diagnostic, propNode, Diagnostic.Property_0_does_not_exist_on_type_1_Did_you_mean_to_access_the_static_member_2_instead, propName, typeName, typeName + "." + propName);
        }
        else
        {
            var promisedType = GetPromisedTypeOfPromise(containingType);
            if (promisedType is not null && GetPropertyOfType(promisedType, propNode.Text) is not null)
            {
                diagnostic = NewDiagnosticChainForNode(diagnostic, propNode, Diagnostic.Property_0_does_not_exist_on_type_1, DeclarationNameToString(propNode), TypeToString(containingType));
                diagnostic.AddRelatedInfo(NewDiagnosticForNode(propNode, Diagnostic.Did_you_forget_to_use_await));
            }
            else
            {
                var missingProperty = DeclarationNameToString(propNode);
                var container = TypeToString(containingType);
                if (SuggestedLibForProperty(missingProperty, containingType) is { } library)
                {
                    diagnostic = NewDiagnosticChainForNode(diagnostic, propNode,
                        Diagnostic.Property_0_does_not_exist_on_type_1_Do_you_need_to_change_your_target_library_Try_changing_the_lib_compiler_option_to_2_or_later,
                        missingProperty, container, library);
                }
                else if (GetSuggestedSymbolForNonexistentProperty(propNode, containingType) is { } suggestion)
                {
                    var suggestedName = SymbolName(suggestion);
                    diagnostic = NewDiagnosticChainForNode(diagnostic, propNode, Diagnostic.Property_0_does_not_exist_on_type_1_Did_you_mean_2, missingProperty, container, suggestedName);
                    if (suggestion.ValueDeclaration is not null)
                        diagnostic.AddRelatedInfo(NewDiagnosticForNode(suggestion.ValueDeclaration, Diagnostic.X_0_is_declared_here, suggestedName));
                }
                else
                {
                    var message = ContainerSeemsToBeEmptyDomElement(containingType)
                        ? Diagnostic.Property_0_does_not_exist_on_type_1_Try_changing_the_lib_compiler_option_to_include_dom
                        : Diagnostic.Property_0_does_not_exist_on_type_1;
                    diagnostic = NewDiagnosticChainForNode(diagnostic, propNode, message, missingProperty, container);
                }
            }
        }
        AddErrorOrSuggestion(true, diagnostic);
    }

    private bool TypeHasStaticProperty(string propName, Type containingType)
    {
        if (containingType.Symbol is not null)
        {
            var prop = GetPropertyOfType(GetTypeOfSymbol(containingType.Symbol), propName);
            return prop?.ValueDeclaration is { } declaration && IsStatic(declaration);
        }
        return false;
    }

    private Symbol? GetSuggestedSymbolForNonexistentProperty(Node name, Type containingType)
    {
        IEnumerable<Symbol> props = GetPropertiesOfType(containingType);
        var parent = name.Parent!;
        if (IsPropertyAccessExpression(parent))
            props = props.Where(prop => IsValidPropertyAccessForCompletions(parent, containingType, prop)).ToList();
        return GetSpellingSuggestionForName(name.Text, props, SymbolFlags.Value);
    }

    private bool IsValidPropertyAccessForCompletions(Node node, Type t, Symbol property) =>
        IsPropertyAccessible(node, IsPropertyAccessExpression(node) && node.Expression()!.Kind == Kind.SuperKeyword, false, t, property);

    internal bool IsPropertyAccessible(Node node, bool isSuper, bool isWrite, Type containingType, Symbol property)
    {
        // Short-circuiting for improved performance.
        if (IsTypeAny(containingType))
            return true;
        // A #private property access in an optional chain is an error dealt with by the parser.
        // The checker does not check for it, so we need to do our own check here.
        if (property.ValueDeclaration is { } valueDeclaration && IsPrivateIdentifierClassElementDeclaration(valueDeclaration))
        {
            var declClass = GetContainingClass(valueDeclaration);
            return !IsOptionalChain(node) && declClass is not null && IsNodeDescendantOf(node, declClass);
        }
        return CheckPropertyAccessibilityAtLocation(node, isSuper, isWrite, containingType, property, null);
    }

    private static bool ContainerSeemsToBeEmptyDomElement(Type containingType) => false; // the profile has no DOM lib names

    private void CheckPropertyNotUsedBeforeDeclaration(Symbol prop, Node node, Node right)
    {
        var valueDeclaration = prop.ValueDeclaration;
        if (valueDeclaration is null || GetSourceFileOfNode(node).IsDeclarationFile)
            return;
        CheckerDiagnostic? diagnostic = null;
        var declarationName = right.Text;
        if (IsInPropertyInitializerOrClassStaticBlock(node, false) &&
            !IsOptionalPropertyDeclaration(valueDeclaration) &&
            !(IsAccessExpression(node) && IsAccessExpression(node.Expression()!)) &&
            !IsBlockScopedNameDeclaredBeforeUse(valueDeclaration, right) &&
            !(valueDeclaration.Kind == Kind.MethodDeclaration && (GetCombinedModifierFlags(valueDeclaration) & ModifierFlags.Static) != 0) &&
            (EmitStandardClassFields || !IsPropertyDeclaredInAncestorClass(prop)))
        {
            diagnostic = Error(right, Diagnostic.Property_0_is_used_before_its_initialization, declarationName);
        }
        else if (valueDeclaration.Kind == Kind.ClassDeclaration && node.Parent?.Kind != Kind.TypeReference && (valueDeclaration.Flags & NodeFlags.Ambient) == 0 &&
            !IsBlockScopedNameDeclaredBeforeUse(valueDeclaration, right))
        {
            diagnostic = Error(right, Diagnostic.Class_0_used_before_its_declaration, declarationName);
        }
        diagnostic?.AddRelatedInfo(NewDiagnosticForNode(valueDeclaration, Diagnostic.X_0_is_declared_here, declarationName));
    }

    private static bool IsOptionalPropertyDeclaration(Node node) =>
        node.Kind == Kind.PropertyDeclaration && !HasAccessorModifier(node) && node.PostfixToken() is { Kind: Kind.QuestionToken };

    private bool IsPropertyDeclaredInAncestorClass(Symbol prop)
    {
        if (prop.Parent is { } parent && (parent.Flags & SymbolFlags.Class) != 0)
        {
            var baseTypes = GetBaseTypes(GetDeclaredTypeOfSymbol(parent));
            if (baseTypes.Count != 0)
            {
                var superProperty = GetPropertyOfType(baseTypes[0], prop.Name);
                return superProperty?.ValueDeclaration is not null;
            }
        }
        return false;
    }

    private static bool IsInPropertyInitializerOrClassStaticBlock(Node node, bool ignoreArrowFunctions)
    {
        for (var n = node; n is not null; n = n.Parent)
        {
            switch (n.Kind)
            {
                case Kind.PropertyDeclaration or Kind.ClassStaticBlockDeclaration:
                    return true;
                case Kind.TypeQuery or Kind.JsxClosingElement:
                    return false;
                case Kind.ArrowFunction:
                    if (!ignoreArrowFunctions)
                        return false;
                    break;
                case Kind.Block:
                    if (IsFunctionLikeDeclaration(n.Parent!) && n.Parent!.Kind != Kind.ArrowFunction)
                        return false;
                    break;
            }
        }
        return false;
    }

    // ---- accessibility ---------------------------------------------------------------------------

    internal bool CheckPropertyAccessibility(Node node, bool isSuper, bool writing, Type t, Symbol prop) =>
        CheckPropertyAccessibilityEx(node, isSuper, writing, t, prop, true);

    private bool CheckPropertyAccessibilityEx(Node node, bool isSuper, bool writing, Type t, Symbol prop, bool reportError)
    {
        Node? errorNode = null;
        if (reportError)
        {
            errorNode = node.Kind switch
            {
                Kind.PropertyAccessExpression => node.Name(),
                Kind.QualifiedName => node.RightSlot,
                Kind.ImportType => node,
                Kind.BindingElement => node.PropertyName() ?? node.Name(),
                _ => node.Name(),
            };
        }
        return CheckPropertyAccessibilityAtLocation(node, isSuper, writing, t, prop, errorNode);
    }

    // Check whether the requested property can be accessed at the requested location.
    // Returns true if node is a valid property access, and false otherwise.
    private bool CheckPropertyAccessibilityAtLocation(Node location, bool isSuper, bool writing, Type containingType, Symbol prop, Node? errorNode)
    {
        var flags = GetDeclarationModifierFlagsFromSymbolEx(prop, writing);
        if (isSuper)
        {
            // TS 1.0 spec (April 2014): 4.8.2
            // - In a constructor, instance member function, instance member accessor, or
            //   instance member variable initializer where this references a derived class instance,
            //   a super property access is permitted and must specify a public instance member function of the base class.
            // - In a static member function or static member accessor
            //   where this references the constructor function object of a derived class,
            //   a super property access is permitted and must specify a public static member function of the base class.
            if ((flags & ModifierFlags.Abstract) != 0)
            {
                // A method cannot be accessed in a super property access if the method is abstract.
                if (errorNode is not null)
                    Error(errorNode, Diagnostic.Abstract_method_0_in_class_1_cannot_be_accessed_via_super_expression, SymbolToString(prop), TypeToString(GetDeclaringClass(prop)!));
                return false;
            }
            // A class field cannot be accessed via super.* from a derived class.
            // This is true for both [[Set]] (old) and [[Define]] (ES spec) semantics.
            if ((flags & ModifierFlags.Static) == 0 && (prop.Declarations ?? []).Any(IsClassInstanceProperty))
            {
                if (errorNode is not null)
                    Error(errorNode, Diagnostic.Class_field_0_defined_by_the_parent_class_is_not_accessible_in_the_child_class_via_super, SymbolToString(prop));
                return false;
            }
        }
        // Referencing abstract properties within their own constructors is not allowed
        if ((flags & ModifierFlags.Abstract) != 0 && SymbolHasNonMethodDeclaration(prop) &&
            (IsThisProperty(location) || IsThisInitializedObjectBindingExpression(location) ||
             location.Parent?.Kind == Kind.ObjectBindingPattern && IsThisInitializedDeclaration(location.Parent.Parent)))
        {
            var parentSymbol = GetParentOfSymbol(prop);
            if (parentSymbol is not null && (parentSymbol.Flags & SymbolFlags.Class) != 0 && IsNodeUsedDuringClassInitialization(location))
            {
                if (errorNode is not null)
                    Error(errorNode, Diagnostic.Abstract_property_0_in_class_1_cannot_be_accessed_in_the_constructor, SymbolToString(prop), SymbolToString(parentSymbol));
                return false;
            }
        }
        // Public properties are otherwise accessible.
        if ((flags & ModifierFlags.NonPublicAccessibilityModifier) == 0)
            return true;
        // Property is known to be private or protected at this point
        // Private property is accessible if the property is within the declaring class
        if ((flags & ModifierFlags.Private) != 0)
        {
            var declaringClassDeclaration = GetParentOfSymbol(prop) is { } parent ? GetClassLikeDeclarationOfSymbol(parent) : null;
            if (declaringClassDeclaration is null || !IsNodeWithinClass(location, declaringClassDeclaration))
            {
                if (errorNode is not null)
                    Error(errorNode, Diagnostic.Property_0_is_private_and_only_accessible_within_class_1, SymbolToString(prop), TypeToString(GetDeclaringClass(prop) ?? containingType));
                return false;
            }
            return true;
        }
        // Property is known to be protected at this point
        // All protected properties of a supertype are accessible in a super access
        if (isSuper)
            return true;
        // Find the first enclosing class that has the declaring classes of the protected constituents
        // of the property as base classes
        Type? enclosingClass = null;
        var container = GetContainingClass(location);
        while (container is not null)
        {
            var cls = GetDeclaredTypeOfSymbol(GetSymbolOfDeclaration(container)!);
            if (IsClassDerivedFromDeclaringClasses(cls, prop, writing))
            {
                enclosingClass = cls;
                break;
            }
            container = GetContainingClass(container);
        }
        // A protected property is accessible if the property is within the declaring class or classes derived from it
        if (enclosingClass is null)
        {
            // allow PropertyAccessibility if context is in function with this parameter
            // static member access is disallowed
            var cls = GetEnclosingClassFromThisParameter(location);
            if (cls is not null && IsClassDerivedFromDeclaringClasses(cls, prop, writing))
                enclosingClass = cls;
            if ((flags & ModifierFlags.Static) != 0 || enclosingClass is null)
            {
                if (errorNode is not null)
                    Error(errorNode, Diagnostic.Property_0_is_protected_and_only_accessible_within_class_1_and_its_subclasses, SymbolToString(prop), TypeToString(GetDeclaringClass(prop) ?? containingType));
                return false;
            }
        }
        // No further restrictions for static properties
        if ((flags & ModifierFlags.Static) != 0)
            return true;
        Type? effectiveContainingType = containingType;
        if ((containingType.Flags & TypeFlags.TypeParameter) != 0)
        {
            // get the original type -- represented as the type constraint of the 'this' type
            effectiveContainingType = containingType.AsTypeParameter().IsThisType ? GetConstraintOfTypeParameter(containingType) : GetBaseConstraintOfType(containingType);
        }
        if (effectiveContainingType is null || !HasBaseType(effectiveContainingType, enclosingClass))
        {
            if (errorNode is not null && effectiveContainingType is not null)
                Error(errorNode, Diagnostic.Property_0_is_protected_and_only_accessible_through_an_instance_of_class_1_This_is_an_instance_of_class_2,
                    SymbolToString(prop), TypeToString(enclosingClass), TypeToString(effectiveContainingType));
            return false;
        }
        return true;
    }

    private bool SymbolHasNonMethodDeclaration(Symbol symbol) => ForEachProperty(symbol, static p => (p.Flags & SymbolFlags.Method) == 0);

    // Invoke the callback for each underlying property symbol of the given symbol and return the first
    // value that isn't undefined.
    private bool ForEachProperty(Symbol prop, Func<Symbol, bool> callback)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((GetCheckFlags(prop) & CheckFlags.Synthetic) == 0)
            return callback(prop);
        if (ValueSymbolLinksOf(prop).ContainingType is not { } containingType)
            return callback(prop);
        foreach (var t in containingType.Types())
        {
            var p = GetPropertyOfType(t, prop.Name);
            if (p is not null && ForEachProperty(p, callback))
                return true;
        }
        return false;
    }

    private static bool IsNodeUsedDuringClassInitialization(Node node)
    {
        for (var element = node; element is not null; element = element.Parent)
        {
            if (element.Kind == Kind.Constructor && NodeIsPresent(element.Body()) || element.Kind == Kind.PropertyDeclaration)
                return true;
            if (IsClassLike(element) || IsFunctionLikeDeclaration(element))
                return false;
        }
        return false;
    }

    private static bool IsNodeWithinClass(Node node, Node classDeclaration)
    {
        for (var containingClass = GetContainingClass(node); containingClass is not null; containingClass = GetContainingClass(containingClass))
        {
            if (containingClass == classDeclaration)
                return true;
        }
        return false;
    }

    // Return true if the given class derives from each of the declaring classes of the protected
    // constituents of the given property.
    private bool IsClassDerivedFromDeclaringClasses(Type checkClass, Symbol prop, bool writing) =>
        !ForEachProperty(prop, p => (GetDeclarationModifierFlagsFromSymbolEx(p, writing) & ModifierFlags.Protected) != 0 &&
            GetDeclaringClass(p) is { } declaringClass && !HasBaseType(checkClass, declaringClass));

    private Type? GetEnclosingClassFromThisParameter(Node node)
    {
        // 'this' type for a node comes from, in priority order...
        // 1. The type of a syntactic 'this' parameter in the enclosing function scope
        var thisParameter = GetThisParameterFromNodeContext(node);
        Type? thisType = null;
        if (thisParameter?.Type() is { } thisTypeNode)
            thisType = GetTypeFromTypeNode(thisTypeNode);
        if (thisType is not null)
        {
            // 2. The constraint of a type parameter used for an explicit 'this' parameter
            if ((thisType.Flags & TypeFlags.TypeParameter) != 0)
                thisType = GetConstraintOfTypeParameter(thisType);
        }
        else
        {
            // 3. The 'this' parameter of a contextual type
            var thisContainer = GetThisContainer(node, false, false);
            if (IsFunctionLike(thisContainer))
                thisType = GetContextualThisParameterType(thisContainer);
        }
        if (thisType is not null && (thisType.ObjectFlags & (ObjectFlags.ClassOrInterface | ObjectFlags.Reference)) != 0)
            return GetTargetType(thisType);
        return null;
    }

    private static Node? GetThisParameterFromNodeContext(Node node)
    {
        var thisContainer = GetThisContainer(node, false, false);
        return IsFunctionLike(thisContainer) ? GetThisParameter(thisContainer) : null;
    }

    private static bool IsClassInstanceProperty(Node node) =>
        node.Parent is not null && IsClassLike(node.Parent) && node.Kind == Kind.PropertyDeclaration && !HasAccessorModifier(node);

    private static bool IsThisInitializedObjectBindingExpression(Node? node) =>
        node is not null && node.Kind is Kind.ShorthandPropertyAssignment or Kind.PropertyAssignment && node.Parent?.Parent is { Kind: Kind.BinaryExpression } binary &&
        binary.OperatorTokenSlot!.Kind == Kind.EqualsToken && binary.RightSlot!.Kind == Kind.ThisKeyword;

    private static bool IsThisInitializedDeclaration(Node? node) =>
        node is not null && IsVariableDeclaration(node) && node.Initializer() is { Kind: Kind.ThisKeyword };

    private bool IsAssignmentToReadonlyEntity(Node expr, Symbol symbol, AssignmentKind assignmentKind)
    {
        if (assignmentKind == AssignmentKind.None)
        {
            // no assignment means it doesn't matter whether the entity is readonly
            return false;
        }
        if (IsReadonlySymbol(symbol))
        {
            // Allow assignments to readonly properties within constructors of the same class declaration.
            if ((symbol.Flags & SymbolFlags.Property) != 0 && IsAccessExpression(expr) && expr.Expression()!.Kind == Kind.ThisKeyword)
            {
                // Look for if this is the constructor for the class that `symbol` is a property of.
                var ctor = GetControlFlowContainer(expr);
                if (ctor is null || ctor.Kind != Kind.Constructor)
                    return true;
                if (symbol.ValueDeclaration is { } valueDeclaration)
                {
                    var isAssignmentDeclaration = IsBinaryExpression(valueDeclaration);
                    var isLocalPropertyDeclaration = ctor.Parent == valueDeclaration.Parent;
                    var isLocalParameterProperty = ctor == valueDeclaration.Parent;
                    var isLocalThisPropertyAssignment = isAssignmentDeclaration && symbol.Parent?.ValueDeclaration == ctor.Parent;
                    var isLocalThisPropertyAssignmentConstructorFunction = isAssignmentDeclaration && symbol.Parent?.ValueDeclaration == ctor;
                    var isWriteableSymbol = isLocalPropertyDeclaration || isLocalParameterProperty || isLocalThisPropertyAssignment || isLocalThisPropertyAssignmentConstructorFunction;
                    return !isWriteableSymbol;
                }
            }
            return true;
        }
        if (IsAccessExpression(expr))
        {
            // references through namespace import should be readonly
            var node = SkipParentheses(expr.Expression()!);
            if (IsIdentifier(node))
            {
                var expressionSymbol = GetResolvedSymbol(node);
                if ((expressionSymbol.Flags & SymbolFlags.Alias) != 0)
                {
                    var declaration = GetDeclarationOfAliasSymbol(expressionSymbol);
                    return declaration is { Kind: Kind.NamespaceImport };
                }
            }
        }
        return false;
    }
}
