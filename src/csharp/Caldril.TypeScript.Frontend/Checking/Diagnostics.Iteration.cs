// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/diagnostics/diagnostics_generated.go:
// the messages the iteration-types resolver, the generator checks and the async function return
// rules report, with upstream's codes and wording.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. A partial of Diagnostic, so that the messages of this stream merge
// beside those other streams add to Diagnostics.cs.

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Diagnostic
{
    public static readonly Diagnostic An_iterator_must_have_a_next_method = new(2489, "An iterator must have a 'next()' method.");
    public static readonly Diagnostic The_0_property_of_an_iterator_must_be_a_method = new(2767, "The '{0}' property of an iterator must be a method.");
    public static readonly Diagnostic The_type_returned_by_the_0_method_of_an_iterator_must_have_a_value_property = new(2490, "The type returned by the '{0}()' method of an iterator must have a 'value' property.");
    public static readonly Diagnostic An_async_iterator_must_have_a_next_method = new(2519, "An async iterator must have a 'next()' method.");
    public static readonly Diagnostic The_0_property_of_an_async_iterator_must_be_a_method = new(2768, "The '{0}' property of an async iterator must be a method.");
    public static readonly Diagnostic The_type_returned_by_the_0_method_of_an_async_iterator_must_be_a_promise_for_a_type_with_a_value_property = new(2547, "The type returned by the '{0}()' method of an async iterator must be a promise for a type with a 'value' property.");
    public static readonly Diagnostic Type_of_await_operand_must_either_be_a_valid_promise_or_must_not_contain_a_callable_then_member = new(1320, "Type of 'await' operand must either be a valid promise or must not contain a callable 'then' member.");
    public static readonly Diagnostic Cannot_iterate_value_because_the_next_method_of_its_iterator_expects_type_1_but_for_of_will_always_send_0 = new(2763, "Cannot iterate value because the 'next' method of its iterator expects type '{1}', but for-of will always send '{0}'.");
    public static readonly Diagnostic Cannot_iterate_value_because_the_next_method_of_its_iterator_expects_type_1_but_array_spread_will_always_send_0 = new(2764, "Cannot iterate value because the 'next' method of its iterator expects type '{1}', but array spread will always send '{0}'.");
    public static readonly Diagnostic Cannot_iterate_value_because_the_next_method_of_its_iterator_expects_type_1_but_array_destructuring_will_always_send_0 = new(2765, "Cannot iterate value because the 'next' method of its iterator expects type '{1}', but array destructuring will always send '{0}'.");
    public static readonly Diagnostic Cannot_delegate_iteration_to_value_because_the_next_method_of_its_iterator_expects_type_1_but_the_containing_generator_will_always_send_0 = new(2766, "Cannot delegate iteration to value because the 'next' method of its iterator expects type '{1}', but the containing generator will always send '{0}'.");
    public static readonly Diagnostic Type_0_must_have_a_Symbol_asyncIterator_method_that_returns_an_async_iterator = new(2504, "Type '{0}' must have a '[Symbol.asyncIterator]()' method that returns an async iterator.");
    public static readonly Diagnostic Type_0_must_have_a_Symbol_iterator_method_that_returns_an_iterator = new(2488, "Type '{0}' must have a '[Symbol.iterator]()' method that returns an iterator.");
    public static readonly Diagnostic Type_0_can_only_be_iterated_through_when_using_the_downlevelIteration_flag_or_with_a_target_of_es2015_or_higher = new(2802, "Type '{0}' can only be iterated through when using the '--downlevelIteration' flag or with a '--target' of 'es2015' or higher.");
    public static readonly Diagnostic Type_0_is_not_an_array_type_or_a_string_type = new(2495, "Type '{0}' is not an array type or a string type.");
    public static readonly Diagnostic Type_is_referenced_directly_or_indirectly_in_the_fulfillment_callback_of_its_own_then_method = new(1062, "Type is referenced directly or indirectly in the fulfillment callback of its own 'then' method.");
    public static readonly Diagnostic A_promise_must_have_a_then_method = new(1059, "A promise must have a 'then' method.");
    public static readonly Diagnostic The_first_parameter_of_the_then_method_of_a_promise_must_be_a_callback = new(1060, "The first parameter of the 'then' method of a promise must be a callback.");
    public static readonly Diagnostic The_return_type_of_an_async_function_must_either_be_a_valid_promise_or_must_not_contain_a_callable_then_member = new(1058, "The return type of an async function must either be a valid promise or must not contain a callable 'then' member.");
    public static readonly Diagnostic An_async_function_or_method_must_return_a_Promise_Make_sure_you_have_a_declaration_for_Promise_or_include_ES2015_in_your_lib_option = new(2697, "An async function or method must return a 'Promise'. Make sure you have a declaration for 'Promise' or include 'ES2015' in your '--lib' option.");
    public static readonly Diagnostic An_async_function_or_method_in_ES5_requires_the_Promise_constructor_Make_sure_you_have_a_declaration_for_the_Promise_constructor_or_include_ES2015_in_your_lib_option = new(2705, "An async function or method in ES5 requires the 'Promise' constructor.  Make sure you have a declaration for the 'Promise' constructor or include 'ES2015' in your '--lib' option.");
    public static readonly Diagnostic Type_of_iterated_elements_of_a_yield_Asterisk_operand_must_either_be_a_valid_promise_or_must_not_contain_a_callable_then_member = new(1322, "Type of iterated elements of a 'yield*' operand must either be a valid promise or must not contain a callable 'then' member.");
    public static readonly Diagnostic Type_of_yield_operand_in_an_async_generator_must_either_be_a_valid_promise_or_must_not_contain_a_callable_then_member = new(1321, "Type of 'yield' operand in an async generator must either be a valid promise or must not contain a callable 'then' member.");
    public static readonly Diagnostic X_yield_expression_implicitly_results_in_an_any_type_because_its_containing_generator_lacks_a_return_type_annotation = new(7057, "'yield' expression implicitly results in an 'any' type because its containing generator lacks a return-type annotation.");
}
