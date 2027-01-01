// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/diagnostics/diagnostics_generated.go:
// the messages that tsc/internal/checker/relater.go reports, with upstream's codes and wording.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Only the relater's messages are listed (Diagnostics.cs has the
// rest). upstream's elidedInCompatibilityPyramid flag is the set ElidedInCompatibilityPyramid.

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Diagnostic
{
    public static readonly Diagnostic Argument_of_type_0_is_not_assignable_to_parameter_of_type_1_with_exactOptionalPropertyTypes_Colon_true_Consider_adding_undefined_to_the_types_of_the_target_s_properties = new(2379, "Argument of type '{0}' is not assignable to parameter of type '{1}' with 'exactOptionalPropertyTypes: true'. Consider adding 'undefined' to the types of the target's properties.");
    public static readonly Diagnostic A_this_based_type_guard_is_not_compatible_with_a_parameter_based_type_guard = new(2518, "A 'this'-based type guard is not compatible with a parameter-based type guard.");
    public static readonly Diagnostic Call_signature_return_types_0_and_1_are_incompatible = new(2202, "Call signature return types '{0}' and '{1}' are incompatible.");
    public static readonly Diagnostic Call_signatures_with_no_arguments_have_incompatible_return_types_0_and_1 = new(2204, "Call signatures with no arguments have incompatible return types '{0}' and '{1}'.");
    public static readonly Diagnostic Cannot_assign_a_0_constructor_type_to_a_1_constructor_type = new(2672, "Cannot assign a '{0}' constructor type to a '{1}' constructor type.");
    public static readonly Diagnostic Cannot_assign_an_abstract_constructor_type_to_a_non_abstract_constructor_type = new(2517, "Cannot assign an abstract constructor type to a non-abstract constructor type.");
    public static readonly Diagnostic Construct_signature_return_types_0_and_1_are_incompatible = new(2203, "Construct signature return types '{0}' and '{1}' are incompatible.");
    public static readonly Diagnostic Construct_signatures_with_no_arguments_have_incompatible_return_types_0_and_1 = new(2205, "Construct signatures with no arguments have incompatible return types '{0}' and '{1}'.");
    public static readonly Diagnostic Did_you_mean_to_call_this_expression = new(6212, "Did you mean to call this expression?");
    public static readonly Diagnostic Did_you_mean_to_use_new_with_this_expression = new(6213, "Did you mean to use 'new' with this expression?");
    public static readonly Diagnostic Each_declaration_of_0_1_differs_in_its_value_where_2_was_expected_but_3_was_given = new(4125, "Each declaration of '{0}.{1}' differs in its value, where '{2}' was expected but '{3}' was given.");
    public static readonly Diagnostic Excessive_complexity_comparing_types_0_and_1 = new(2859, "Excessive complexity comparing types '{0}' and '{1}'.");
    public static readonly Diagnostic Index_signature_for_type_0_is_missing_in_type_1 = new(2329, "Index signature for type '{0}' is missing in type '{1}'.");
    public static readonly Diagnostic Its_element_type_0_is_not_a_valid_JSX_element = new(2789, "Its element type '{0}' is not a valid JSX element.");
    public static readonly Diagnostic Its_instance_type_0_is_not_a_valid_JSX_element = new(2788, "Its instance type '{0}' is not a valid JSX element.");
    public static readonly Diagnostic Its_return_type_0_is_not_a_valid_JSX_element = new(2787, "Its return type '{0}' is not a valid JSX element.");
    public static readonly Diagnostic Object_literal_may_only_specify_known_properties_and_0_does_not_exist_in_type_1 = new(2353, "Object literal may only specify known properties, and '{0}' does not exist in type '{1}'.");
    public static readonly Diagnostic Object_literal_may_only_specify_known_properties_but_0_does_not_exist_in_type_1_Did_you_mean_to_write_2 = new(2561, "Object literal may only specify known properties, but '{0}' does not exist in type '{1}'. Did you mean to write '{2}'?");
    public static readonly Diagnostic One_value_of_0_1_is_the_string_2_and_the_other_is_assumed_to_be_an_unknown_numeric_value = new(4126, "One value of '{0}.{1}' is the string '{2}', and the other is assumed to be an unknown numeric value.");
    public static readonly Diagnostic Parameter_0_is_not_in_the_same_position_as_parameter_1 = new(1227, "Parameter '{0}' is not in the same position as parameter '{1}'.");
    public static readonly Diagnostic Property_0_in_type_1_refers_to_a_different_member_that_cannot_be_accessed_from_within_type_2 = new(18015, "Property '{0}' in type '{1}' refers to a different member that cannot be accessed from within type '{2}'.");
    public static readonly Diagnostic Property_0_is_incompatible_with_index_signature = new(2530, "Property '{0}' is incompatible with index signature.");
    public static readonly Diagnostic Property_0_is_missing_in_type_1 = new(2324, "Property '{0}' is missing in type '{1}'.");
    public static readonly Diagnostic Property_0_is_optional_in_type_1_but_required_in_type_2 = new(2327, "Property '{0}' is optional in type '{1}' but required in type '{2}'.");
    public static readonly Diagnostic Property_0_is_private_in_type_1_but_not_in_type_2 = new(2325, "Property '{0}' is private in type '{1}' but not in type '{2}'.");
    public static readonly Diagnostic Property_0_is_protected_but_type_1_is_not_a_class_derived_from_2 = new(2443, "Property '{0}' is protected but type '{1}' is not a class derived from '{2}'.");
    public static readonly Diagnostic Property_0_is_protected_in_type_1_but_public_in_type_2 = new(2444, "Property '{0}' is protected in type '{1}' but public in type '{2}'.");
    public static readonly Diagnostic Signature_0_must_be_a_type_predicate = new(1224, "Signature '{0}' must be a type predicate.");
    public static readonly Diagnostic Source_has_0_element_s_but_target_allows_only_1 = new(2619, "Source has {0} element(s) but target allows only {1}.");
    public static readonly Diagnostic Source_has_0_element_s_but_target_requires_1 = new(2618, "Source has {0} element(s) but target requires {1}.");
    public static readonly Diagnostic Source_provides_no_match_for_required_element_at_position_0_in_target = new(2623, "Source provides no match for required element at position {0} in target.");
    public static readonly Diagnostic Source_provides_no_match_for_variadic_element_at_position_0_in_target = new(2624, "Source provides no match for variadic element at position {0} in target.");
    public static readonly Diagnostic Target_allows_only_0_element_s_but_source_may_have_more = new(2621, "Target allows only {0} element(s) but source may have more.");
    public static readonly Diagnostic Target_requires_0_element_s_but_source_may_have_fewer = new(2620, "Target requires {0} element(s) but source may have fewer.");
    public static readonly Diagnostic Target_signature_provides_too_few_arguments_Expected_0_or_more_but_got_1 = new(2849, "Target signature provides too few arguments. Expected {0} or more, but got {1}.");
    public static readonly Diagnostic The_expected_type_comes_from_property_0_which_is_declared_here_on_type_1 = new(6500, "The expected type comes from property '{0}' which is declared here on type '{1}'");
    public static readonly Diagnostic The_expected_type_comes_from_the_return_type_of_this_signature = new(6502, "The expected type comes from the return type of this signature.");
    public static readonly Diagnostic The_expected_type_comes_from_this_index_signature = new(6501, "The expected type comes from this index signature.");
    public static readonly Diagnostic The_intersection_0_was_reduced_to_never_because_property_1_exists_in_multiple_constituents_and_is_private_in_some = new(18032, "The intersection '{0}' was reduced to 'never' because property '{1}' exists in multiple constituents and is private in some.");
    public static readonly Diagnostic The_intersection_0_was_reduced_to_never_because_property_1_has_conflicting_types_in_some_constituents = new(18031, "The intersection '{0}' was reduced to 'never' because property '{1}' has conflicting types in some constituents.");
    public static readonly Diagnostic The_Object_type_is_assignable_to_very_few_other_types_Did_you_mean_to_use_the_any_type_instead = new(2696, "The 'Object' type is assignable to very few other types. Did you mean to use the 'any' type instead?");
    public static readonly Diagnostic The_this_types_of_each_signature_are_incompatible = new(2685, "The 'this' types of each signature are incompatible.");
    public static readonly Diagnostic The_type_0_is_readonly_and_cannot_be_assigned_to_the_mutable_type_1 = new(4104, "The type '{0}' is 'readonly' and cannot be assigned to the mutable type '{1}'.");
    public static readonly Diagnostic The_types_of_0_are_incompatible_between_these_types = new(2200, "The types of '{0}' are incompatible between these types.");
    public static readonly Diagnostic The_types_returned_by_0_are_incompatible_between_these_types = new(2201, "The types returned by '{0}' are incompatible between these types.");
    public static readonly Diagnostic This_type_parameter_might_need_an_extends_0_constraint = new(2208, "This type parameter might need an `extends {0}` constraint.");
    public static readonly Diagnostic Type_0_has_no_properties_in_common_with_type_1 = new(2559, "Type '{0}' has no properties in common with type '{1}'.");
    public static readonly Diagnostic Type_0_is_not_assignable_to_type_1_Did_you_mean_2 = new(2820, "Type '{0}' is not assignable to type '{1}'. Did you mean '{2}'?");
    public static readonly Diagnostic Type_0_is_not_assignable_to_type_1_with_exactOptionalPropertyTypes_Colon_true_Consider_adding_undefined_to_the_types_of_the_target_s_properties = new(2375, "Type '{0}' is not assignable to type '{1}' with 'exactOptionalPropertyTypes: true'. Consider adding 'undefined' to the types of the target's properties.");
    public static readonly Diagnostic Type_0_provides_no_match_for_the_signature_1 = new(2658, "Type '{0}' provides no match for the signature '{1}'.");
    public static readonly Diagnostic Type_at_position_0_in_source_is_not_compatible_with_type_at_position_1_in_target = new(2626, "Type at position {0} in source is not compatible with type at position {1} in target.");
    public static readonly Diagnostic Type_at_positions_0_through_1_in_source_is_not_compatible_with_type_at_position_2_in_target = new(2627, "Type at positions {0} through {1} in source is not compatible with type at position {2} in target.");
    public static readonly Diagnostic Type_of_computed_property_s_value_is_0_which_is_not_assignable_to_type_1 = new(2418, "Type of computed property's value is '{0}', which is not assignable to type '{1}'.");
    public static readonly Diagnostic Type_originates_at_this_import_A_namespace_style_import_cannot_be_called_or_constructed_and_will_cause_a_failure_at_runtime_Consider_using_a_default_import_or_import_require_here_instead = new(7038, "Type originates at this import. A namespace-style import cannot be called or constructed, and will cause a failure at runtime. Consider using a default import or import require here instead.");
    public static readonly Diagnostic Type_predicate_0_is_not_assignable_to_1 = new(1226, "Type predicate '{0}' is not assignable to '{1}'.");
    public static readonly Diagnostic Types_have_separate_declarations_of_a_private_property_0 = new(2442, "Types have separate declarations of a private property '{0}'.");
    public static readonly Diagnostic Types_of_parameters_0_and_1_are_incompatible = new(2328, "Types of parameters '{0}' and '{1}' are incompatible.");
    public static readonly Diagnostic Types_of_property_0_are_incompatible = new(2326, "Types of property '{0}' are incompatible.");
    public static readonly Diagnostic Value_of_type_0_has_no_properties_in_common_with_type_1_Did_you_mean_to_call_it = new(2560, "Value of type '{0}' has no properties in common with type '{1}'. Did you mean to call it?");
    public static readonly Diagnostic Variadic_element_at_position_0_in_source_does_not_match_element_at_position_1_in_target = new(2625, "Variadic element at position {0} in source does not match element at position {1} in target.");
    public static readonly Diagnostic X_0_and_1_index_signatures_are_incompatible = new(2330, "'{0}' and '{1}' index signatures are incompatible.");
    public static readonly Diagnostic X_0_index_signatures_are_incompatible = new(2634, "'{0}' index signatures are incompatible.");
    public static readonly Diagnostic X_0_is_a_primitive_but_1_is_a_wrapper_object_Prefer_using_0_when_possible = new(2692, "'{0}' is a primitive, but '{1}' is a wrapper object. Prefer using '{0}' when possible.");
    public static readonly Diagnostic X_0_is_only_assignable_to_the_non_distributed_1_but_1_has_been_distributed_here = new(5113, "'{0}' is only assignable to the non-distributed '{1}', but '{1}' has been distributed here.");

    // Messages that are elided from the diagnostic chain built from an error chain (they mark
    // places for the chain reduction in Relater.ReportError and are never reported themselves).
    public static readonly HashSet<Diagnostic> ElidedInCompatibilityPyramid =
    [
        Call_signature_return_types_0_and_1_are_incompatible,
        Construct_signature_return_types_0_and_1_are_incompatible,
        Call_signatures_with_no_arguments_have_incompatible_return_types_0_and_1,
        Construct_signatures_with_no_arguments_have_incompatible_return_types_0_and_1,
    ];
}
