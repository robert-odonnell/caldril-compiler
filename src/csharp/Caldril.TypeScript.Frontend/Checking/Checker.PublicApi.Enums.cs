// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// GetConstantValue (the emitter's const-enum inlining question), as GetEnumMemberValueOf, without
// its restriction to const enums.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C# for compile-time evaluation of enum members.

using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    // getEnumMemberValue(member).value: a double for a numeric member, a string for a string one,
    // null for a computed member.
    public object? GetEnumMemberValueOf(Node member) => GetEnumMemberValue(member).Value;
}
