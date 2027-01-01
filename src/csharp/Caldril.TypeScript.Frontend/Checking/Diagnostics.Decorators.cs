// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/diagnostics/diagnostics_generated.go.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#.

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Diagnostic
{
    public static readonly Diagnostic InvalidDecoratorTarget = new(1206,
        "Decorators are not valid here.");
    public static readonly Diagnostic DuplicateAccessorDecorators = new(1207,
        "Decorators cannot be applied to multiple get/set accessors of the same name.");
    public static readonly Diagnostic ClassDecoratorSignature = new(1238,
        "Unable to resolve signature of class decorator when called as an expression.");
    public static readonly Diagnostic ParameterDecoratorSignature = new(1239,
        "Unable to resolve signature of parameter decorator when called as an expression.");
    public static readonly Diagnostic PropertyDecoratorSignature = new(1240,
        "Unable to resolve signature of property decorator when called as an expression.");
    public static readonly Diagnostic MethodDecoratorSignature = new(1241,
        "Unable to resolve signature of method decorator when called as an expression.");
    public static readonly Diagnostic DecoratedOverload = new(1249,
        "A decorator can only decorate a method implementation, not an overload.");
    public static readonly Diagnostic InvalidDecoratorResult = new(1270,
        "Decorator function return type '{0}' is not assignable to type '{1}'.");
    public static readonly Diagnostic LegacyDecoratorResult = new(1271,
        "Decorator function return type is '{0}' but is expected to be 'void' or 'any'.");
    public static readonly Diagnostic DecoratorArity = new(1278,
        "The runtime will invoke the decorator with {1} arguments, but the decorator expects {0}.");
    public static readonly Diagnostic DecoratorRestArity = new(1279,
        "The runtime will invoke the decorator with {1} arguments, but the decorator expects at least {0}.");
    public static readonly Diagnostic UncalledDecorator = new(1329,
        "'{0}' accepts too few arguments to be used as a decorator here. Did you mean to call it first and write '@{0}()'?");
    public static readonly Diagnostic DecoratorBeforeExport = new(1486,
        "Decorator used before 'export' here.");
    public static readonly Diagnostic DecoratorNeedsParentheses = new(1497,
        "Expression must be enclosed in parentheses to be used as a decorator.");
    public static readonly Diagnostic InvalidDecoratorSyntax = new(1498,
        "Invalid syntax in decorator.");
    public static readonly Diagnostic DecoratorOnBothSidesOfExport = new(8038,
        "Decorators may not appear after 'export' or 'export default' if they also appear before 'export'.");
    public static readonly Diagnostic ClassDecoratorOnStaticPrivate = new(18036,
        "Class decorators can't be used with static private identifier. Consider removing the experimental decorator.");
}
