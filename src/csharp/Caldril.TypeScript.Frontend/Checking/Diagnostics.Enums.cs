// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/diagnostics/diagnostics_generated.go.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Messages used when checking enum declarations and accesses.

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Diagnostic
{
    public static readonly Diagnostic Enum_member_must_have_initializer =
        new(1061, "Enum member must have initializer.");
    public static readonly Diagnostic In_ambient_enum_declarations_member_initializer_must_be_constant_expression =
        new(1066, "In ambient enum declarations member initializer must be constant expression.");
    public static readonly Diagnostic Computed_property_names_are_not_allowed_in_enums =
        new(1164, "Computed property names are not allowed in enums.");
    public static readonly Diagnostic Namespaces_are_not_allowed_in_global_script_files_when_0_is_enabled_If_this_file_is_not_intended_to_be_a_global_script_set_moduleDetection_to_force_or_add_an_empty_export_statement =
        new(1280, "Namespaces are not allowed in global script files when '{0}' is enabled. If this file is not intended to be a global script, set 'moduleDetection' to 'force' or add an empty 'export {}' statement.");
    public static readonly Diagnostic Cannot_access_0_from_another_file_without_qualification_when_1_is_enabled_Use_2_instead =
        new(1281, "Cannot access '{0}' from another file without qualification when '{1}' is enabled. Use '{2}' instead.");
    public static readonly Diagnostic An_enum_member_cannot_have_a_numeric_name =
        new(2452, "An enum member cannot have a numeric name.");
    public static readonly Diagnostic X_const_enum_member_initializers_must_be_constant_expressions =
        new(2474, "const enum member initializers must be constant expressions.");
    public static readonly Diagnostic X_const_enums_can_only_be_used_in_property_or_index_access_expressions_or_the_right_hand_side_of_an_import_declaration_or_export_assignment_or_type_query =
        new(2475, "'const' enums can only be used in property or index access expressions or the right hand side of an import declaration or export assignment or type query.");
    public static readonly Diagnostic A_const_enum_member_can_only_be_accessed_using_a_string_literal =
        new(2476, "A const enum member can only be accessed using a string literal.");
    public static readonly Diagnostic X_const_enum_member_initializer_was_evaluated_to_a_non_finite_value =
        new(2477, "'const' enum member initializer was evaluated to a non-finite value.");
    public static readonly Diagnostic X_const_enum_member_initializer_was_evaluated_to_disallowed_value_NaN =
        new(2478, "'const' enum member initializer was evaluated to disallowed value 'NaN'.");
    public static readonly Diagnostic Property_0_is_used_before_being_assigned =
        new(2565, "Property '{0}' is used before being assigned.");
    public static readonly Diagnostic A_member_initializer_in_a_enum_declaration_cannot_reference_members_declared_after_it_including_members_defined_in_other_enums =
        new(2651, "A member initializer in a enum declaration cannot reference members declared after it, including members defined in other enums.");
    public static readonly Diagnostic Cannot_access_ambient_const_enums_when_0_is_enabled =
        new(2748, "Cannot access ambient const enums when '{0}' is enabled.");
    public static readonly Diagnostic Type_0_is_not_assignable_to_type_1_as_required_for_computed_enum_member_values =
        new(18033, "Type '{0}' is not assignable to type '{1}' as required for computed enum member values.");
    public static readonly Diagnostic X_0_has_a_string_type_but_must_have_syntactically_recognizable_string_syntax_when_isolatedModules_is_enabled =
        new(18055, "'{0}' has a string type, but must have syntactically recognizable string syntax when 'isolatedModules' is enabled.");
    public static readonly Diagnostic Enum_member_following_a_non_literal_numeric_member_must_have_an_initializer_when_isolatedModules_is_enabled =
        new(18056, "Enum member following a non-literal numeric member must have an initializer when 'isolatedModules' is enabled.");
}
