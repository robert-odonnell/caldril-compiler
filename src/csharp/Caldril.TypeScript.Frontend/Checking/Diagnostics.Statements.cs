// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/diagnostics/diagnostics_generated.go:
// the messages that statement and declaration checking, the grammar checks and the reporting
// paths report, with upstream's names, codes, categories and wording.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Only the messages the translated functions use are listed.

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Diagnostic
{
    public static readonly Diagnostic RestTrailingComma = new(1013, "A rest parameter or binding pattern may not have a trailing comma.");
    public static readonly Diagnostic IndexSignatureTrailingComma = new(1025, "An index signature cannot have a trailing comma.");
    public static readonly Diagnostic InvalidThisType = new(2526, "A 'this' type is available only in a non-static member of a class or interface. Use the class name here.");
    public static readonly Diagnostic InvalidSuper = new(2335, "'super' can only be referenced in a derived class.");
    public static readonly Diagnostic X_super_cannot_be_referenced_in_constructor_arguments = new(2336, "'super' cannot be referenced in constructor arguments.");
    public static readonly Diagnostic InvalidSuperCall = new(2337, "Super calls are not permitted outside constructors or in nested functions inside constructors.");
    public static readonly Diagnostic X_super_property_access_is_permitted_only_in_a_constructor_member_function_or_member_accessor_of_a_derived_class = new(2338, "'super' property access is permitted only in a constructor, member function, or member accessor of a derived class.");
    public static readonly Diagnostic X_super_cannot_be_referenced_in_a_computed_property_name = new(2466, "'super' cannot be referenced in a computed property name.");
    public static readonly Diagnostic X_super_can_only_be_referenced_in_members_of_derived_classes_or_object_literal_expressions = new(2660, "'super' can only be referenced in members of derived classes or object literal expressions.");
    public static readonly Diagnostic X_super_must_be_called_before_accessing_a_property_of_super_in_the_constructor_of_a_derived_class = new(17011, "'super' must be called before accessing a property of 'super' in the constructor of a derived class.");

    public static readonly Diagnostic A_0_modifier_cannot_be_used_with_an_import_declaration = new(1079, "A '{0}' modifier cannot be used with an import declaration.");
    public static readonly Diagnostic A_0_parameter_must_be_the_first_parameter = new(2680, "A '{0}' parameter must be the first parameter.");
    public static readonly Diagnostic A_bigint_literal_cannot_be_used_as_a_property_name = new(1539, "A 'bigint' literal cannot be used as a property name.");
    public static readonly Diagnostic A_binding_pattern_parameter_cannot_be_optional_in_an_implementation_signature = new(2463, "A binding pattern parameter cannot be optional in an implementation signature.");
    public static readonly Diagnostic A_break_statement_can_only_be_used_within_an_enclosing_iteration_or_switch_statement = new(1105, "A 'break' statement can only be used within an enclosing iteration or switch statement.");
    public static readonly Diagnostic A_break_statement_can_only_jump_to_a_label_of_an_enclosing_statement = new(1116, "A 'break' statement can only jump to a label of an enclosing statement.");
    public static readonly Diagnostic A_class_can_only_implement_an_identifier_Slashqualified_name_with_optional_type_arguments = new(2500, "A class can only implement an identifier/qualified-name with optional type arguments.");
    public static readonly Diagnostic A_class_can_only_implement_an_object_type_or_intersection_of_object_types_with_statically_known_members = new(2422, "A class can only implement an object type or intersection of object types with statically known members.");
    public static readonly Diagnostic A_class_cannot_extend_a_primitive_type_like_0_Classes_can_only_extend_constructable_values = new(2863, "A class cannot extend a primitive type like '{0}'. Classes can only extend constructable values.");
    public static readonly Diagnostic A_class_cannot_implement_a_primitive_type_like_0_It_can_only_implement_other_named_object_types = new(2864, "A class cannot implement a primitive type like '{0}'. It can only implement other named object types.");
    public static readonly Diagnostic Identifier_expected_0_is_a_reserved_word_in_strict_mode_Class_definitions_are_automatically_in_strict_mode =
        new(1213, "Identifier expected. '{0}' is a reserved word in strict mode. Class definitions are automatically in strict mode.");
    public static readonly Diagnostic A_class_declaration_without_the_default_modifier_must_have_a_name = new(1211, "A class declaration without the 'default' modifier must have a name.");
    public static readonly Diagnostic A_class_member_cannot_have_the_0_keyword = new(1248, "A class member cannot have the '{0}' keyword.");
    public static readonly Diagnostic A_comma_expression_is_not_allowed_in_a_computed_property_name = new(1171, "A comma expression is not allowed in a computed property name.");
    public static readonly Diagnostic A_computed_property_name_in_a_class_property_declaration_must_have_a_simple_literal_type_or_a_unique_symbol_type = new(1166, "A computed property name in a class property declaration must have a simple literal type or a 'unique symbol' type.");
    public static readonly Diagnostic A_computed_property_name_in_a_method_overload_must_refer_to_an_expression_whose_type_is_a_literal_type_or_a_unique_symbol_type = new(1168, "A computed property name in a method overload must refer to an expression whose type is a literal type or a 'unique symbol' type.");
    public static readonly Diagnostic A_computed_property_name_in_a_type_literal_must_refer_to_an_expression_whose_type_is_a_literal_type_or_a_unique_symbol_type = new(1170, "A computed property name in a type literal must refer to an expression whose type is a literal type or a 'unique symbol' type.");
    public static readonly Diagnostic A_computed_property_name_in_an_ambient_context_must_refer_to_an_expression_whose_type_is_a_literal_type_or_a_unique_symbol_type = new(1165, "A computed property name in an ambient context must refer to an expression whose type is a literal type or a 'unique symbol' type.");
    public static readonly Diagnostic A_computed_property_name_in_an_interface_must_refer_to_an_expression_whose_type_is_a_literal_type_or_a_unique_symbol_type = new(1169, "A computed property name in an interface must refer to an expression whose type is a literal type or a 'unique symbol' type.");
    public static readonly Diagnostic A_computed_property_name_must_be_of_type_string_number_symbol_or_any = new(2464, "A computed property name must be of type 'string', 'number', 'symbol', or 'any'.");
    public static readonly Diagnostic A_const_assertion_can_only_be_applied_to_references_to_enum_members_or_string_number_boolean_array_or_object_literals = new(1355, "A 'const' assertion can only be applied to references to enum members, or string, number, boolean, array, or object literals.");
    public static readonly Diagnostic A_const_initializer_in_an_ambient_context_must_be_a_string_or_numeric_literal_or_literal_enum_reference = new(1254, "A 'const' initializer in an ambient context must be a string or numeric literal or literal enum reference.");
    public static readonly Diagnostic A_constructor_cannot_contain_a_super_call_when_its_class_extends_null = new(17005, "A constructor cannot contain a 'super' call when its class extends 'null'.");
    public static readonly Diagnostic A_constructor_cannot_have_a_this_parameter = new(2681, "A constructor cannot have a 'this' parameter.");
    public static readonly Diagnostic A_continue_statement_can_only_be_used_within_an_enclosing_iteration_statement = new(1104, "A 'continue' statement can only be used within an enclosing iteration statement.");
    public static readonly Diagnostic A_continue_statement_can_only_jump_to_a_label_of_an_enclosing_iteration_statement = new(1115, "A 'continue' statement can only jump to a label of an enclosing iteration statement.");
    public static readonly Diagnostic A_declare_modifier_cannot_be_used_in_an_already_ambient_context = new(1038, "A 'declare' modifier cannot be used in an already ambient context.");
    public static readonly Diagnostic A_default_clause_cannot_appear_more_than_once_in_a_switch_statement = new(1113, "A 'default' clause cannot appear more than once in a 'switch' statement.");
    public static readonly Diagnostic A_default_export_can_only_be_used_in_an_ECMAScript_style_module = new(1319, "A default export can only be used in an ECMAScript-style module.");
    public static readonly Diagnostic A_default_export_must_be_at_the_top_level_of_a_file_or_module_declaration = new(1258, "A default export must be at the top level of a file or module declaration.");
    public static readonly Diagnostic A_definite_assignment_assertion_is_not_permitted_in_this_context = new(1255, "A definite assignment assertion '!' is not permitted in this context.");
    public static readonly Diagnostic A_destructuring_declaration_must_have_an_initializer = new(1182, "A destructuring declaration must have an initializer.");
    public static readonly Diagnostic A_function_returning_never_cannot_have_a_reachable_end_point = new(2534, "A function returning 'never' cannot have a reachable end point.");
    public static readonly Diagnostic A_function_that_is_called_with_the_new_keyword_cannot_have_a_this_type_that_is_void = new(2679, "A function that is called with the 'new' keyword cannot have a 'this' type that is 'void'.");
    public static readonly Diagnostic A_function_whose_declared_type_is_neither_undefined_void_nor_any_must_return_a_value = new(2355, "A function whose declared type is neither 'undefined', 'void', nor 'any' must return a value.");
    public static readonly Diagnostic A_generator_cannot_have_a_void_type_annotation = new(2505, "A generator cannot have a 'void' type annotation.");
    public static readonly Diagnostic A_get_accessor_cannot_have_parameters = new(1054, "A 'get' accessor cannot have parameters.");
    public static readonly Diagnostic A_get_accessor_must_be_at_least_as_accessible_as_the_setter = new(2808, "A get accessor must be at least as accessible as the setter");
    public static readonly Diagnostic A_get_accessor_must_return_a_value = new(2378, "A 'get' accessor must return a value.");
    public static readonly Diagnostic A_labeled_tuple_element_is_declared_as_optional_with_a_question_mark_after_the_name_and_before_the_colon_rather_than_after_the_type = new(5086, "A labeled tuple element is declared as optional with a question mark after the name and before the colon, rather than after the type.");
    public static readonly Diagnostic A_labeled_tuple_element_is_declared_as_rest_with_a_before_the_name_rather_than_before_the_type = new(5087, "A labeled tuple element is declared as rest with a '...' before the name, rather than before the type.");
    public static readonly Diagnostic A_mapped_type_may_not_declare_properties_or_methods = new(7061, "A mapped type may not declare properties or methods.");
    public static readonly Diagnostic A_mixin_class_must_have_a_constructor_with_a_single_rest_parameter_of_type_any = new(2545, "A mixin class must have a constructor with a single rest parameter of type 'any[]'.");
    public static readonly Diagnostic A_mixin_class_that_extends_from_a_type_variable_containing_an_abstract_construct_signature_must_also_be_declared_abstract = new(2797, "A mixin class that extends from a type variable containing an abstract construct signature must also be declared 'abstract'.");
    public static readonly Diagnostic A_module_cannot_have_multiple_default_exports = new(2528, "A module cannot have multiple default exports.");
    public static readonly Diagnostic A_namespace_declaration_cannot_be_in_a_different_file_from_a_class_or_function_with_which_it_is_merged = new(2433, "A namespace declaration cannot be in a different file from a class or function with which it is merged.");
    public static readonly Diagnostic A_namespace_declaration_cannot_be_located_prior_to_a_class_or_function_with_which_it_is_merged = new(2434, "A namespace declaration cannot be located prior to a class or function with which it is merged.");
    public static readonly Diagnostic A_namespace_declaration_is_only_allowed_at_the_top_level_of_a_namespace_or_module = new(1235, "A namespace declaration is only allowed at the top level of a namespace or module.");
    public static readonly Diagnostic A_namespace_declaration_should_not_be_declared_using_the_module_keyword_Please_use_the_namespace_keyword_instead = new(1540, "A 'namespace' declaration should not be declared using the 'module' keyword. Please use the 'namespace' keyword instead.");
    public static readonly Diagnostic A_parameter_initializer_is_only_allowed_in_a_function_or_constructor_implementation = new(2371, "A parameter initializer is only allowed in a function or constructor implementation.");
    public static readonly Diagnostic A_parameter_property_cannot_be_declared_using_a_rest_parameter = new(1317, "A parameter property cannot be declared using a rest parameter.");
    public static readonly Diagnostic A_parameter_property_is_only_allowed_in_a_constructor_implementation = new(2369, "A parameter property is only allowed in a constructor implementation.");
    public static readonly Diagnostic A_parameter_property_may_not_be_declared_using_a_binding_pattern = new(1187, "A parameter property may not be declared using a binding pattern.");
    public static readonly Diagnostic A_property_of_a_class_whose_type_is_a_unique_symbol_type_must_be_both_static_and_readonly = new(1331, "A property of a class whose type is a 'unique symbol' type must be both 'static' and 'readonly'.");
    public static readonly Diagnostic A_property_of_an_interface_or_type_literal_whose_type_is_a_unique_symbol_type_must_be_readonly = new(1330, "A property of an interface or type literal whose type is a 'unique symbol' type must be 'readonly'.");
    public static readonly Diagnostic A_required_element_cannot_follow_an_optional_element = new(1257, "A required element cannot follow an optional element.");
    public static readonly Diagnostic A_required_parameter_cannot_follow_an_optional_parameter = new(1016, "A required parameter cannot follow an optional parameter.");
    public static readonly Diagnostic A_rest_element_cannot_contain_a_binding_pattern = new(2501, "A rest element cannot contain a binding pattern.");
    public static readonly Diagnostic A_rest_element_cannot_follow_another_rest_element = new(1265, "A rest element cannot follow another rest element.");
    public static readonly Diagnostic A_rest_element_cannot_have_a_property_name = new(2566, "A rest element cannot have a property name.");
    public static readonly Diagnostic A_rest_element_cannot_have_an_initializer = new(1186, "A rest element cannot have an initializer.");
    public static readonly Diagnostic A_rest_element_must_be_last_in_a_destructuring_pattern = new(2462, "A rest element must be last in a destructuring pattern.");
    public static readonly Diagnostic A_rest_element_type_must_be_an_array_type = new(2574, "A rest element type must be an array type.");
    public static readonly Diagnostic A_rest_parameter_cannot_be_optional = new(1047, "A rest parameter cannot be optional.");
    public static readonly Diagnostic A_rest_parameter_cannot_have_an_initializer = new(1048, "A rest parameter cannot have an initializer.");
    public static readonly Diagnostic A_rest_parameter_must_be_last_in_a_parameter_list = new(1014, "A rest parameter must be last in a parameter list.");
    public static readonly Diagnostic A_rest_parameter_must_be_of_an_array_type = new(2370, "A rest parameter must be of an array type.");
    public static readonly Diagnostic A_return_statement_can_only_be_used_within_a_function_body = new(1108, "A 'return' statement can only be used within a function body.");
    public static readonly Diagnostic A_return_statement_cannot_be_used_inside_a_class_static_block = new(18041, "A 'return' statement cannot be used inside a class static block.");
    public static readonly Diagnostic A_set_accessor_cannot_have_a_return_type_annotation = new(1095, "A 'set' accessor cannot have a return type annotation.");
    public static readonly Diagnostic A_set_accessor_cannot_have_an_optional_parameter = new(1051, "A 'set' accessor cannot have an optional parameter.");
    public static readonly Diagnostic A_set_accessor_cannot_have_rest_parameter = new(1053, "A 'set' accessor cannot have rest parameter.");
    public static readonly Diagnostic A_set_accessor_must_have_exactly_one_parameter = new(1049, "A 'set' accessor must have exactly one parameter.");
    public static readonly Diagnostic A_set_accessor_parameter_cannot_have_an_initializer = new(1052, "A 'set' accessor parameter cannot have an initializer.");
    public static readonly Diagnostic A_spread_argument_must_either_have_a_tuple_type_or_be_passed_to_a_rest_parameter = new(2556, "A spread argument must either have a tuple type or be passed to a rest parameter.");
    public static readonly Diagnostic Rest_types_may_only_be_created_from_object_types = new(2700, "Rest types may only be created from object types.");
    public static readonly Diagnostic Spread_types_may_only_be_created_from_object_types = new(2698, "Spread types may only be created from object types.");
    public static readonly Diagnostic X_0_is_specified_more_than_once_so_this_usage_will_be_overwritten = new(2783, "'{0}' is specified more than once, so this usage will be overwritten.");
    public static readonly Diagnostic This_spread_always_overwrites_this_property = new(2785, "This spread always overwrites this property.");
    public static readonly Diagnostic A_super_call_must_be_a_root_level_statement_within_a_constructor_of_a_derived_class_that_contains_initialized_properties_parameter_properties_or_private_identifiers = new(2401, "A 'super' call must be a root-level statement within a constructor of a derived class that contains initialized properties, parameter properties, or private identifiers.");
    public static readonly Diagnostic A_super_call_must_be_the_first_statement_in_the_constructor_to_refer_to_super_or_this_when_a_derived_class_contains_initialized_properties_parameter_properties_or_private_identifiers = new(2376, "A 'super' call must be the first statement in the constructor to refer to 'super' or 'this' when a derived class contains initialized properties, parameter properties, or private identifiers.");
    public static readonly Diagnostic A_tuple_member_cannot_be_both_optional_and_rest = new(5085, "A tuple member cannot be both optional and rest.");
    public static readonly Diagnostic A_tuple_type_cannot_be_indexed_with_a_negative_value = new(2514, "A tuple type cannot be indexed with a negative value.");
    public static readonly Diagnostic A_type_literal_property_cannot_have_an_initializer = new(1247, "A type literal property cannot have an initializer.");
    public static readonly Diagnostic A_type_predicate_cannot_reference_a_rest_parameter = new(1229, "A type predicate cannot reference a rest parameter.");
    public static readonly Diagnostic A_type_predicate_cannot_reference_element_0_in_a_binding_pattern = new(1230, "A type predicate cannot reference element '{0}' in a binding pattern.");
    public static readonly Diagnostic A_type_predicate_is_only_allowed_in_return_type_position_for_functions_and_methods = new(1228, "A type predicate is only allowed in return type position for functions and methods.");
    public static readonly Diagnostic A_type_predicate_s_type_must_be_assignable_to_its_parameter_s_type = new(2677, "A type predicate's type must be assignable to its parameter's type.");
    public static readonly Diagnostic A_variable_whose_type_is_a_unique_symbol_type_must_be_const = new(1332, "A variable whose type is a 'unique symbol' type must be 'const'.");
    public static readonly Diagnostic Abstract_method_0_in_class_1_cannot_be_accessed_via_super_expression = new(2513, "Abstract method '{0}' in class '{1}' cannot be accessed via super expression.");
    public static readonly Diagnostic Abstract_methods_can_only_appear_within_an_abstract_class = new(1244, "Abstract methods can only appear within an abstract class.");
    public static readonly Diagnostic Abstract_properties_can_only_appear_within_an_abstract_class = new(1253, "Abstract properties can only appear within an abstract class.");
    public static readonly Diagnostic Abstract_property_0_in_class_1_cannot_be_accessed_in_the_constructor = new(2715, "Abstract property '{0}' in class '{1}' cannot be accessed in the constructor.");
    public static readonly Diagnostic Accessibility_modifier_already_seen = new(1028, "Accessibility modifier already seen.");
    public static readonly Diagnostic Accessors_must_both_be_abstract_or_non_abstract = new(2676, "Accessors must both be abstract or non-abstract.");
    public static readonly Diagnostic All_declarations_of_0_must_have_identical_constraints = new(2838, "All declarations of '{0}' must have identical constraints.");
    public static readonly Diagnostic All_declarations_of_0_must_have_identical_modifiers = new(2687, "All declarations of '{0}' must have identical modifiers.");
    public static readonly Diagnostic All_declarations_of_0_must_have_identical_type_parameters = new(2428, "All declarations of '{0}' must have identical type parameters.");
    public static readonly Diagnostic All_declarations_of_an_abstract_method_must_be_consecutive = new(2516, "All declarations of an abstract method must be consecutive.");
    public static readonly Diagnostic Ambient_module_declaration_cannot_specify_relative_module_name = new(2436, "Ambient module declaration cannot specify relative module name.");
    public static readonly Diagnostic Ambient_modules_cannot_be_nested_in_other_modules_or_namespaces = new(2435, "Ambient modules cannot be nested in other modules or namespaces.");
    public static readonly Diagnostic An_abstract_accessor_cannot_have_an_implementation = new(1318, "An abstract accessor cannot have an implementation.");
    public static readonly Diagnostic An_accessibility_modifier_cannot_be_used_with_a_private_identifier = new(18010, "An accessibility modifier cannot be used with a private identifier.");
    public static readonly Diagnostic An_accessor_cannot_have_type_parameters = new(1094, "An accessor cannot have type parameters.");
    public static readonly Diagnostic An_accessor_property_cannot_be_declared_optional = new(1276, "An 'accessor' property cannot be declared optional.");
    public static readonly Diagnostic An_ambient_module_declaration_is_only_allowed_at_the_top_level_in_a_file = new(1234, "An ambient module declaration is only allowed at the top level in a file.");
    public static readonly Diagnostic An_ambient_module_declaration_with_import_attributes_must_use_a_pattern_name_with_an_Asterisk_character = new(1550, "An ambient module declaration with import attributes must use a pattern name with an '*' character.");
    public static readonly Diagnostic An_argument_for_0_was_not_provided = new(6210, DiagnosticCategory.Message, "An argument for '{0}' was not provided.");
    public static readonly Diagnostic An_argument_matching_this_binding_pattern_was_not_provided = new(6211, DiagnosticCategory.Message, "An argument matching this binding pattern was not provided.");
    public static readonly Diagnostic An_arithmetic_operand_must_be_of_type_any_number_bigint_or_an_enum_type = new(2356, "An arithmetic operand must be of type 'any', 'number', 'bigint' or an enum type.");
    public static readonly Diagnostic An_arrow_function_cannot_have_a_this_parameter = new(2730, "An arrow function cannot have a 'this' parameter.");
    public static readonly Diagnostic An_enum_member_cannot_be_named_with_a_private_identifier = new(18024, "An enum member cannot be named with a private identifier.");
    public static readonly Diagnostic An_export_assignment_cannot_have_modifiers = new(1120, "An export assignment cannot have modifiers.");
    public static readonly Diagnostic An_export_assignment_must_be_at_the_top_level_of_a_file_or_module_declaration = new(1231, "An export assignment must be at the top level of a file or module declaration.");
    public static readonly Diagnostic An_export_declaration_can_only_be_used_at_the_top_level_of_a_namespace_or_module = new(1233, "An export declaration can only be used at the top level of a namespace or module.");
    public static readonly Diagnostic An_export_declaration_cannot_have_modifiers = new(1193, "An export declaration cannot have modifiers.");
    public static readonly Diagnostic An_expression_of_type_void_cannot_be_tested_for_truthiness = new(1345, "An expression of type 'void' cannot be tested for truthiness.");
    public static readonly Diagnostic An_implementation_cannot_be_declared_in_ambient_contexts = new(1183, "An implementation cannot be declared in ambient contexts.");
    public static readonly Diagnostic An_import_alias_cannot_use_import_type = new(1392, "An import alias cannot use 'import type'");
    public static readonly Diagnostic An_import_declaration_can_only_be_used_at_the_top_level_of_a_namespace_or_module = new(1232, "An import declaration can only be used at the top level of a namespace or module.");
    public static readonly Diagnostic An_import_declaration_cannot_have_modifiers = new(1191, "An import declaration cannot have modifiers.");
    public static readonly Diagnostic An_index_signature_cannot_have_a_rest_parameter = new(1017, "An index signature cannot have a rest parameter.");
    public static readonly Diagnostic An_index_signature_must_have_exactly_one_parameter = new(1096, "An index signature must have exactly one parameter.");
    public static readonly Diagnostic An_index_signature_parameter_cannot_have_a_question_mark = new(1019, "An index signature parameter cannot have a question mark.");
    public static readonly Diagnostic An_index_signature_parameter_cannot_have_an_accessibility_modifier = new(1018, "An index signature parameter cannot have an accessibility modifier.");
    public static readonly Diagnostic An_index_signature_parameter_cannot_have_an_initializer = new(1020, "An index signature parameter cannot have an initializer.");
    public static readonly Diagnostic An_index_signature_parameter_must_have_a_type_annotation = new(1022, "An index signature parameter must have a type annotation.");
    public static readonly Diagnostic An_index_signature_parameter_type_cannot_be_a_literal_type_or_generic_type_Consider_using_a_mapped_object_type_instead = new(1337, "An index signature parameter type cannot be a literal type or generic type. Consider using a mapped object type instead.");
    public static readonly Diagnostic An_index_signature_parameter_type_must_be_string_number_symbol_or_a_template_literal_type = new(1268, "An index signature parameter type must be 'string', 'number', 'symbol', or a template literal type.");
    public static readonly Diagnostic An_interface_can_only_extend_an_identifier_Slashqualified_name_with_optional_type_arguments = new(2499, "An interface can only extend an identifier/qualified-name with optional type arguments.");
    public static readonly Diagnostic An_interface_cannot_extend_a_primitive_type_like_0_It_can_only_extend_other_named_object_types = new(2840, "An interface cannot extend a primitive type like '{0}'. It can only extend other named object types.");
    public static readonly Diagnostic An_interface_property_cannot_have_an_initializer = new(1246, "An interface property cannot have an initializer.");
    public static readonly Diagnostic An_object_literal_cannot_have_multiple_get_Slashset_accessors_with_the_same_name = new(1118, "An object literal cannot have multiple get/set accessors with the same name.");
    public static readonly Diagnostic An_object_literal_cannot_have_multiple_properties_with_the_same_name = new(1117, "An object literal cannot have multiple properties with the same name.");
    public static readonly Diagnostic An_object_literal_cannot_have_property_and_accessor_with_the_same_name = new(1119, "An object literal cannot have property and accessor with the same name.");
    public static readonly Diagnostic An_object_member_cannot_be_declared_optional = new(1162, "An object member cannot be declared optional.");
    public static readonly Diagnostic An_optional_element_cannot_follow_a_rest_element = new(1266, "An optional element cannot follow a rest element.");
    public static readonly Diagnostic An_outer_value_of_this_is_shadowed_by_this_container = new(2738, DiagnosticCategory.Message, "An outer value of 'this' is shadowed by this container.");
    public static readonly Diagnostic An_overload_signature_cannot_be_declared_as_a_generator = new(1222, "An overload signature cannot be declared as a generator.");
    public static readonly Diagnostic Arguments_for_the_rest_parameter_0_were_not_provided = new(6236, "Arguments for the rest parameter '{0}' were not provided.");
    public static readonly Diagnostic Augmentations_for_the_global_scope_can_only_be_directly_nested_in_external_modules_or_ambient_module_declarations = new(2669, "Augmentations for the global scope can only be directly nested in external modules or ambient module declarations.");
    public static readonly Diagnostic Augmentations_for_the_global_scope_should_have_declare_modifier_unless_they_appear_in_already_ambient_context = new(2670, "Augmentations for the global scope should have 'declare' modifier unless they appear in already ambient context.");
    public static readonly Diagnostic Base_constructors_must_all_have_the_same_return_type = new(2510, "Base constructors must all have the same return type.");
    public static readonly Diagnostic Binding_element_0_implicitly_has_an_1_type = new(7031, "Binding element '{0}' implicitly has an '{1}' type.");
    public static readonly Diagnostic Block_scoped_variable_0_used_before_its_declaration = new(2448, "Block-scoped variable '{0}' used before its declaration.");
    public static readonly Diagnostic Call_signature_which_lacks_return_type_annotation_implicitly_has_an_any_return_type = new(7020, "Call signature, which lacks return-type annotation, implicitly has an 'any' return type.");
    public static readonly Diagnostic Cannot_access_0_1_because_0_is_a_type_but_not_a_namespace_Did_you_mean_to_retrieve_the_type_of_the_property_1_in_0_with_0_1 = new(2713, "Cannot access '{0}.{1}' because '{0}' is a type, but not a namespace. Did you mean to retrieve the type of the property '{1}' in '{0}' with '{0}[\"{1}\"]'?");
    public static readonly Diagnostic Cannot_assign_to_0_because_it_is_a_class = new(2629, "Cannot assign to '{0}' because it is a class.");
    public static readonly Diagnostic Cannot_assign_to_0_because_it_is_a_constant = new(2588, "Cannot assign to '{0}' because it is a constant.");
    public static readonly Diagnostic Cannot_assign_to_0_because_it_is_a_function = new(2630, "Cannot assign to '{0}' because it is a function.");
    public static readonly Diagnostic Cannot_assign_to_0_because_it_is_a_namespace = new(2631, "Cannot assign to '{0}' because it is a namespace.");
    public static readonly Diagnostic Cannot_assign_to_0_because_it_is_a_read_only_property = new(2540, "Cannot assign to '{0}' because it is a read-only property.");
    public static readonly Diagnostic Cannot_assign_to_0_because_it_is_an_enum = new(2628, "Cannot assign to '{0}' because it is an enum.");
    public static readonly Diagnostic Cannot_assign_to_0_because_it_is_an_import = new(2632, "Cannot assign to '{0}' because it is an import.");
    public static readonly Diagnostic Cannot_assign_to_0_because_it_is_not_a_variable = new(2539, "Cannot assign to '{0}' because it is not a variable.");
    public static readonly Diagnostic Cannot_assign_to_private_method_0_Private_methods_are_not_writable = new(2803, "Cannot assign to private method '{0}'. Private methods are not writable.");
    public static readonly Diagnostic Cannot_augment_module_0_with_value_exports_because_it_resolves_to_a_non_module_entity = new(2649, "Cannot augment module '{0}' with value exports because it resolves to a non-module entity.");
    public static readonly Diagnostic Cannot_create_an_instance_of_an_abstract_class = new(2511, "Cannot create an instance of an abstract class.");
    public static readonly Diagnostic Cannot_export_0_Only_local_declarations_can_be_exported_from_a_module = new(2661, "Cannot export '{0}'. Only local declarations can be exported from a module.");
    public static readonly Diagnostic Cannot_extend_an_interface_0_Did_you_mean_implements = new(2689, "Cannot extend an interface '{0}'. Did you mean 'implements'?");
    public static readonly Diagnostic Cannot_find_name_0_Did_you_mean_1 = new(2552, "Cannot find name '{0}'. Did you mean '{1}'?");
    public static readonly Diagnostic Cannot_find_name_0_Did_you_mean_the_instance_member_this_0 = new(2663, "Cannot find name '{0}'. Did you mean the instance member 'this.{0}'?");
    public static readonly Diagnostic Cannot_find_name_0_Did_you_mean_the_static_member_1_0 = new(2662, "Cannot find name '{0}'. Did you mean the static member '{1}.{0}'?");
    public static readonly Diagnostic Cannot_find_name_0_Did_you_mean_to_write_this_in_an_async_function = new(2311, "Cannot find name '{0}'. Did you mean to write this in an async function?");
    public static readonly Diagnostic Cannot_find_name_0_Do_you_need_to_change_your_target_library_Try_changing_the_lib_compiler_option_to_1_or_later = new(2583, "Cannot find name '{0}'. Do you need to change your target library? Try changing the 'lib' compiler option to '{1}' or later.");
    public static readonly Diagnostic Cannot_find_name_0_Do_you_need_to_change_your_target_library_Try_changing_the_lib_compiler_option_to_include_dom = new(2584, "Cannot find name '{0}'. Do you need to change your target library? Try changing the 'lib' compiler option to include 'dom'.");
    public static readonly Diagnostic Cannot_find_name_0_Do_you_need_to_install_type_definitions_for_Bun_Try_npm_i_save_dev_types_Slashbun_and_then_add_bun_to_the_types_field_in_your_tsconfig = new(2868, "Cannot find name '{0}'. Do you need to install type definitions for Bun? Try `npm i --save-dev @types/bun` and then add 'bun' to the types field in your tsconfig.");
    public static readonly Diagnostic Cannot_find_name_0_Do_you_need_to_install_type_definitions_for_a_test_runner_Try_npm_i_save_dev_types_Slashjest_or_npm_i_save_dev_types_Slashmocha_and_then_add_jest_or_mocha_to_the_types_field_in_your_tsconfig = new(2593, "Cannot find name '{0}'. Do you need to install type definitions for a test runner? Try `npm i --save-dev @types/jest` or `npm i --save-dev @types/mocha` and then add 'jest' or 'mocha' to the types field in your tsconfig.");
    public static readonly Diagnostic Cannot_find_name_0_Do_you_need_to_install_type_definitions_for_jQuery_Try_npm_i_save_dev_types_Slashjquery_and_then_add_jquery_to_the_types_field_in_your_tsconfig = new(2592, "Cannot find name '{0}'. Do you need to install type definitions for jQuery? Try `npm i --save-dev @types/jquery` and then add 'jquery' to the types field in your tsconfig.");
    public static readonly Diagnostic Cannot_find_name_0_Do_you_need_to_install_type_definitions_for_node_Try_npm_i_save_dev_types_Slashnode =
        new(2580, "Cannot find name '{0}'. Do you need to install type definitions for node? Try `npm i --save-dev @types/node`.");
    public static readonly Diagnostic Cannot_find_name_0_Do_you_need_to_install_type_definitions_for_jQuery_Try_npm_i_save_dev_types_Slashjquery =
        new(2581, "Cannot find name '{0}'. Do you need to install type definitions for jQuery? Try `npm i --save-dev @types/jquery`.");
    public static readonly Diagnostic Cannot_find_name_0_Do_you_need_to_install_type_definitions_for_a_test_runner_Try_npm_i_save_dev_types_Slashjest_or_npm_i_save_dev_types_Slashmocha =
        new(2582, "Cannot find name '{0}'. Do you need to install type definitions for a test runner? Try `npm i --save-dev @types/jest` or `npm i --save-dev @types/mocha`.");
    public static readonly Diagnostic Cannot_find_name_0_Do_you_need_to_install_type_definitions_for_Bun_Try_npm_i_save_dev_types_Slashbun =
        new(2867, "Cannot find name '{0}'. Do you need to install type definitions for Bun? Try `npm i --save-dev @types/bun`.");
    public static readonly Diagnostic Cannot_find_name_0_Do_you_need_to_install_type_definitions_for_node_Try_npm_i_save_dev_types_Slashnode_and_then_add_node_to_the_types_field_in_your_tsconfig = new(2591, "Cannot find name '{0}'. Do you need to install type definitions for node? Try `npm i --save-dev @types/node` and then add 'node' to the types field in your tsconfig.");
    public static readonly Diagnostic Cannot_find_namespace_0_Did_you_mean_1 = new(2833, "Cannot find namespace '{0}'. Did you mean '{1}'?");
    public static readonly Diagnostic Cannot_find_parameter_0 = new(1225, "Cannot find parameter '{0}'.");
    public static readonly Diagnostic Cannot_initialize_outer_scoped_variable_0_in_the_same_scope_as_block_scoped_declaration_1 = new(2481, "Cannot initialize outer scoped variable '{0}' in the same scope as block scoped declaration '{1}'.");
    public static readonly Diagnostic Cannot_invoke_an_object_which_is_possibly_null = new(2721, "Cannot invoke an object which is possibly 'null'.");
    public static readonly Diagnostic Cannot_invoke_an_object_which_is_possibly_null_or_undefined = new(2723, "Cannot invoke an object which is possibly 'null' or 'undefined'.");
    public static readonly Diagnostic Cannot_invoke_an_object_which_is_possibly_undefined = new(2722, "Cannot invoke an object which is possibly 'undefined'.");
    public static readonly Diagnostic Cannot_redeclare_block_scoped_variable_0 = new(2451, "Cannot redeclare block-scoped variable '{0}'.");
    public static readonly Diagnostic Cannot_redeclare_identifier_0_in_catch_clause = new(2492, "Cannot redeclare identifier '{0}' in catch clause.");
    public static readonly Diagnostic Cannot_use_namespace_0_as_a_type = new(2709, "Cannot use namespace '{0}' as a type.");
    public static readonly Diagnostic Cannot_use_namespace_0_as_a_value = new(2708, "Cannot use namespace '{0}' as a value.");
    public static readonly Diagnostic Catch_clause_variable_cannot_have_an_initializer = new(1197, "Catch clause variable cannot have an initializer.");
    public static readonly Diagnostic Catch_clause_variable_type_annotation_must_be_any_or_unknown_if_specified = new(1196, "Catch clause variable type annotation must be 'any' or 'unknown' if specified.");
    public static readonly Diagnostic Class_0_defines_instance_member_accessor_1_but_extended_class_2_defines_it_as_instance_member_function = new(2426, "Class '{0}' defines instance member accessor '{1}', but extended class '{2}' defines it as instance member function.");
    public static readonly Diagnostic Class_0_defines_instance_member_function_1_but_extended_class_2_defines_it_as_instance_member_accessor = new(2423, "Class '{0}' defines instance member function '{1}', but extended class '{2}' defines it as instance member accessor.");
    public static readonly Diagnostic Class_0_defines_instance_member_property_1_but_extended_class_2_defines_it_as_instance_member_function = new(2425, "Class '{0}' defines instance member property '{1}', but extended class '{2}' defines it as instance member function.");
    public static readonly Diagnostic Class_0_incorrectly_extends_base_class_1 = new(2415, "Class '{0}' incorrectly extends base class '{1}'.");
    public static readonly Diagnostic Class_0_incorrectly_implements_class_1_Did_you_mean_to_extend_1_and_inherit_its_members_as_a_subclass = new(2720, "Class '{0}' incorrectly implements class '{1}'. Did you mean to extend '{1}' and inherit its members as a subclass?");
    public static readonly Diagnostic Class_0_incorrectly_implements_interface_1 = new(2420, "Class '{0}' incorrectly implements interface '{1}'.");
    public static readonly Diagnostic Class_0_used_before_its_declaration = new(2449, "Class '{0}' used before its declaration.");
    public static readonly Diagnostic Class_constructor_may_not_be_a_generator = new(1368, "Class constructor may not be a generator.");
    public static readonly Diagnostic Class_constructor_may_not_be_an_accessor = new(1341, "Class constructor may not be an accessor.");
    public static readonly Diagnostic Class_declaration_cannot_implement_overload_list_for_0 = new(2813, "Class declaration cannot implement overload list for '{0}'.");
    public static readonly Diagnostic Class_field_0_defined_by_the_parent_class_is_not_accessible_in_the_child_class_via_super = new(2855, "Class field '{0}' defined by the parent class is not accessible in the child class via super.");
    public static readonly Diagnostic Class_name_cannot_be_0 = new(2414, "Class name cannot be '{0}'.");
    public static readonly Diagnostic Class_static_side_0_incorrectly_extends_base_class_static_side_1 = new(2417, "Class static side '{0}' incorrectly extends base class static side '{1}'.");
    public static readonly Diagnostic Classes_can_only_extend_a_single_class = new(1174, "Classes can only extend a single class.");
    public static readonly Diagnostic Classes_may_not_have_a_field_named_constructor = new(18006, "Classes may not have a field named 'constructor'.");
    public static readonly Diagnostic Consider_adding_a_declare_modifier_to_this_class = new(6506, DiagnosticCategory.Message, "Consider adding a 'declare' modifier to this class.");
    public static readonly Diagnostic Construct_signature_which_lacks_return_type_annotation_implicitly_has_an_any_return_type = new(7013, "Construct signature, which lacks return-type annotation, implicitly has an 'any' return type.");
    public static readonly Diagnostic Constructor_implementation_is_missing = new(2390, "Constructor implementation is missing.");
    public static readonly Diagnostic Constructor_of_class_0_is_private_and_only_accessible_within_the_class_declaration = new(2673, "Constructor of class '{0}' is private and only accessible within the class declaration.");
    public static readonly Diagnostic Constructor_of_class_0_is_protected_and_only_accessible_within_the_class_declaration = new(2674, "Constructor of class '{0}' is protected and only accessible within the class declaration.");
    public static readonly Diagnostic Constructors_for_derived_classes_must_contain_a_super_call = new(2377, "Constructors for derived classes must contain a 'super' call.");
    public static readonly Diagnostic Conversion_of_type_0_to_type_1_may_be_a_mistake_because_neither_type_sufficiently_overlaps_with_the_other_If_this_was_intentional_convert_the_expression_to_unknown_first = new(2352, "Conversion of type '{0}' to type '{1}' may be a mistake because neither type sufficiently overlaps with the other. If this was intentional, convert the expression to 'unknown' first.");
    public static readonly Diagnostic Declarations_with_definite_assignment_assertions_must_also_have_type_annotations = new(1264, "Declarations with definite assignment assertions must also have type annotations.");
    public static readonly Diagnostic Declarations_with_initializers_cannot_also_have_definite_assignment_assertions = new(1263, "Declarations with initializers cannot also have definite assignment assertions.");
    public static readonly Diagnostic Did_you_forget_to_use_await = new(2773, "Did you forget to use 'await'?");
    public static readonly Diagnostic Did_you_mean_0 = new(1369, DiagnosticCategory.Message, "Did you mean '{0}'?");
    public static readonly Diagnostic Did_you_mean_to_mark_this_function_as_async = new(1356, "Did you mean to mark this function as 'async'?");
    public static readonly Diagnostic Did_you_mean_to_use_a_Colon_An_can_only_follow_a_property_name_when_the_containing_object_literal_is_part_of_a_destructuring_pattern = new(1312, "Did you mean to use a ':'? An '=' can only follow a property name when the containing object literal is part of a destructuring pattern.");
    public static readonly Diagnostic Duplicate_function_implementation = new(2393, "Duplicate function implementation.");
    public static readonly Diagnostic Duplicate_identifier_0_Static_and_instance_elements_cannot_share_the_same_private_name = new(2804, "Duplicate identifier '{0}'. Static and instance elements cannot share the same private name.");
    public static readonly Diagnostic Duplicate_index_signature_for_type_0 = new(2374, "Duplicate index signature for type '{0}'.");
    public static readonly Diagnostic Duplicate_label_0 = new(1114, "Duplicate label '{0}'.");
    public static readonly Diagnostic Each_member_of_the_union_type_0_has_construct_signatures_but_none_of_those_signatures_are_compatible_with_each_other = new(2762, "Each member of the union type '{0}' has construct signatures, but none of those signatures are compatible with each other.");
    public static readonly Diagnostic Each_member_of_the_union_type_0_has_signatures_but_none_of_those_signatures_are_compatible_with_each_other = new(2758, "Each member of the union type '{0}' has signatures, but none of those signatures are compatible with each other.");
    public static readonly Diagnostic Element_implicitly_has_an_any_type_because_index_expression_is_not_of_type_number = new(7015, "Element implicitly has an 'any' type because index expression is not of type 'number'.");
    public static readonly Diagnostic Element_implicitly_has_an_any_type_because_type_0_has_no_index_signature = new(7017, "Element implicitly has an 'any' type because type '{0}' has no index signature.");
    public static readonly Diagnostic Element_implicitly_has_an_any_type_because_type_0_has_no_index_signature_Did_you_mean_to_call_1 = new(7052, "Element implicitly has an 'any' type because type '{0}' has no index signature. Did you mean to call '{1}'?");
    public static readonly Diagnostic Enum_0_used_before_its_declaration = new(2450, "Enum '{0}' used before its declaration.");
    public static readonly Diagnostic Enum_declarations_can_only_merge_with_namespace_or_other_enum_declarations = new(2567, "Enum declarations can only merge with namespace or other enum declarations.");
    public static readonly Diagnostic Enum_declarations_must_all_be_const_or_non_const = new(2473, "Enum declarations must all be const or non-const.");
    public static readonly Diagnostic Enum_name_cannot_be_0 = new(2431, "Enum name cannot be '{0}'.");
    public static readonly Diagnostic Expected_0_arguments_but_got_1_Did_you_forget_to_include_void_in_your_type_argument_to_Promise = new(2794, "Expected {0} arguments, but got {1}. Did you forget to include 'void' in your type argument to 'Promise'?");
    public static readonly Diagnostic Expected_0_type_arguments_but_got_1 = new(2558, "Expected {0} type arguments, but got {1}.");
    public static readonly Diagnostic Expected_at_least_0_arguments_but_got_1 = new(2555, "Expected at least {0} arguments, but got {1}.");
    public static readonly Diagnostic Exponentiation_cannot_be_performed_on_bigint_values_unless_the_target_option_is_set_to_es2016_or_later = new(2791, "Exponentiation cannot be performed on 'bigint' values unless the 'target' option is set to 'es2016' or later.");
    public static readonly Diagnostic Export_declarations_are_not_permitted_in_a_namespace = new(1194, "Export declarations are not permitted in a namespace.");
    public static readonly Diagnostic Fallthrough_case_in_switch = new(7029, "Fallthrough case in switch.");
    public static readonly Diagnostic Function_expression_which_lacks_return_type_annotation_implicitly_has_an_0_return_type = new(7011, "Function expression, which lacks return-type annotation, implicitly has an '{0}' return type.");
    public static readonly Diagnostic Function_implementation_is_missing_or_not_immediately_following_the_declaration = new(2391, "Function implementation is missing or not immediately following the declaration.");
    public static readonly Diagnostic Function_implementation_name_must_be_0 = new(2389, "Function implementation name must be '{0}'.");
    public static readonly Diagnostic Function_lacks_ending_return_statement_and_return_type_does_not_include_undefined = new(2366, "Function lacks ending return statement and return type does not include 'undefined'.");
    public static readonly Diagnostic Function_overload_must_be_static = new(2387, "Function overload must be static.");
    public static readonly Diagnostic Function_overload_must_not_be_static = new(2388, "Function overload must not be static.");
    public static readonly Diagnostic Function_with_bodies_can_only_merge_with_classes_that_are_ambient = new(2814, "Function with bodies can only merge with classes that are ambient.");
    public static readonly Diagnostic Generator_implicitly_has_yield_type_0_Consider_supplying_a_return_type_annotation = new(7025, "Generator implicitly has yield type '{0}'. Consider supplying a return type annotation.");
    public static readonly Diagnostic Generators_are_not_allowed_in_an_ambient_context = new(1221, "Generators are not allowed in an ambient context.");
    public static readonly Diagnostic Global_module_exports_may_only_appear_at_top_level = new(1316, "Global module exports may only appear at top level.");
    public static readonly Diagnostic Global_module_exports_may_only_appear_in_declaration_files = new(1315, "Global module exports may only appear in declaration files.");
    public static readonly Diagnostic Global_module_exports_may_only_appear_in_module_files = new(1314, "Global module exports may only appear in module files.");
    public static readonly Diagnostic Import_declarations_in_a_namespace_cannot_reference_a_module = new(1147, "Import declarations in a namespace cannot reference a module.");
    public static readonly Diagnostic Import_or_export_declaration_in_an_ambient_module_declaration_cannot_reference_module_through_relative_module_name = new(2439, "Import or export declaration in an ambient module declaration cannot reference module through relative module name.");
    public static readonly Diagnostic In_an_enum_with_multiple_declarations_only_one_declaration_can_omit_an_initializer_for_its_first_enum_element = new(2432, "In an enum with multiple declarations, only one declaration can omit an initializer for its first enum element.");
    public static readonly Diagnostic Private_or_protected_member_0_cannot_be_accessed_on_a_type_parameter = new(4105, "Private or protected member '{0}' cannot be accessed on a type parameter.");
    public static readonly Diagnostic Index_signature_in_type_0_only_permits_reading = new(2542, "Index signature in type '{0}' only permits reading.");
    public static readonly Diagnostic Index_signature_which_lacks_type_annotation_implicitly_has_an_any_type = new(7062, "Index signature, which lacks type annotation, implicitly has an 'any' type.");
    public static readonly Diagnostic Individual_declarations_in_merged_declaration_0_must_be_all_exported_or_all_local = new(2395, "Individual declarations in merged declaration '{0}' must be all exported or all local.");
    public static readonly Diagnostic Initializers_are_not_allowed_in_ambient_contexts = new(1039, "Initializers are not allowed in ambient contexts.");
    public static readonly Diagnostic Interface_0_cannot_extend_type_parameter_1 = new(2884, "Interface '{0}' cannot extend type parameter '{1}'.");
    public static readonly Diagnostic Interface_0_cannot_simultaneously_extend_types_1_and_2 = new(2320, "Interface '{0}' cannot simultaneously extend types '{1}' and '{2}'.");
    public static readonly Diagnostic Interface_0_incorrectly_extends_interface_1 = new(2430, "Interface '{0}' incorrectly extends interface '{1}'.");
    public static readonly Diagnostic Interface_declaration_cannot_have_implements_clause = new(1176, "Interface declaration cannot have 'implements' clause.");
    public static readonly Diagnostic Interface_name_cannot_be_0 = new(2427, "Interface name cannot be '{0}'.");
    public static readonly Diagnostic It_is_likely_that_you_are_missing_a_comma_to_separate_these_two_template_expressions_They_form_a_tagged_template_expression_which_cannot_be_invoked = new(2796, "It is likely that you are missing a comma to separate these two template expressions. They form a tagged template expression which cannot be invoked.");
    public static readonly Diagnostic Jump_target_cannot_cross_function_boundary = new(1107, "Jump target cannot cross function boundary.");
    public static readonly Diagnostic Left_side_of_comma_operator_is_unused_and_has_no_side_effects = new(2695, "Left side of comma operator is unused and has no side effects.");
    public static readonly Diagnostic Line_break_not_permitted_here = new(1142, "Line break not permitted here.");
    public static readonly Diagnostic Line_terminator_not_permitted_before_arrow = new(1200, "Line terminator not permitted before arrow.");
    public static readonly Diagnostic Mapped_object_type_implicitly_has_an_any_template_type = new(7039, "Mapped object type implicitly has an 'any' template type.");
    public static readonly Diagnostic Member_0_implicitly_has_an_1_type = new(7008, "Member '{0}' implicitly has an '{1}' type.");
    public static readonly Diagnostic Member_0_implicitly_has_an_1_type_but_a_better_type_may_be_inferred_from_usage = new(7045, DiagnosticCategory.Suggestion, "Member '{0}' implicitly has an '{1}' type, but a better type may be inferred from usage.");
    public static readonly Diagnostic Merged_declaration_0_cannot_include_a_default_export_declaration_Consider_adding_a_separate_export_default_0_declaration_instead = new(2652, "Merged declaration '{0}' cannot include a default export declaration. Consider adding a separate 'export default {0}' declaration instead.");
    public static readonly Diagnostic Method_0_cannot_have_an_implementation_because_it_is_marked_abstract = new(1245, "Method '{0}' cannot have an implementation because it is marked abstract.");
    public static readonly Diagnostic Modifiers_cannot_appear_here = new(1184, "Modifiers cannot appear here.");
    public static readonly Diagnostic Multiple_constructor_implementations_are_not_allowed = new(2392, "Multiple constructor implementations are not allowed.");
    public static readonly Diagnostic Named_property_0_of_types_1_and_2_are_not_identical = new(2319, "Named property '{0}' of types '{1}' and '{2}' are not identical.");
    public static readonly Diagnostic Neither_decorators_nor_modifiers_may_be_applied_to_this_parameters = new(1433, "Neither decorators nor modifiers may be applied to 'this' parameters.");
    public static readonly Diagnostic No_constituent_of_type_0_is_callable = new(2755, "No constituent of type '{0}' is callable.");
    public static readonly Diagnostic No_constituent_of_type_0_is_constructable = new(2759, "No constituent of type '{0}' is constructable.");
    public static readonly Diagnostic No_index_signature_with_a_parameter_of_type_0_was_found_on_type_1 = new(7054, "No index signature with a parameter of type '{0}' was found on type '{1}'.");
    public static readonly Diagnostic No_overload_expects_0_arguments_but_overloads_do_exist_that_expect_either_1_or_2_arguments = new(2575, "No overload expects {0} arguments, but overloads do exist that expect either {1} or {2} arguments.");
    public static readonly Diagnostic No_overload_expects_0_type_arguments_but_overloads_do_exist_that_expect_either_1_or_2_type_arguments = new(2743, "No overload expects {0} type arguments, but overloads do exist that expect either {1} or {2} type arguments.");
    public static readonly Diagnostic No_overload_matches_this_call = new(2769, "No overload matches this call.");
    public static readonly Diagnostic No_value_exists_in_scope_for_the_shorthand_property_0_Either_declare_one_or_provide_an_initializer = new(18004, "No value exists in scope for the shorthand property '{0}'. Either declare one or provide an initializer.");
    public static readonly Diagnostic Non_abstract_class_0_does_not_implement_inherited_abstract_member_1_from_class_2 = new(2515, "Non-abstract class '{0}' does not implement inherited abstract member {1} from class '{2}'.");
    public static readonly Diagnostic Non_abstract_class_0_is_missing_implementations_for_the_following_members_of_1_Colon_2 = new(2654, "Non-abstract class '{0}' is missing implementations for the following members of '{1}': {2}.");
    public static readonly Diagnostic Non_abstract_class_0_is_missing_implementations_for_the_following_members_of_1_Colon_2_and_3_more = new(2655, "Non-abstract class '{0}' is missing implementations for the following members of '{1}': {2} and {3} more.");
    public static readonly Diagnostic Non_abstract_class_expression_does_not_implement_inherited_abstract_member_0_from_class_1 = new(2653, "Non-abstract class expression does not implement inherited abstract member '{0}' from class '{1}'.");
    public static readonly Diagnostic Non_abstract_class_expression_is_missing_implementations_for_the_following_members_of_0_Colon_1 = new(2656, "Non-abstract class expression is missing implementations for the following members of '{0}': {1}.");
    public static readonly Diagnostic Non_abstract_class_expression_is_missing_implementations_for_the_following_members_of_0_Colon_1_and_2_more = new(2650, "Non-abstract class expression is missing implementations for the following members of '{0}': {1} and {2} more.");
    public static readonly Diagnostic Non_simple_parameter_declared_here = new(1348, "Non-simple parameter declared here.");
    public static readonly Diagnostic Not_all_code_paths_return_a_value = new(7030, "Not all code paths return a value.");
    public static readonly Diagnostic Not_all_constituents_of_type_0_are_callable = new(2756, "Not all constituents of type '{0}' are callable.");
    public static readonly Diagnostic Not_all_constituents_of_type_0_are_constructable = new(2760, "Not all constituents of type '{0}' are constructable.");
    public static readonly Diagnostic Object_is_of_type_unknown = new(2571, "Object is of type 'unknown'.");
    public static readonly Diagnostic Object_literal_s_property_0_implicitly_has_an_1_type = new(7018, "Object literal's property '{0}' implicitly has an '{1}' type.");
    public static readonly Diagnostic Only_a_single_variable_declaration_is_allowed_in_a_for_in_statement = new(1091, "Only a single variable declaration is allowed in a 'for...in' statement.");
    public static readonly Diagnostic Only_a_single_variable_declaration_is_allowed_in_a_for_of_statement = new(1188, "Only a single variable declaration is allowed in a 'for...of' statement.");
    public static readonly Diagnostic Only_a_void_function_can_be_called_with_the_new_keyword = new(2350, "Only a void function can be called with the 'new' keyword.");
    public static readonly Diagnostic Only_ambient_modules_can_use_quoted_names = new(1035, "Only ambient modules can use quoted names.");
    public static readonly Diagnostic Operator_0_cannot_be_applied_to_type_1 = new(2736, "Operator '{0}' cannot be applied to type '{1}'.");
    public static readonly Diagnostic Overload_signatures_must_all_be_abstract_or_non_abstract = new(2512, "Overload signatures must all be abstract or non-abstract.");
    public static readonly Diagnostic Overload_signatures_must_all_be_ambient_or_non_ambient = new(2384, "Overload signatures must all be ambient or non-ambient.");
    public static readonly Diagnostic Overload_signatures_must_all_be_exported_or_non_exported = new(2383, "Overload signatures must all be exported or non-exported.");
    public static readonly Diagnostic Overload_signatures_must_all_be_optional_or_required = new(2386, "Overload signatures must all be optional or required.");
    public static readonly Diagnostic Overload_signatures_must_all_be_public_private_or_protected = new(2385, "Overload signatures must all be public, private or protected.");
    public static readonly Diagnostic Parameter_0_cannot_reference_identifier_1_declared_after_it = new(2373, "Parameter '{0}' cannot reference identifier '{1}' declared after it.");
    public static readonly Diagnostic X_0_is_an_unused_renaming_of_1_Did_you_intend_to_use_it_as_a_type_annotation =
        new(2842, "'{0}' is an unused renaming of '{1}'. Did you intend to use it as a type annotation?");
    public static readonly Diagnostic We_can_only_write_a_type_for_0_by_adding_a_type_for_the_entire_parameter_here =
        new(2843, "We can only write a type for '{0}' by adding a type for the entire parameter here.");
    public static readonly Diagnostic Parameter_0_cannot_reference_itself = new(2372, "Parameter '{0}' cannot reference itself.");
    public static readonly Diagnostic Parameter_0_implicitly_has_an_1_type = new(7006, "Parameter '{0}' implicitly has an '{1}' type.");
    public static readonly Diagnostic Parameter_0_implicitly_has_an_1_type_but_a_better_type_may_be_inferred_from_usage = new(7044, DiagnosticCategory.Suggestion, "Parameter '{0}' implicitly has an '{1}' type, but a better type may be inferred from usage.");
    public static readonly Diagnostic Parameter_cannot_have_question_mark_and_initializer = new(1015, "Parameter cannot have question mark and initializer.");
    public static readonly Diagnostic Parameter_has_a_name_but_no_type_Did_you_mean_0_Colon_1 = new(7051, "Parameter has a name but no type. Did you mean '{0}: {1}'?");
    public static readonly Diagnostic Pattern_0_can_have_at_most_one_Asterisk_character = new(5061, "Pattern '{0}' can have at most one '*' character.");
    public static readonly Diagnostic Private_accessor_was_defined_without_a_getter = new(2806, "Private accessor was defined without a getter.");
    public static readonly Diagnostic Private_identifiers_are_not_allowed_outside_class_bodies = new(18016, "Private identifiers are not allowed outside class bodies.");
    public static readonly Diagnostic Private_identifiers_cannot_be_used_in_destructuring_patterns = new(18064, "Private identifiers cannot be used in destructuring patterns.");
    public static readonly Diagnostic Property_0_cannot_have_an_initializer_because_it_is_marked_abstract = new(1267, "Property '{0}' cannot have an initializer because it is marked abstract.");
    public static readonly Diagnostic Property_0_comes_from_an_index_signature_so_it_must_be_accessed_with_0 = new(4111, "Property '{0}' comes from an index signature, so it must be accessed with ['{0}'].");
    public static readonly Diagnostic Property_0_does_not_exist_on_type_1_Do_you_need_to_change_your_target_library_Try_changing_the_lib_compiler_option_to_2_or_later = new(2550, "Property '{0}' does not exist on type '{1}'. Do you need to change your target library? Try changing the 'lib' compiler option to '{2}' or later.");
    public static readonly Diagnostic Property_0_does_not_exist_on_type_1_Did_you_mean_2 = new(2551, "Property '{0}' does not exist on type '{1}'. Did you mean '{2}'?");
    public static readonly Diagnostic Property_0_does_not_exist_on_type_1_Did_you_mean_to_access_the_static_member_2_instead = new(2576, "Property '{0}' does not exist on type '{1}'. Did you mean to access the static member '{2}' instead?");
    public static readonly Diagnostic Property_0_does_not_exist_on_type_1_Try_changing_the_lib_compiler_option_to_include_dom = new(2812, "Property '{0}' does not exist on type '{1}'. Try changing the 'lib' compiler option to include 'dom'.");
    public static readonly Diagnostic Property_0_has_no_initializer_and_is_not_definitely_assigned_in_the_constructor = new(2564, "Property '{0}' has no initializer and is not definitely assigned in the constructor.");
    public static readonly Diagnostic Property_0_implicitly_has_type_any_because_its_get_accessor_lacks_a_return_type_annotation = new(7033, "Property '{0}' implicitly has type 'any', because its get accessor lacks a return type annotation.");
    public static readonly Diagnostic Property_0_implicitly_has_type_any_because_its_set_accessor_lacks_a_parameter_type_annotation = new(7032, "Property '{0}' implicitly has type 'any', because its set accessor lacks a parameter type annotation.");
    public static readonly Diagnostic Property_0_in_type_1_is_not_assignable_to_the_same_property_in_base_type_2 = new(2416, "Property '{0}' in type '{1}' is not assignable to the same property in base type '{2}'.");
    public static readonly Diagnostic Property_0_is_missing_in_type_1_but_required_in_type_2 = new(2741, "Property '{0}' is missing in type '{1}' but required in type '{2}'.");
    public static readonly Diagnostic Property_0_is_not_accessible_outside_class_1_because_it_has_a_private_identifier = new(18013, "Property '{0}' is not accessible outside class '{1}' because it has a private identifier.");
    public static readonly Diagnostic Property_0_is_private_and_only_accessible_within_class_1 = new(2341, "Property '{0}' is private and only accessible within class '{1}'.");
    public static readonly Diagnostic Property_0_is_protected_and_only_accessible_through_an_instance_of_class_1_This_is_an_instance_of_class_2 = new(2446, "Property '{0}' is protected and only accessible through an instance of class '{1}'. This is an instance of class '{2}'.");
    public static readonly Diagnostic Property_0_is_protected_and_only_accessible_within_class_1_and_its_subclasses = new(2445, "Property '{0}' is protected and only accessible within class '{1}' and its subclasses.");
    public static readonly Diagnostic Property_0_is_used_before_its_initialization = new(2729, "Property '{0}' is used before its initialization.");
    public static readonly Diagnostic Property_0_of_type_1_is_not_assignable_to_2_index_type_3 = new(2411, "Property '{0}' of type '{1}' is not assignable to '{2}' index type '{3}'.");
    public static readonly Diagnostic Property_0_will_overwrite_the_base_property_in_1_If_this_is_intentional_add_an_initializer_Otherwise_add_a_declare_modifier_or_remove_the_redundant_declaration = new(2612, "Property '{0}' will overwrite the base property in '{1}'. If this is intentional, add an initializer. Otherwise, add a 'declare' modifier or remove the redundant declaration.");
    public static readonly Diagnostic Property_assignment_expected = new(1136, "Property assignment expected.");
    public static readonly Diagnostic Required_type_parameters_may_not_follow_optional_type_parameters = new(2706, "Required type parameters may not follow optional type parameters.");
    public static readonly Diagnostic Rest_parameter_0_implicitly_has_an_any_type = new(7019, "Rest parameter '{0}' implicitly has an 'any[]' type.");
    public static readonly Diagnostic Rest_parameter_0_implicitly_has_an_any_type_but_a_better_type_may_be_inferred_from_usage = new(7047, DiagnosticCategory.Suggestion, "Rest parameter '{0}' implicitly has an 'any[]' type, but a better type may be inferred from usage.");
    public static readonly Diagnostic Return_type_of_constructor_signature_must_be_assignable_to_the_instance_type_of_the_class = new(2409, "Return type of constructor signature must be assignable to the instance type of the class.");
    public static readonly Diagnostic Right_operand_of_is_unreachable_because_the_left_operand_is_never_nullish = new(2869, "Right operand of ?? is unreachable because the left operand is never nullish.");
    public static readonly Diagnostic Setters_cannot_return_a_value = new(2408, "Setters cannot return a value.");
    public static readonly Diagnostic Statements_are_not_allowed_in_ambient_contexts = new(1036, "Statements are not allowed in ambient contexts.");
    public static readonly Diagnostic Static_members_cannot_reference_class_type_parameters = new(2302, "Static members cannot reference class type parameters.");
    public static readonly Diagnostic Static_property_0_conflicts_with_built_in_property_Function_0_of_constructor_function_1 = new(2699, "Static property '{0}' conflicts with built-in property 'Function.{0}' of constructor function '{1}'.");
    public static readonly Diagnostic String_literal_expected = new(1141, "String literal expected.");
    public static readonly Diagnostic Subsequent_property_declarations_must_have_the_same_type_Property_0_must_be_of_type_1_but_here_has_type_2 = new(2717, "Subsequent property declarations must have the same type.  Property '{0}' must be of type '{1}', but here has type '{2}'.");
    public static readonly Diagnostic Subsequent_variable_declarations_must_have_the_same_type_Variable_0_must_be_of_type_1_but_here_has_type_2 = new(2403, "Subsequent variable declarations must have the same type.  Variable '{0}' must be of type '{1}', but here has type '{2}'.");
    public static readonly Diagnostic The_0_operator_cannot_be_applied_to_type_symbol = new(2469, "The '{0}' operator cannot be applied to type 'symbol'.");
    public static readonly Diagnostic The_0_operator_is_not_allowed_for_boolean_types_Consider_using_1_instead = new(2447, "The '{0}' operator is not allowed for boolean types. Consider using '{1}' instead.");
    public static readonly Diagnostic The_body_of_an_if_statement_cannot_be_the_empty_statement = new(1313, "The body of an 'if' statement cannot be the empty statement.");
    public static readonly Diagnostic The_call_would_have_succeeded_against_this_implementation_but_implementation_signatures_of_overloads_are_not_externally_visible = new(2793, "The call would have succeeded against this implementation, but implementation signatures of overloads are not externally visible.");
    public static readonly Diagnostic The_containing_arrow_function_captures_the_global_value_of_this = new(7041, "The containing arrow function captures the global value of 'this'.");
    public static readonly Diagnostic The_declaration_of_0_that_you_probably_intended_to_use_is_defined_here = new(18018, "The declaration of '{0}' that you probably intended to use is defined here");
    public static readonly Diagnostic The_implementation_signature_is_declared_here = new(2750, "The implementation signature is declared here.");
    public static readonly Diagnostic The_intrinsic_keyword_can_only_be_used_to_declare_compiler_provided_intrinsic_types = new(2795, "The 'intrinsic' keyword can only be used to declare compiler provided intrinsic types.");
    public static readonly Diagnostic The_last_overload_gave_the_following_error = new(2770, "The last overload gave the following error.");
    public static readonly Diagnostic The_last_overload_is_declared_here = new(2771, "The last overload is declared here.");
    public static readonly Diagnostic The_left_hand_side_of_a_for_in_statement_cannot_be_a_destructuring_pattern = new(2491, "The left-hand side of a 'for...in' statement cannot be a destructuring pattern.");
    public static readonly Diagnostic The_left_hand_side_of_a_for_in_statement_cannot_use_a_type_annotation = new(2404, "The left-hand side of a 'for...in' statement cannot use a type annotation.");
    public static readonly Diagnostic The_left_hand_side_of_a_for_in_statement_may_not_be_an_optional_property_access = new(2780, "The left-hand side of a 'for...in' statement may not be an optional property access.");
    public static readonly Diagnostic The_left_hand_side_of_a_for_in_statement_must_be_a_variable_or_a_property_access = new(2406, "The left-hand side of a 'for...in' statement must be a variable or a property access.");
    public static readonly Diagnostic The_left_hand_side_of_a_for_in_statement_must_be_of_type_string_or_any = new(2405, "The left-hand side of a 'for...in' statement must be of type 'string' or 'any'.");
    public static readonly Diagnostic The_left_hand_side_of_a_for_of_statement_cannot_use_a_type_annotation = new(2483, "The left-hand side of a 'for...of' statement cannot use a type annotation.");
    public static readonly Diagnostic The_left_hand_side_of_a_for_of_statement_may_not_be_an_optional_property_access = new(2781, "The left-hand side of a 'for...of' statement may not be an optional property access.");
    public static readonly Diagnostic The_left_hand_side_of_a_for_of_statement_may_not_be_async = new(1106, "The left-hand side of a 'for...of' statement may not be 'async'.");
    public static readonly Diagnostic The_left_hand_side_of_a_for_of_statement_must_be_a_variable_or_a_property_access = new(2487, "The left-hand side of a 'for...of' statement must be a variable or a property access.");
    public static readonly Diagnostic The_left_hand_side_of_an_assignment_expression_may_not_be_an_optional_property_access = new(2779, "The left-hand side of an assignment expression may not be an optional property access.");
    public static readonly Diagnostic The_left_hand_side_of_an_assignment_expression_must_be_a_variable_or_a_property_access = new(2364, "The left-hand side of an assignment expression must be a variable or a property access.");
    public static readonly Diagnostic The_left_hand_side_of_an_instanceof_expression_must_be_of_type_any_an_object_type_or_a_type_parameter = new(2358, "The left-hand side of an 'instanceof' expression must be of type 'any', an object type or a type parameter.");
    public static readonly Diagnostic The_operand_of_a_delete_operator_cannot_be_a_private_identifier = new(18011, "The operand of a 'delete' operator cannot be a private identifier.");
    public static readonly Diagnostic The_operand_of_a_delete_operator_cannot_be_a_read_only_property = new(2704, "The operand of a 'delete' operator cannot be a read-only property.");
    public static readonly Diagnostic The_operand_of_a_delete_operator_must_be_a_property_reference = new(2703, "The operand of a 'delete' operator must be a property reference.");
    public static readonly Diagnostic The_operand_of_a_delete_operator_must_be_optional = new(2790, "The operand of a 'delete' operator must be optional.");
    public static readonly Diagnostic The_operand_of_an_increment_or_decrement_operator_may_not_be_an_optional_property_access = new(2777, "The operand of an increment or decrement operator may not be an optional property access.");
    public static readonly Diagnostic The_operand_of_an_increment_or_decrement_operator_must_be_a_variable_or_a_property_access = new(2357, "The operand of an increment or decrement operator must be a variable or a property access.");
    public static readonly Diagnostic The_property_0_cannot_be_accessed_on_type_1_within_this_class_because_it_is_shadowed_by_another_private_identifier_with_the_same_spelling = new(18014, "The property '{0}' cannot be accessed on type '{1}' within this class because it is shadowed by another private identifier with the same spelling.");
    public static readonly Diagnostic The_return_type_of_an_async_function_or_method_must_be_the_global_Promise_T_type_Did_you_mean_to_write_Promise_0 = new(1064, "The return type of an async function or method must be the global Promise<T> type. Did you mean to write 'Promise<{0}>'?");
    public static readonly Diagnostic The_right_hand_side_of_a_for_in_statement_must_be_of_type_any_an_object_type_or_a_type_parameter_but_here_has_type_0 = new(2407, "The right-hand side of a 'for...in' statement must be of type 'any', an object type or a type parameter, but here has type '{0}'.");
    public static readonly Diagnostic The_right_hand_side_of_an_instanceof_expression_must_be_either_of_type_any_a_class_function_or_other_type_assignable_to_the_Function_interface_type_or_an_object_type_with_a_Symbol_hasInstance_method = new(2359, "The right-hand side of an 'instanceof' expression must be either of type 'any', a class, function, or other type assignable to the 'Function' interface type, or an object type with a 'Symbol.hasInstance' method.");
    public static readonly Diagnostic The_shadowing_declaration_of_0_is_defined_here = new(18017, "The shadowing declaration of '{0}' is defined here");
    public static readonly Diagnostic The_target_of_an_object_rest_assignment_may_not_be_an_optional_property_access = new(2778, "The target of an object rest assignment may not be an optional property access.");
    public static readonly Diagnostic The_target_of_an_object_rest_assignment_must_be_a_variable_or_a_property_access = new(2701, "The target of an object rest assignment must be a variable or a property access.");
    public static readonly Diagnostic The_this_context_of_type_0_is_not_assignable_to_method_s_this_of_type_1 = new(2684, "The 'this' context of type '{0}' is not assignable to method's 'this' of type '{1}'.");
    public static readonly Diagnostic The_value_0_cannot_be_used_here = new(18050, "The value '{0}' cannot be used here.");
    public static readonly Diagnostic The_variable_declaration_of_a_for_in_statement_cannot_have_an_initializer = new(1189, "The variable declaration of a 'for...in' statement cannot have an initializer.");
    public static readonly Diagnostic The_variable_declaration_of_a_for_of_statement_cannot_have_an_initializer = new(1190, "The variable declaration of a 'for...of' statement cannot have an initializer.");
    public static readonly Diagnostic X_0_list_cannot_be_empty = new(1097, "'{0}' list cannot be empty.");
    public static readonly Diagnostic Variable_declaration_list_cannot_be_empty = new(1123, "Variable declaration list cannot be empty.");
    public static readonly Diagnostic The_with_statement_is_not_supported_All_symbols_in_a_with_block_will_have_type_any = new(2410, "The 'with' statement is not supported. All symbols in a 'with' block will have type 'any'.");
    public static readonly Diagnostic This_comparison_appears_to_be_unintentional_because_the_types_0_and_1_have_no_overlap = new(2367, "This comparison appears to be unintentional because the types '{0}' and '{1}' have no overlap.");
    public static readonly Diagnostic This_condition_will_always_return_0 = new(2845, "This condition will always return '{0}'.");
    public static readonly Diagnostic This_condition_will_always_return_0_since_JavaScript_compares_objects_by_reference_not_value = new(2839, "This condition will always return '{0}' since JavaScript compares objects by reference, not value.");
    public static readonly Diagnostic This_condition_will_always_return_true_since_this_0_is_always_defined = new(2801, "This condition will always return true since this '{0}' is always defined.");
    public static readonly Diagnostic This_condition_will_always_return_true_since_this_function_is_always_defined_Did_you_mean_to_call_it_instead = new(2774, "This condition will always return true since this function is always defined. Did you mean to call it instead?");
    public static readonly Diagnostic This_expression_is_always_nullish = new(2871, "This expression is always nullish.");
    public static readonly Diagnostic This_expression_is_not_callable_because_it_is_a_get_accessor_Did_you_mean_to_use_it_without = new(6234, "This expression is not callable because it is a 'get' accessor. Did you mean to use it without '()'?");
    public static readonly Diagnostic This_kind_of_expression_is_always_falsy = new(2873, "This kind of expression is always falsy.");
    public static readonly Diagnostic This_kind_of_expression_is_always_truthy = new(2872, "This kind of expression is always truthy.");
    public static readonly Diagnostic This_member_cannot_have_an_override_modifier_because_it_is_not_declared_in_the_base_class_0 = new(4113, "This member cannot have an 'override' modifier because it is not declared in the base class '{0}'.");
    public static readonly Diagnostic This_member_cannot_have_an_override_modifier_because_it_is_not_declared_in_the_base_class_0_Did_you_mean_1 = new(4117, "This member cannot have an 'override' modifier because it is not declared in the base class '{0}'. Did you mean '{1}'?");
    public static readonly Diagnostic This_member_cannot_have_an_override_modifier_because_its_containing_class_0_does_not_extend_another_class = new(4112, "This member cannot have an 'override' modifier because its containing class '{0}' does not extend another class.");
    public static readonly Diagnostic This_member_cannot_have_an_override_modifier_because_its_name_is_dynamic = new(4127, "This member cannot have an 'override' modifier because its name is dynamic.");
    public static readonly Diagnostic This_member_must_have_an_override_modifier_because_it_overrides_a_member_in_the_base_class_0 = new(4114, "This member must have an 'override' modifier because it overrides a member in the base class '{0}'.");
    public static readonly Diagnostic This_member_must_have_an_override_modifier_because_it_overrides_an_abstract_method_that_is_declared_in_the_base_class_0 = new(4116, "This member must have an 'override' modifier because it overrides an abstract method that is declared in the base class '{0}'.");
    public static readonly Diagnostic This_operation_can_be_simplified_This_shift_is_identical_to_0_1_2 = new(6807, "This operation can be simplified. This shift is identical to `{0} {1} {2}`.");
    public static readonly Diagnostic This_overload_signature_is_not_compatible_with_its_implementation_signature = new(2394, "This overload signature is not compatible with its implementation signature.");
    public static readonly Diagnostic This_parameter_is_not_allowed_with_use_strict_directive = new(1346, "This parameter is not allowed with 'use strict' directive.");
    public static readonly Diagnostic This_parameter_property_must_have_an_override_modifier_because_it_overrides_a_member_in_base_class_0 = new(4115, "This parameter property must have an 'override' modifier because it overrides a member in base class '{0}'.");
    public static readonly Diagnostic This_use_of_import_is_invalid_import_calls_can_be_written_but_they_must_have_parentheses_and_cannot_have_type_arguments = new(1326, "This use of 'import' is invalid. 'import()' calls can be written, but they must have parentheses and cannot have type arguments.");
    public static readonly Diagnostic Top_level_declarations_in_d_ts_files_must_start_with_either_a_declare_or_export_modifier = new(1046, "Top-level declarations in .d.ts files must start with either a 'declare' or 'export' modifier.");
    public static readonly Diagnostic Tuple_type_arguments_circularly_reference_themselves = new(4110, "Tuple type arguments circularly reference themselves.");
    public static readonly Diagnostic Type_0_does_not_satisfy_the_constraint_1 = new(2344, "Type '{0}' does not satisfy the constraint '{1}'.");
    public static readonly Diagnostic Type_0_does_not_satisfy_the_expected_type_1 = new(1360, "Type '{0}' does not satisfy the expected type '{1}'.");
    public static readonly Diagnostic Type_0_has_no_call_signatures = new(2757, "Type '{0}' has no call signatures.");
    public static readonly Diagnostic Type_0_has_no_construct_signatures = new(2761, "Type '{0}' has no construct signatures.");
    public static readonly Diagnostic Type_0_is_generic_and_can_only_be_indexed_for_reading = new(2862, "Type '{0}' is generic and can only be indexed for reading.");
    public static readonly Diagnostic Type_0_is_missing_the_following_properties_from_type_1_Colon_2 = new(2739, "Type '{0}' is missing the following properties from type '{1}': {2}");
    public static readonly Diagnostic Type_0_is_missing_the_following_properties_from_type_1_Colon_2_and_3_more = new(2740, "Type '{0}' is missing the following properties from type '{1}': {2}, and {3} more.");
    public static readonly Diagnostic Type_0_is_not_assignable_to_type_1_Two_different_types_with_this_name_exist_but_they_are_unrelated = new(2719, "Type '{0}' is not assignable to type '{1}'. Two different types with this name exist, but they are unrelated.");
    public static readonly Diagnostic Type_0_is_not_assignable_to_type_1_with_exactOptionalPropertyTypes_Colon_true_Consider_adding_undefined_to_the_type_of_the_target = new(2412, "Type '{0}' is not assignable to type '{1}' with 'exactOptionalPropertyTypes: true'. Consider adding 'undefined' to the type of the target.");
    public static readonly Diagnostic Type_0_is_not_comparable_to_type_1 = new(2678, "Type '{0}' is not comparable to type '{1}'.");
    public static readonly Diagnostic Type_0_may_represent_a_primitive_value_which_is_not_permitted_as_the_right_operand_of_the_in_operator = new(2638, "Type '{0}' may represent a primitive value, which is not permitted as the right operand of the 'in' operator.");
    public static readonly Diagnostic Type_alias_name_cannot_be_0 = new(2457, "Type alias name cannot be '{0}'.");
    public static readonly Diagnostic Type_annotation_cannot_appear_on_a_constructor_declaration = new(1093, "Type annotation cannot appear on a constructor declaration.");
    public static readonly Diagnostic Type_arguments_for_0_circularly_reference_themselves = new(4109, "Type arguments for '{0}' circularly reference themselves.");
    public static readonly Diagnostic Type_parameter_0_has_a_circular_default = new(2716, "Type parameter '{0}' has a circular default.");
    public static readonly Diagnostic Type_parameter_defaults_can_only_reference_previously_declared_type_parameters = new(2744, "Type parameter defaults can only reference previously declared type parameters.");
    public static readonly Diagnostic Type_parameter_name_cannot_be_0 = new(2368, "Type parameter name cannot be '{0}'.");
    public static readonly Diagnostic Type_parameter_list_cannot_be_empty = new(1098, "Type parameter list cannot be empty.");
    public static readonly Diagnostic Type_parameters_cannot_appear_on_a_constructor_declaration = new(1092, "Type parameters cannot appear on a constructor declaration.");
    public static readonly Diagnostic Unreachable_code_detected = new(7027, "Unreachable code detected.");
    public static readonly Diagnostic Untyped_function_calls_may_not_accept_type_arguments = new(2347, "Untyped function calls may not accept type arguments.");
    public static readonly Diagnostic Unused_label = new(7028, "Unused label.");
    public static readonly Diagnostic Unused_ts_expect_error_directive = new(2578, "Unused '@ts-expect-error' directive.");
    public static readonly Diagnostic Value_of_type_0_is_not_callable_Did_you_mean_to_include_new = new(2348, "Value of type '{0}' is not callable. Did you mean to include 'new'?");
    public static readonly Diagnostic Variable_0_implicitly_has_an_1_type = new(7005, "Variable '{0}' implicitly has an '{1}' type.");
    public static readonly Diagnostic Variable_0_implicitly_has_an_1_type_but_a_better_type_may_be_inferred_from_usage = new(7043, DiagnosticCategory.Suggestion, "Variable '{0}' implicitly has an '{1}' type, but a better type may be inferred from usage.");
    public static readonly Diagnostic Variable_0_implicitly_has_type_1_in_some_locations_where_its_type_cannot_be_determined = new(7034, "Variable '{0}' implicitly has type '{1}' in some locations where its type cannot be determined.");
    public static readonly Diagnostic Variable_0_is_used_before_being_assigned = new(2454, "Variable '{0}' is used before being assigned.");
    public static readonly Diagnostic Invalid_variance_annotation = new(2636, "Variance annotation '{0} {1}' on '{2}' is incompatible with its use in the declaration.");
    public static readonly Diagnostic Variance_annotations_are_only_supported_in_type_aliases_for_object_function_constructor_and_mapped_types = new(2637, "Variance annotations are only supported in type aliases for object, function, constructor, and mapped types.");
    public static readonly Diagnostic X_0_and_1_operations_cannot_be_mixed_without_parentheses = new(5076, "'{0}' and '{1}' operations cannot be mixed without parentheses.");
    public static readonly Diagnostic X_0_could_be_instantiated_with_an_arbitrary_type_which_could_be_unrelated_to_1 = new(5082, "'{0}' could be instantiated with an arbitrary type which could be unrelated to '{1}'.");
    public static readonly Diagnostic X_0_declarations_can_only_be_declared_inside_a_block = new(1156, "'{0}' declarations can only be declared inside a block.");
    public static readonly Diagnostic X_0_declarations_must_be_initialized = new(1155, "'{0}' declarations must be initialized.");
    public static readonly Diagnostic X_0_expected = new(1005, "'{0}' expected.");
    public static readonly Diagnostic X_0_implicitly_has_an_1_return_type_but_a_better_type_may_be_inferred_from_usage = new(7050, DiagnosticCategory.Suggestion, "'{0}' implicitly has an '{1}' return type, but a better type may be inferred from usage.");
    public static readonly Diagnostic X_0_index_type_1_is_not_assignable_to_2_index_type_3 = new(2413, "'{0}' index type '{1}' is not assignable to '{2}' index type '{3}'.");
    public static readonly Diagnostic X_0_is_assignable_to_the_constraint_of_type_1_but_1_could_be_instantiated_with_a_different_subtype_of_constraint_2 = new(5075, "'{0}' is assignable to the constraint of type '{1}', but '{1}' could be instantiated with a different subtype of constraint '{2}'.");
    public static readonly Diagnostic Implicit_conversion_of_a_symbol_to_a_string_will_fail_at_runtime_Consider_wrapping_this_expression_in_String = new(2731, "Implicit conversion of a 'symbol' to a 'string' will fail at runtime. Consider wrapping this expression in 'String(...)'.");
    public static readonly Diagnostic Assertions_require_every_name_in_the_call_target_to_be_declared_with_an_explicit_type_annotation = new(2775, "Assertions require every name in the call target to be declared with an explicit type annotation.");
    public static readonly Diagnostic Assertions_require_the_call_target_to_be_an_identifier_or_qualified_name = new(2776, "Assertions require the call target to be an identifier or qualified name.");
    public static readonly Diagnostic X_0_needs_an_explicit_type_annotation = new(2782, DiagnosticCategory.Message, "'{0}' needs an explicit type annotation.");
    public static readonly Diagnostic X_0_is_declared_here = new(2728, DiagnosticCategory.Message, "'{0}' is declared here.");
    public static readonly Diagnostic X_0_is_defined_as_a_property_in_class_1_but_is_overridden_here_in_2_as_an_accessor = new(2611, "'{0}' is defined as a property in class '{1}', but is overridden here in '{2}' as an accessor.");
    public static readonly Diagnostic X_0_is_defined_as_an_accessor_in_class_1_but_is_overridden_here_in_2_as_an_instance_property = new(2610, "'{0}' is defined as an accessor in class '{1}', but is overridden here in '{2}' as an instance property.");
    public static readonly Diagnostic X_0_modifier_already_seen = new(1030, "'{0}' modifier already seen.");
    public static readonly Diagnostic X_0_modifier_can_only_appear_on_a_type_parameter_of_a_class_interface_or_type_alias = new(1274, "'{0}' modifier can only appear on a type parameter of a class, interface or type alias");
    public static readonly Diagnostic X_0_modifier_can_only_appear_on_a_type_parameter_of_a_function_method_or_class = new(1277, "'{0}' modifier can only appear on a type parameter of a function, method or class");
    public static readonly Diagnostic X_0_modifier_cannot_appear_on_a_constructor_declaration = new(1089, "'{0}' modifier cannot appear on a constructor declaration.");
    public static readonly Diagnostic X_0_modifier_cannot_appear_on_a_module_or_namespace_element = new(1044, "'{0}' modifier cannot appear on a module or namespace element.");
    public static readonly Diagnostic X_0_modifier_cannot_appear_on_a_parameter = new(1090, "'{0}' modifier cannot appear on a parameter.");
    public static readonly Diagnostic X_0_modifier_cannot_appear_on_a_type_member = new(1070, "'{0}' modifier cannot appear on a type member.");
    public static readonly Diagnostic X_0_modifier_cannot_appear_on_a_type_parameter = new(1273, "'{0}' modifier cannot appear on a type parameter");
    public static readonly Diagnostic X_0_modifier_cannot_appear_on_an_index_signature = new(1071, "'{0}' modifier cannot appear on an index signature.");
    public static readonly Diagnostic X_0_modifier_cannot_appear_on_class_elements_of_this_kind = new(1031, "'{0}' modifier cannot appear on class elements of this kind.");
    public static readonly Diagnostic X_0_modifier_cannot_be_used_here = new(1042, "'{0}' modifier cannot be used here.");
    public static readonly Diagnostic X_0_modifier_cannot_be_used_in_an_ambient_context = new(1040, "'{0}' modifier cannot be used in an ambient context.");
    public static readonly Diagnostic X_0_modifier_cannot_be_used_with_1_modifier = new(1243, "'{0}' modifier cannot be used with '{1}' modifier.");
    public static readonly Diagnostic X_0_modifier_cannot_be_used_with_a_private_identifier = new(18019, "'{0}' modifier cannot be used with a private identifier.");
    public static readonly Diagnostic X_0_modifier_must_precede_1_modifier = new(1029, "'{0}' modifier must precede '{1}' modifier.");
    public static readonly Diagnostic X_0_only_refers_to_a_type_but_is_being_used_as_a_namespace_here = new(2702, "'{0}' only refers to a type, but is being used as a namespace here.");
    public static readonly Diagnostic X_0_only_refers_to_a_type_but_is_being_used_as_a_value_here = new(2693, "'{0}' only refers to a type, but is being used as a value here.");
    public static readonly Diagnostic X_0_only_refers_to_a_type_but_is_being_used_as_a_value_here_Did_you_mean_to_use_1_in_0 = new(2690, "'{0}' only refers to a type, but is being used as a value here. Did you mean to use '{1} in {0}'?");
    public static readonly Diagnostic X_0_only_refers_to_a_type_but_is_being_used_as_a_value_here_Do_you_need_to_change_your_target_library_Try_changing_the_lib_compiler_option_to_es2015_or_later = new(2585, "'{0}' only refers to a type, but is being used as a value here. Do you need to change your target library? Try changing the 'lib' compiler option to es2015 or later.");
    public static readonly Diagnostic X_0_refers_to_a_value_but_is_being_used_as_a_type_here_Did_you_mean_typeof_0 = new(2749, "'{0}' refers to a value, but is being used as a type here. Did you mean 'typeof {0}'?");
    public static readonly Diagnostic X_0_was_also_declared_here = new(6203, DiagnosticCategory.Message, "'{0}' was also declared here.");
    public static readonly Diagnostic X_0_which_lacks_return_type_annotation_implicitly_has_an_1_return_type = new(7010, "'{0}', which lacks return-type annotation, implicitly has an '{1}' return type.");
    public static readonly Diagnostic X_0_which_lacks_return_type_annotation_implicitly_has_an_1_yield_type = new(7055, "'{0}', which lacks return-type annotation, implicitly has an '{1}' yield type.");
    public static readonly Diagnostic X_abstract_modifier_can_only_appear_on_a_class_method_or_property_declaration = new(1242, "'abstract' modifier can only appear on a class, method, or property declaration.");
    public static readonly Diagnostic X_accessor_modifier_can_only_appear_on_a_property_declaration = new(1275, "'accessor' modifier can only appear on a property declaration.");
    public static readonly Diagnostic X_and_here = new(6204, DiagnosticCategory.Message, "and here.");
    public static readonly Diagnostic X_arguments_cannot_be_referenced_in_property_initializers_or_class_static_initialization_blocks = new(2815, "'arguments' cannot be referenced in property initializers or class static initialization blocks.");
    public static readonly Diagnostic X_constructor_cannot_be_used_as_a_parameter_property_name = new(2398, "'constructor' cannot be used as a parameter property name.");
    public static readonly Diagnostic X_export_modifier_cannot_be_applied_to_ambient_modules_and_module_augmentations_since_they_are_always_visible = new(2668, "'export' modifier cannot be applied to ambient modules and module augmentations since they are always visible.");
    public static readonly Diagnostic X_extends_clause_already_seen = new(1172, "'extends' clause already seen.");
    public static readonly Diagnostic X_extends_clause_must_precede_implements_clause = new(1173, "'extends' clause must precede 'implements' clause.");
    public static readonly Diagnostic X_for_await_loops_are_only_allowed_within_async_functions_and_at_the_top_levels_of_modules = new(1103, "'for await' loops are only allowed within async functions and at the top levels of modules.");
    public static readonly Diagnostic X_for_await_loops_cannot_be_used_inside_a_class_static_block = new(18038, "'for await' loops cannot be used inside a class static block.");
    public static readonly Diagnostic X_get_and_set_accessors_cannot_declare_this_parameters = new(2784, "'get' and 'set' accessors cannot declare 'this' parameters.");
    public static readonly Diagnostic X_implements_clause_already_seen = new(1175, "'implements' clause already seen.");
    public static readonly Diagnostic X_infer_declarations_are_only_permitted_in_the_extends_clause_of_a_conditional_type = new(1338, "'infer' declarations are only permitted in the 'extends' clause of a conditional type.");
    public static readonly Diagnostic X_let_is_not_allowed_to_be_used_as_a_name_in_let_or_const_declarations = new(2480, "'let' is not allowed to be used as a name in 'let' or 'const' declarations.");
    public static readonly Diagnostic X_new_expression_whose_target_lacks_a_construct_signature_implicitly_has_an_any_type = new(7009, "'new' expression, whose target lacks a construct signature, implicitly has an 'any' type.");
    public static readonly Diagnostic X_readonly_modifier_can_only_appear_on_a_property_declaration_or_index_signature = new(1024, "'readonly' modifier can only appear on a property declaration or index signature.");
    public static readonly Diagnostic X_readonly_type_modifier_is_only_permitted_on_array_and_tuple_literal_types = new(1354, "'readonly' type modifier is only permitted on array and tuple literal types.");
    public static readonly Diagnostic X_super_must_be_called_before_accessing_this_in_the_constructor_of_a_derived_class = new(17009, "'super' must be called before accessing 'this' in the constructor of a derived class.");
    public static readonly Diagnostic X_this_cannot_be_referenced_in_a_computed_property_name = new(2465, "'this' cannot be referenced in a computed property name.");
    public static readonly Diagnostic X_this_cannot_be_referenced_in_a_module_or_namespace_body = new(2331, "'this' cannot be referenced in a module or namespace body.");
    public static readonly Diagnostic X_this_cannot_be_referenced_in_current_location = new(2332, "'this' cannot be referenced in current location.");
    public static readonly Diagnostic X_this_implicitly_has_type_any_because_it_does_not_have_a_type_annotation = new(2683, "'this' implicitly has type 'any' because it does not have a type annotation.");
    public static readonly Diagnostic X_unique_symbol_types_are_not_allowed_here = new(1335, "'unique symbol' types are not allowed here.");
    public static readonly Diagnostic X_unique_symbol_types_are_only_allowed_on_variables_in_a_variable_statement = new(1334, "'unique symbol' types are only allowed on variables in a variable statement.");
    public static readonly Diagnostic X_unique_symbol_types_may_not_be_used_on_a_variable_declaration_with_a_binding_name = new(1333, "'unique symbol' types may not be used on a variable declaration with a binding name.");
    public static readonly Diagnostic X_use_strict_directive_cannot_be_used_with_non_simple_parameter_list = new(1347, "'use strict' directive cannot be used with non-simple parameter list.");
    public static readonly Diagnostic X_use_strict_directive_used_here = new(1349, "'use strict' directive used here.");
    public static readonly Diagnostic X_with_statements_are_not_allowed_in_an_async_function_block = new(1300, "'with' statements are not allowed in an async function block.");

    public static readonly Diagnostic IdentifierExpected = new(1003,
        "Identifier expected.");
    public static readonly Diagnostic TypeExpected = new(1110,
        "Type expected.");
    public static readonly Diagnostic PrivateFieldOutsideClass = new(1111,
        "Private field '{0}' must be declared in an enclosing class.");
    public static readonly Diagnostic YieldOutsideGenerator = new(1163,
        "A 'yield' expression is only allowed in a generator body.");
    public static readonly Diagnostic AwaitOutsideAsyncContext = new(1308,
        "'await' expressions are only allowed within async functions and at the top levels of modules.");
    public static readonly Diagnostic TopLevelAwaitInCommonJs = new(1309,
        "The current file is a CommonJS module and cannot use 'await' at the top level.");
    public static readonly Diagnostic TaggedTemplateInOptionalChain = new(1358,
        "Tagged template expressions are not permitted in an optional chain.");
    public static readonly Diagnostic AwaitInScript = new(1375,
        "'await' expressions are only allowed at the top level of a file when that file is a module, but this file has no imports or exports. Consider adding an empty 'export {}' to make this file a module.");
    public static readonly Diagnostic TopLevelAwaitOptions = new(1378,
        "Top-level 'await' expressions are only allowed when the 'module' option is set to 'es2022', 'esnext', 'system', 'node16', 'node18', 'node20', 'nodenext', or 'preserve', and the 'target' option is set to 'es2017' or higher.");
    public static readonly Diagnostic ForAwaitInScript = new(1431,
        "'for await' loops are only allowed at the top level of a file when that file is a module, but this file has no imports or exports. Consider adding an empty 'export {}' to make this file a module.");
    public static readonly Diagnostic TopLevelForAwaitOptions = new(1432,
        "Top-level 'for await' loops are only allowed when the 'module' option is set to 'es2022', 'esnext', 'system', 'node16', 'node18', 'node20', 'nodenext', or 'preserve', and the 'target' option is set to 'es2017' or higher.");
    public static readonly Diagnostic InvalidPrivateIdentifierContext = new(1451,
        "Private identifiers are only allowed in class bodies and may only be used as part of a class member declaration, property access, or on the left-hand-side of an 'in' expression");
    public static readonly Diagnostic ModifierOnUsing = new(1491,
        "'{0}' modifier cannot appear on a 'using' declaration.");
    public static readonly Diagnostic BindingPatternInUsingDeclaration = new(1492,
        "'{0}' declarations may not have binding patterns.");
    public static readonly Diagnostic UsingInForIn = new(1493,
        "The left-hand side of a 'for...in' statement cannot be a 'using' declaration.");
    public static readonly Diagnostic AwaitUsingInForIn = new(1494,
        "The left-hand side of a 'for...in' statement cannot be an 'await using' declaration.");
    public static readonly Diagnostic ModifierOnAwaitUsing = new(1495,
        "'{0}' modifier cannot appear on an 'await using' declaration.");
    public static readonly Diagnostic AmbientUsing = new(1545,
        "'using' declarations are not allowed in ambient contexts.");
    public static readonly Diagnostic AmbientAwaitUsing = new(1546,
        "'await using' declarations are not allowed in ambient contexts.");
    public static readonly Diagnostic UsingInCaseClause = new(1547,
        "'using' declarations are not allowed in 'case' or 'default' clauses unless contained within a block.");
    public static readonly Diagnostic AwaitUsingInCaseClause = new(1548,
        "'await using' declarations are not allowed in 'case' or 'default' clauses unless contained within a block.");
    public static readonly Diagnostic InitializerReferencesConstructorLocal = new(2301,
        "Initializer of instance member variable '{0}' cannot reference identifier '{1}' declared in the constructor.");
    public static readonly Diagnostic YieldInParameterInitializer = new(2523,
        "'yield' expressions cannot be used in a parameter initializer.");
    public static readonly Diagnostic AwaitInParameterInitializer = new(2524,
        "'await' expressions cannot be used in a parameter initializer.");
    public static readonly Diagnostic The_containing_function_or_module_body_is_too_large_for_control_flow_analysis = new(2563,
        "The containing function or module body is too large for control flow analysis.");
    public static readonly Diagnostic ObjectClassNameCollision = new(2725,
        "Class name cannot be 'Object' when targeting ES5 and above with module {0}.");
    public static readonly Diagnostic BigIntRequiresES2020 = new(2737,
        "BigInt literals are not available when targeting lower than ES2020.");
    public static readonly Diagnostic ReflectCollision = new(2818,
        "Duplicate identifier '{0}'. Compiler reserves name '{1}' when emitting 'super' references in static initializers.");
    public static readonly Diagnostic MemberTypeReferencesConstructorLocal = new(2844,
        "Type of instance member variable '{0}' cannot reference identifier '{1}' declared in the constructor.");
    public static readonly Diagnostic InvalidUsingInitializer = new(2850,
        "The initializer of a 'using' declaration must be either an object with a '[Symbol.dispose]()' method, or be 'null' or 'undefined'.");
    public static readonly Diagnostic InvalidAwaitUsingInitializer = new(2851,
        "The initializer of an 'await using' declaration must be either an object with a '[Symbol.asyncDispose]()' or '[Symbol.dispose]()' method, or be 'null' or 'undefined'.");
    public static readonly Diagnostic AwaitUsingOutsideAsyncContext = new(2852,
        "'await using' statements are only allowed within async functions and at the top levels of modules.");
    public static readonly Diagnostic AwaitUsingInScript = new(2853,
        "'await using' statements are only allowed at the top level of a file when that file is a module, but this file has no imports or exports. Consider adding an empty 'export {}' to make this file a module.");
    public static readonly Diagnostic TopLevelAwaitUsingOptions = new(2854,
        "Top-level 'await using' statements are only allowed when the 'module' option is set to 'es2022', 'esnext', 'system', 'node16', 'node18', 'node20', 'nodenext', or 'preserve', and the 'target' option is set to 'es2017' or higher.");
    public static readonly Diagnostic The_left_hand_side_of_an_instanceof_expression_must_be_assignable_to_the_first_argument_of_the_right_hand_side_s_Symbol_hasInstance_method = new(2860,
        "The left-hand side of an 'instanceof' expression must be assignable to the first argument of the right-hand side's '[Symbol.hasInstance]' method.");
    public static readonly Diagnostic An_object_s_Symbol_hasInstance_method_must_return_a_boolean_value_for_it_to_be_used_on_the_right_hand_side_of_an_instanceof_expression = new(2861,
        "An object's '[Symbol.hasInstance]' method must return a boolean value for it to be used on the right-hand side of an 'instanceof' expression.");
    public static readonly Diagnostic X_0_is_declared_but_its_value_is_never_read = new(6133,
        "'{0}' is declared but its value is never read.");
    public static readonly Diagnostic Property_0_is_declared_but_its_value_is_never_read = new(6138,
        "Property '{0}' is declared but its value is never read.");
    public static readonly Diagnostic All_imports_in_import_declaration_are_unused = new(6192,
        "All imports in import declaration are unused.");
    public static readonly Diagnostic X_0_is_declared_but_never_used = new(6196,
        "'{0}' is declared but never used.");
    public static readonly Diagnostic All_destructured_elements_are_unused = new(6198,
        "All destructured elements are unused.");
    public static readonly Diagnostic All_variables_are_unused = new(6199,
        "All variables are unused.");
    public static readonly Diagnostic All_type_parameters_are_unused = new(6205,
        "All type parameters are unused.");
    public static readonly Diagnostic ReservedAngleBracketAssertion = new(7059,
        "This syntax is reserved in files with the .mts or .cts extension. Use an `as` expression instead.");
    public static readonly Diagnostic ReservedGenericArrow = new(7060,
        "This syntax is reserved in files with the .mts or .cts extension. Add a trailing comma or explicit constraint.");
    public static readonly Diagnostic JsDocTypeOutsideComment = new(8020,
        "JSDoc types can only be used inside documentation comments.");
    public static readonly Diagnostic InvalidNewTargetContext = new(17013,
        "Meta-property '{0}' is only allowed in the body of a function declaration, function expression, or constructor.");
    public static readonly Diagnostic InvalidTypeSuffix = new(17019,
        "'{0}' at the end of a type is not valid TypeScript syntax. Did you mean to write '{1}'?");
    public static readonly Diagnostic InvalidTypePrefix = new(17020,
        "'{0}' at the start of a type is not valid TypeScript syntax. Did you mean to write '{1}'?");
    public static readonly Diagnostic AwaitInStaticBlock = new(18037,
        "'await' expression cannot be used inside a class static block.");
    public static readonly Diagnostic AwaitUsingInStaticBlock = new(18054,
        "'await using' statements cannot be used inside a class static block.");
    public static readonly Diagnostic SuggestAwaitUsing = new(18116,
        "This initializer has a '[Symbol.asyncDispose]()' method. Did you mean to use 'await using'?");
}
