// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/diagnostics/diagnostics_generated.go.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Additional messages used by the binder.

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Diagnostic
{
    public static readonly Diagnostic Invalid_use_of_0_in_strict_mode = new(1100, "Invalid use of '{0}' in strict mode.");
    public static readonly Diagnostic X_with_statements_are_not_allowed_in_strict_mode = new(1101, "'with' statements are not allowed in strict mode.");
    public static readonly Diagnostic X_delete_cannot_be_called_on_an_identifier_in_strict_mode = new(1102, "'delete' cannot be called on an identifier in strict mode.");
    public static readonly Diagnostic Invalid_use_of_0_in_class_strict_mode = new(1210,
        "Code contained in a class is evaluated in JavaScript's strict mode which does not allow this use of '{0}'. For more information, see https://developer.mozilla.org/en-US/docs/Web/JavaScript/Reference/Strict_mode.");
    public static readonly Diagnostic Identifier_expected_0_is_a_reserved_word_in_strict_mode =
        new(1212, "Identifier expected. '{0}' is a reserved word in strict mode.");
    public static readonly Diagnostic Identifier_expected_0_is_a_reserved_word_in_strict_mode_Modules_are_automatically_in_strict_mode =
        new(1214, "Identifier expected. '{0}' is a reserved word in strict mode. Modules are automatically in strict mode.");
    public static readonly Diagnostic Invalid_use_of_0_Modules_are_automatically_in_strict_mode = new(1215, "Invalid use of '{0}'. Modules are automatically in strict mode.");
    public static readonly Diagnostic Identifier_expected_0_is_a_reserved_word_at_the_top_level_of_a_module =
        new(1262, "Identifier expected. '{0}' is a reserved word at the top-level of a module.");
    public static readonly Diagnostic A_label_is_not_allowed_here = new(1344, "A label is not allowed here.");
    public static readonly Diagnostic Identifier_expected_0_is_a_reserved_word_that_cannot_be_used_here =
        new(1359, "Identifier expected. '{0}' is a reserved word that cannot be used here.");
    public static readonly Diagnostic The_first_export_default_is_here = new(2752, "The first export default is here.");
    public static readonly Diagnostic Another_export_default_is_here = new(2753, "Another export default is here.");
    public static readonly Diagnostic X_constructor_is_a_reserved_word = new(18012, "'#constructor' is a reserved word.");
}
