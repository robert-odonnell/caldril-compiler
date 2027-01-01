// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/diagnostics/diagnostics_generated.go.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#.

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Diagnostic
{
    public static readonly Diagnostic An_interface_can_only_extend_an_object_type_or_intersection_of_object_types_with_statically_known_members =
        new(2312, "An interface can only extend an object type or intersection of object types with statically known members.");
    public static readonly Diagnostic No_base_constructor_has_the_specified_number_of_type_arguments =
        new(2508, "No base constructor has the specified number of type arguments.");
    public static readonly Diagnostic Cannot_extend_a_class_0_Class_constructor_is_marked_as_private =
        new(2675, "Cannot extend a class '{0}'. Class constructor is marked as private.");
}
