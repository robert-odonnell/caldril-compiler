// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/diagnostics/diagnostics_generated.go.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#.

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Diagnostic
{
    public static readonly Diagnostic JsxElementWithoutSignatures = new(2604,
        "JSX element type '{0}' does not have any construct or call signatures.");
    public static readonly Diagnostic JsxElementWithoutAttributes = new(2607,
        "JSX element class does not support attributes because it does not have a '{0}' property.");
    public static readonly Diagnostic MultipleJsxProperties = new(2608,
        "The global type 'JSX.{0}' may not have more than one property.");
    public static readonly Diagnostic NonArrayJsxSpreadChild = new(2609,
        "JSX spread child must be an array type.");
    public static readonly Diagnostic JsxNamespaceInPropertyAccess = new(2633,
        "JSX property access expressions cannot include JSX namespace names");
    public static readonly Diagnostic ReactComponentWithNamespace = new(2639,
        "React components cannot include JSX namespace names");
    public static readonly Diagnostic OverwrittenJsxAttribute = new(2710,
        "'{0}' are specified twice. The attribute named '{0}' will be overwritten.");
    public static readonly Diagnostic InvalidJsxComponent = new(2786,
        "'{0}' cannot be used as a JSX component.");
    public static readonly Diagnostic This_JSX_tag_requires_0_to_be_in_scope_but_it_could_not_be_found = new(2874,
        "This JSX tag requires '{0}' to be in scope, but it could not be found.");
    public static readonly Diagnostic MissingJsxRuntime = new(2875,
        "This JSX tag requires the module path '{0}' to exist, but none could be found. Make sure you have types for the appropriate package installed.");
    public static readonly Diagnostic Using_JSX_fragments_requires_fragment_factory_0_to_be_in_scope_but_it_could_not_be_found = new(2879,
        "Using JSX fragments requires fragment factory '{0}' to be in scope, but it could not be found.");
    public static readonly Diagnostic MissingJsxIntrinsicElements = new(7026,
        "JSX element implicitly has type 'any' because no interface 'JSX.{0}' exists.");
    public static readonly Diagnostic EmptyJsxAttribute = new(17000,
        "JSX attributes must only be assigned a non-empty 'expression'.");
    public static readonly Diagnostic DuplicateJsxAttribute = new(17001,
        "JSX elements cannot have multiple attributes with the same name.");
    public static readonly Diagnostic JsxDisabled = new(17004,
        "Cannot use JSX unless the '--jsx' flag is provided.");
    public static readonly Diagnostic MissingJsxFragmentFactory = new(17016,
        "The 'jsxFragmentFactory' compiler option must be provided to use JSX fragments with the 'jsxFactory' compiler option.");
    public static readonly Diagnostic MissingJsxFragmentPragma = new(17017,
        "An @jsxFrag pragma is required when using an @jsx pragma with JSX fragments.");
    public static readonly Diagnostic JsxCommaExpression = new(18007,
        "JSX expressions may not use the comma operator. Did you mean to write an array?");
}
