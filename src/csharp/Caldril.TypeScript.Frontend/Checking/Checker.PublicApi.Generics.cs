// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/exports.go:
// GetConstraintOfTypeParameter.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C# for the upgrade checker.

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    // GetConstraintOfTypeParameter: the declared constraint, or null for none (or a circular one).
    public Type? GetConstraintOfTypeParameterOf(Type typeParameter) => GetConstraintOfTypeParameter(typeParameter);
}
