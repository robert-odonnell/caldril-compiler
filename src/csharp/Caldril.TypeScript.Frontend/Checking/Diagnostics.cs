// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/diagnostics/diagnostics.go
// (Message) and diagnostics_generated.go: the messages the ported checker paths report, with
// upstream's codes and wording.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Only the messages the translated functions use are listed;
// statement and declaration checking (wave 2) adds the rest as it ports them.

using System.Globalization;
using System.Text.RegularExpressions;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Diagnostic(int code, string text)
{
    public int Code { get; } = code;

    public string Text { get; } = text;

    [GeneratedRegex(@"\{(\d+)\}")]
    private static partial Regex Placeholder();

    public string Format(object?[] args) =>
        Placeholder().Replace(Text, match =>
        {
            var index = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            return index < args.Length ? Convert.ToString(args[index], CultureInfo.InvariantCulture) ?? "" : match.Value;
        });

    public override string ToString() => $"TS{Code}: {Text}";

    public static readonly Diagnostic Declaration_name_conflicts_with_built_in_global_identifier_0 = new(2397, "Declaration name conflicts with built-in global identifier '{0}'.");
    public static readonly Diagnostic Global_type_0_must_have_1_type_parameter_s = new(2317, "Global type '{0}' must have {1} type parameter(s).");
    public static readonly Diagnostic Global_type_0_must_be_a_class_or_interface_type = new(2316, "Global type '{0}' must be a class or interface type.");
    public static readonly Diagnostic Cannot_find_name_0 = new(2304, "Cannot find name '{0}'.");
    public static readonly Diagnostic Type_0_recursively_references_itself_as_a_base_type = new(2310, "Type '{0}' recursively references itself as a base type.");
    public static readonly Diagnostic Expression_produces_a_union_type_that_is_too_complex_to_represent = new(2590, "Expression produces a union type that is too complex to represent.");
    public static readonly Diagnostic Type_instantiation_is_excessively_deep_and_possibly_infinite = new(2589, "Type instantiation is excessively deep and possibly infinite.");
    public static readonly Diagnostic Instantiations_of_type_0_appear_infinitely_circular = new(5114, "Instantiations of type '{0}' appear infinitely circular.");
    public static readonly Diagnostic Instantiations_of_the_following_types_appear_infinitely_circular_Colon_0 = new(5115, "Instantiations of the following types appear infinitely circular: {0}.");
    public static readonly Diagnostic Type_produces_a_tuple_type_that_is_too_large_to_represent = new(2799, "Type produces a tuple type that is too large to represent.");
    public static readonly Diagnostic Expression_produces_a_tuple_type_that_is_too_large_to_represent = new(2800, "Expression produces a tuple type that is too large to represent.");

    internal static bool IsTypeLimit(int code) => code is 2589 or 2590 or 2799 or 2800 or 2859 or 5114 or 5115;
    public static readonly Diagnostic Property_0_does_not_exist_on_type_1 = new(2339, "Property '{0}' does not exist on type '{1}'.");
    public static readonly Diagnostic X_0_is_referenced_directly_or_indirectly_in_its_own_type_annotation = new(2502, "'{0}' is referenced directly or indirectly in its own type annotation.");
    public static readonly Diagnostic X_0_is_referenced_directly_or_indirectly_in_its_own_base_expression = new(2506, "'{0}' is referenced directly or indirectly in its own base expression.");
    public static readonly Diagnostic X_0_implicitly_has_type_any_because_it_does_not_have_a_type_annotation_and_is_referenced_directly_or_indirectly_in_its_own_initializer = new(7022, "'{0}' implicitly has type 'any' because it does not have a type annotation and is referenced directly or indirectly in its own initializer.");
    public static readonly Diagnostic Type_0_is_not_generic = new(2315, "Type '{0}' is not generic.");
    public static readonly Diagnostic Generic_type_0_requires_1_type_argument_s = new(2314, "Generic type '{0}' requires {1} type argument(s).");
    public static readonly Diagnostic Generic_type_0_requires_between_1_and_2_type_arguments = new(2707, "Generic type '{0}' requires between {1} and {2} type arguments.");
    public static readonly Diagnostic Type_alias_0_circularly_references_itself = new(2456, "Type alias '{0}' circularly references itself.");
    public static readonly Diagnostic Type_of_property_0_circularly_references_itself_in_mapped_type_1 = new(2615, "Type of property '{0}' circularly references itself in mapped type '{1}'.");
    public static readonly Diagnostic Type_parameter_0_has_a_circular_constraint = new(2313, "Type parameter '{0}' has a circular constraint.");
    public static readonly Diagnostic Cannot_find_namespace_0 = new(2503, "Cannot find namespace '{0}'.");
    public static readonly Diagnostic Namespace_0_has_no_exported_member_1 = new(2694, "Namespace '{0}' has no exported member '{1}'.");
    public static readonly Diagnostic Expected_0_arguments_but_got_1 = new(2554, "Expected {0} arguments, but got {1}.");
    public static readonly Diagnostic This_expression_is_not_callable = new(2349, "This expression is not callable.");
    public static readonly Diagnostic This_expression_is_not_constructable = new(2351, "This expression is not constructable.");
    public static readonly Diagnostic Element_implicitly_has_an_any_type_because_expression_of_type_0_can_t_be_used_to_index_type_1 = new(7053, "Element implicitly has an 'any' type because expression of type '{0}' can't be used to index type '{1}'.");
    public static readonly Diagnostic Object_is_possibly_undefined = new(2532, "Object is possibly 'undefined'.");
    public static readonly Diagnostic Object_is_possibly_null = new(2531, "Object is possibly 'null'.");
    public static readonly Diagnostic Object_is_possibly_null_or_undefined = new(2533, "Object is possibly 'null' or 'undefined'.");
    public static readonly Diagnostic X_0_is_possibly_undefined = new(18048, "'{0}' is possibly 'undefined'.");
    public static readonly Diagnostic X_0_is_possibly_null = new(18047, "'{0}' is possibly 'null'.");
    public static readonly Diagnostic X_0_is_possibly_null_or_undefined = new(18049, "'{0}' is possibly 'null' or 'undefined'.");
    public static readonly Diagnostic Argument_of_type_0_is_not_assignable_to_parameter_of_type_1 = new(2345, "Argument of type '{0}' is not assignable to parameter of type '{1}'.");
    public static readonly Diagnostic Type_0_is_not_assignable_to_type_1 = new(2322, "Type '{0}' is not assignable to type '{1}'.");
    public static readonly Diagnostic Duplicate_identifier_0 = new(2300, "Duplicate identifier '{0}'.");
    public static readonly Diagnostic The_left_hand_side_of_an_arithmetic_operation_must_be_of_type_any_number_bigint_or_an_enum_type = new(2362, "The left-hand side of an arithmetic operation must be of type 'any', 'number', 'bigint' or an enum type.");
    public static readonly Diagnostic The_right_hand_side_of_an_arithmetic_operation_must_be_of_type_any_number_bigint_or_an_enum_type = new(2363, "The right-hand side of an arithmetic operation must be of type 'any', 'number', 'bigint' or an enum type.");
    public static readonly Diagnostic Operator_0_cannot_be_applied_to_types_1_and_2 = new(2365, "Operator '{0}' cannot be applied to types '{1}' and '{2}'.");
    public static readonly Diagnostic X_0_is_of_type_unknown = new(18046, "'{0}' is of type 'unknown'.");
    public static readonly Diagnostic Base_constructor_return_type_0_is_not_an_object_type_or_intersection_of_object_types_with_statically_known_members = new(2509, "Base constructor return type '{0}' is not an object type or intersection of object types with statically known members.");
    public static readonly Diagnostic Type_0_is_not_a_constructor_function_type = new(2507, "Type '{0}' is not a constructor function type.");
    public static readonly Diagnostic Return_type_annotation_circularly_references_itself = new(2577, "Return type annotation circularly references itself.");
    public static readonly Diagnostic X_0_implicitly_has_return_type_any_because_it_does_not_have_a_return_type_annotation_and_is_referenced_directly_or_indirectly_in_one_of_its_return_expressions = new(7023, "'{0}' implicitly has return type 'any' because it does not have a return type annotation and is referenced directly or indirectly in one of its return expressions.");
    public static readonly Diagnostic Function_implicitly_has_return_type_any_because_it_does_not_have_a_return_type_annotation_and_is_referenced_directly_or_indirectly_in_one_of_its_return_expressions = new(7024, "Function implicitly has return type 'any' because it does not have a return type annotation and is referenced directly or indirectly in one of its return expressions.");
    public static readonly Diagnostic Type_0_is_not_an_array_type = new(2461, "Type '{0}' is not an array type.");
    public static readonly Diagnostic Tuple_type_0_of_length_1_has_no_element_at_index_2 = new(2493, "Tuple type '{0}' of length '{1}' has no element at index '{2}'.");
    public static readonly Diagnostic Type_0_cannot_be_used_as_an_index_type = new(2538, "Type '{0}' cannot be used as an index type.");
    public static readonly Diagnostic Type_0_cannot_be_used_to_index_type_1 = new(2536, "Type '{0}' cannot be used to index type '{1}'.");
    public static readonly Diagnostic Type_0_has_no_matching_index_signature_for_type_1 = new(2537, "Type '{0}' has no matching index signature for type '{1}'.");
    public static readonly Diagnostic Cannot_find_global_type_0 = new(2318, "Cannot find global type '{0}'.");
    public static readonly Diagnostic Cannot_find_global_value_0 = new(2468, "Cannot find global value '{0}'.");
}
