// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/diagnostics/diagnostics_generated.go:
// the messages module resolution and the profile's import checks report, with upstream's codes
// and wording.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#.

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Diagnostic
{
    public static readonly Diagnostic AmbientExportAssignmentExpression = new(2714,
        "The expression of an export assignment must be an identifier or qualified name in an ambient context.");
    public static readonly Diagnostic CannotImportTypeDeclarationFiles = new(6137,
        "Cannot import type declaration files. Consider importing '{0}' instead of '{1}'.");
    public static readonly Diagnostic VerbatimCommonJsSyntax = new(1286,
        "ECMAScript imports and exports cannot be written in a CommonJS file under 'verbatimModuleSyntax'.");
    public static readonly Diagnostic VerbatimCommonJsPackageSyntax = new(1295,
        "ECMAScript imports and exports cannot be written in a CommonJS file under 'verbatimModuleSyntax'. Adjust the 'type' field in the nearest 'package.json' to make this file an ECMAScript module, or adjust your 'verbatimModuleSyntax', 'module', and 'moduleResolution' settings in TypeScript.");
    public static readonly Diagnostic DynamicImportModule = new(1323,
        "Dynamic imports are only supported when the '--module' flag is set to 'es2020', 'es2022', 'esnext', 'commonjs', 'amd', 'system', 'umd', 'node16', 'node18', 'node20', or 'nodenext'.");
    public static readonly Diagnostic DynamicImportOptionsModule = new(1324,
        "Dynamic imports only support a second argument when the '--module' option is set to 'esnext', 'node16', 'node18', 'node20', 'nodenext', or 'preserve'.");
    public static readonly Diagnostic ImportEqualsEsm = new(1471,
        "Module '{0}' cannot be imported using this construct. The specifier only resolves to an ES module, which cannot be imported with 'require'. Use an ECMAScript import instead.");
    public static readonly Diagnostic SynchronousImportEsm = new(1479,
        "The current file is a CommonJS module whose imports will produce 'require' calls; however, the referenced file is an ECMAScript module and cannot be imported with 'require'. Consider writing a dynamic 'import(\"{0}\")' call instead.");
    public static readonly Diagnostic TypeOnlyImportEsm = new(1541,
        "Type-only import of an ECMAScript module from a CommonJS module must have a 'resolution-mode' attribute.");
    public static readonly Diagnostic ImportTypeEsm = new(1542,
        "Type import of an ECMAScript module from a CommonJS module must have a 'resolution-mode' attribute.");
    public static readonly Diagnostic MissingImportExtension = new(2834,
        "Relative import paths need explicit file extensions in ECMAScript imports when '--moduleResolution' is 'node16' or 'nodenext'. Consider adding an extension to the import path.");
    public static readonly Diagnostic SuggestImportExtension = new(2835,
        "Relative import paths need explicit file extensions in ECMAScript imports when '--moduleResolution' is 'node16' or 'nodenext'. Did you mean '{0}'?");
    public static readonly Diagnostic MissingJsonImportAttribute = new(1543,
        "Importing a JSON file into an ECMAScript module requires a 'type: \"json\"' import attribute when 'module' is set to '{0}'.");
    public static readonly Diagnostic NamedJsonImport = new(1544,
        "Named imports from a JSON file into an ECMAScript module are not allowed when 'module' is set to '{0}'.");
    public static readonly Diagnostic UnresolvedJsonModule = new(2732,
        "Cannot find module '{0}'. Consider using '--resolveJsonModule' to import module with '.json' extension.");
    public static readonly Diagnostic DeferredImportModule = new(18060,
        "Deferred imports are only supported when the '--module' flag is set to 'esnext' or 'preserve'.");
    public static readonly Diagnostic SourcePhaseImportModule = new(18113,
        "Source phase imports are only supported when the '--module' option is set to 'esnext', 'nodenext', or 'preserve'.");
    public static readonly Diagnostic OptionalSourcePhaseImport = new(18114,
        "Optional chaining cannot be used with 'import.source'.");
    public static readonly Diagnostic Circular_definition_of_import_alias_0 = new(2303, "Circular definition of import alias '{0}'.");
    public static readonly Diagnostic An_export_assignment_cannot_be_used_in_a_module_with_other_exported_elements = new(2309, "An export assignment cannot be used in a module with other exported elements.");
    public static readonly Diagnostic Cannot_redeclare_exported_variable_0 = new(2323, "Cannot redeclare exported variable '{0}'.");
    public static readonly Diagnostic Module_0_is_hidden_by_a_local_declaration_with_the_same_name = new(2437, "Module '{0}' is hidden by a local declaration with the same name.");
    public static readonly Diagnostic Import_name_cannot_be_0 = new(2438, "Import name cannot be '{0}'.");
    public static readonly Diagnostic Import_declaration_conflicts_with_local_declaration_of_0 = new(2440, "Import declaration conflicts with local declaration of '{0}'.");
    public static readonly Diagnostic Export_declaration_conflicts_with_exported_declaration_of_0 = new(2484, "Export declaration conflicts with exported declaration of '{0}'.");
    public static readonly Diagnostic Module_0_uses_export_and_cannot_be_used_with_export_Asterisk = new(2498, "Module '{0}' uses 'export =' and cannot be used with 'export *'.");
    public static readonly Diagnostic Module_0_has_no_default_export = new(1192, "Module '{0}' has no default export.");
    public static readonly Diagnostic Module_0_has_no_default_export_Did_you_mean_to_use_import_1_from_0_instead = new(2613, "Module '{0}' has no default export. Did you mean to use 'import { {1} } from {0}' instead?");
    public static readonly Diagnostic Module_0_has_no_exported_member_1 = new(2305, "Module '{0}' has no exported member '{1}'.");
    public static readonly Diagnostic Module_0_has_no_exported_member_1_Did_you_mean_to_use_import_1_from_0_instead = new(2614, "Module '{0}' has no exported member '{1}'. Did you mean to use 'import {1} from {0}' instead?");
    public static readonly Diagnostic Module_0_declares_1_locally_but_it_is_not_exported = new(2459, "Module '{0}' declares '{1}' locally, but it is not exported.");
    public static readonly Diagnostic Module_0_declares_1_locally_but_it_is_exported_as_2 = new(2460, "Module '{0}' declares '{1}' locally, but it is exported as '{2}'.");
    public static readonly Diagnostic Module_0_has_already_exported_a_member_named_1_Consider_explicitly_re_exporting_to_resolve_the_ambiguity = new(2308, "Module {0} has already exported a member named '{1}'. Consider explicitly re-exporting to resolve the ambiguity.");
    public static readonly Diagnostic Argument_of_dynamic_import_cannot_be_spread_element = new(1325, "Argument of dynamic import cannot be spread element.");
    public static readonly Diagnostic Module_0_does_not_refer_to_a_value_but_is_used_as_a_value_here = new(1339, "Module '{0}' does not refer to a value, but is used as a value here.");
    public static readonly Diagnostic Module_0_does_not_refer_to_a_type_but_is_used_as_a_type_here_Did_you_mean_typeof_import_0 = new(1340, "Module '{0}' does not refer to a type, but is used as a type here. Did you mean 'typeof import('{0}')'?");
    public static readonly Diagnostic Dynamic_imports_can_only_accept_a_module_specifier_and_an_optional_set_of_attributes_as_arguments = new(1450, "Dynamic imports can only accept a module specifier and an optional set of attributes as arguments");
    public static readonly Diagnostic File_0_is_not_a_module = new(2306, "File '{0}' is not a module.");
    public static readonly Diagnostic MissingJsxOption = new(6142, "Module '{0}' was resolved to '{1}', but '--jsx' is not set.");
    public static readonly Diagnostic MissingArbitraryExtensionOption = new(6263, "Module '{0}' was resolved to '{1}', but '--allowArbitraryExtensions' is not set.");
    public static readonly Diagnostic MissingSideEffectImport = new(2882, "Cannot find module or type declarations for side-effect import of '{0}'.");
    public static readonly Diagnostic Cannot_find_module_0_or_its_corresponding_type_declarations = new(2307, "Cannot find module '{0}' or its corresponding type declarations.");
    public static readonly Diagnostic A_dynamic_import_call_returns_a_Promise_Make_sure_you_have_a_declaration_for_Promise_or_include_ES2015_in_your_lib_option = new(2711, "A dynamic import call returns a 'Promise'. Make sure you have a declaration for 'Promise' or include 'ES2015' in your '--lib' option.");
    public static readonly Diagnostic A_dynamic_import_call_in_ES5_requires_the_Promise_constructor_Make_sure_you_have_a_declaration_for_the_Promise_constructor_or_include_ES2015_in_your_lib_option = new(2712, "A dynamic import call in ES5 requires the 'Promise' constructor.  Make sure you have a declaration for the 'Promise' constructor or include 'ES2015' in your '--lib' option.");
    public static readonly Diagnostic Dynamic_import_s_specifier_must_be_of_type_string_but_here_has_type_0 = new(7036, "Dynamic import's specifier must be of type 'string', but here has type '{0}'.");
    public static readonly Diagnostic InvalidMetaProperty = new(17012, "'{0}' is not a valid meta-property for keyword '{1}'. Did you mean '{2}'?");
    public static readonly Diagnostic ImportMetaModuleKind = new(1343, "The 'import.meta' meta-property is only allowed when the '--module' option is 'es2020', 'es2022', 'esnext', 'system', 'node16', 'node18', 'node20', or 'nodenext'.");
    public static readonly Diagnostic CommonJsImportMeta = new(1470, "The 'import.meta' meta-property is not allowed in files which will build into CommonJS output.");
    public static readonly Diagnostic X_0_is_not_a_valid_meta_property_for_keyword_import_Did_you_mean_meta_defer_or_source = new(18061, "'{0}' is not a valid meta-property for keyword 'import'. Did you mean 'meta', 'defer', or 'source'?");
    public static readonly Diagnostic Import_attribute_values_must_be_string_literal_expressions = new(2858, "Import attribute values must be string literal expressions.");
    public static readonly Diagnostic Import_assertions_have_been_replaced_by_import_attributes_Use_with_instead_of_assert = new(2880, "Import assertions have been replaced by import attributes. Use 'with' instead of 'assert'.");
    public static readonly Diagnostic Trailing_comma_not_allowed = new(1009, "Trailing comma not allowed.");
    public static readonly Diagnostic Type_argument_list_cannot_be_empty = new(1099, "Type argument list cannot be empty.");
    public static readonly Diagnostic Type_0_has_no_signatures_for_which_the_type_argument_list_is_applicable = new(2635, "Type '{0}' has no signatures for which the type argument list is applicable.");
    public static readonly Diagnostic The_right_hand_side_of_an_instanceof_expression_must_not_be_an_instantiation_expression = new(2848, "The right-hand side of an 'instanceof' expression must not be an instantiation expression.");

    public static readonly Diagnostic SelfReference = new(1006,
        "A file cannot have a reference to itself.");
    public static readonly Diagnostic ImportAssignmentInEsm = new(1202,
        "Import assignment cannot be used when targeting ECMAScript modules. Consider using 'import * as ns from \"mod\"', 'import {a} from \"mod\"', 'import d from \"mod\"', or another module format instead.");
    public static readonly Diagnostic ExportAssignmentInEsm = new(1203,
        "Export assignment cannot be used when targeting ECMAScript modules. Consider using 'export default' or another module format instead.");
    public static readonly Diagnostic IsolatedTypeExport = new(1205,
        "Re-exporting a type when '{0}' is enabled requires using 'export type'.");
    public static readonly Diagnostic ReservedEsModuleMarker = new(1216,
        "Identifier expected. '__esModule' is reserved as an exported marker when transforming ECMAScript modules.");
    public static readonly Diagnostic ExportAssignmentInSystem = new(1218,
        "Export assignment is not supported when '--module' flag is 'system'.");
    public static readonly Diagnostic IsolatedExportImport = new(1269,
        "Cannot use 'export import' on a type or type-only namespace when '{0}' is enabled.");
    public static readonly Diagnostic VerbatimCommonJsExportError = new(1287,
        "A top-level 'export' modifier cannot be used on value declarations in a CommonJS module when 'verbatimModuleSyntax' is enabled.");
    public static readonly Diagnostic VerbatimInternalAlias = new(1288,
        "An import alias cannot resolve to a type or type-only declaration when 'verbatimModuleSyntax' is enabled.");
    public static readonly Diagnostic PreserveCommonJsSyntax = new(1293,
        "ECMAScript module syntax is not allowed in a CommonJS module when 'module' is set to 'preserve'.");
    public static readonly Diagnostic Value_from_import_type = new(1361,
        "'{0}' cannot be used as a value because it was imported using 'import type'.");
    public static readonly Diagnostic Value_from_export_type = new(1362,
        "'{0}' cannot be used as a value because it was exported using 'export type'.");
    public static readonly Diagnostic CombinedTypeOnlyImport = new(1363,
        "A type-only import can specify a default import or named bindings, but not both.");
    public static readonly Diagnostic Type_only_import_here = new(1376,
        "'{0}' was imported here.");
    public static readonly Diagnostic Type_only_export_here = new(1377,
        "'{0}' was exported here.");
    public static readonly Diagnostic Import_alias_from_export_type = new(1379,
        "An import alias cannot reference a declaration that was exported using 'export type'.");
    public static readonly Diagnostic Import_alias_from_import_type = new(1380,
        "An import alias cannot reference a declaration that was imported using 'import type'.");
    public static readonly Diagnostic IsolatedTypeOnlyExport = new(1448,
        "'{0}' resolves to a type-only declaration and must be re-exported using a type-only re-export when '{1}' is enabled.");
    public static readonly Diagnostic InvalidResolutionMode = new(1453,
        "`resolution-mode` should be either `require` or `import`.");
    public static readonly Diagnostic ResolutionModeRequiresTypeOnlyImport = new(1454,
        "`resolution-mode` can only be set for type-only imports.");
    public static readonly Diagnostic ImportDeclarationNotAtTopLevel = new(1473,
        "An import declaration can only be used at the top level of a module.");
    public static readonly Diagnostic ExportDeclarationNotAtTopLevel = new(1474,
        "An export declaration can only be used at the top level of a module.");
    public static readonly Diagnostic VerbatimTypeImport = new(1484,
        "'{0}' is a type and must be imported using a type-only import when 'verbatimModuleSyntax' is enabled.");
    public static readonly Diagnostic VerbatimTypeOnlyImport = new(1485,
        "'{0}' resolves to a type-only declaration and must be imported using a type-only import when 'verbatimModuleSyntax' is enabled.");
    public static readonly Diagnostic ImportAttributesOnAugmentation = new(1551,
        "Import attributes are not allowed on a module augmentation.");
    public static readonly Diagnostic ImportAttributesRequirePropertySignatures = new(1552,
        "An import attributes type may only contain property signatures.");
    public static readonly Diagnostic MissingImportAttributeType = new(1553,
        "An import attributes property must have a type annotation.");
    public static readonly Diagnostic InvalidImportAttributeName = new(1554,
        "An import attributes property must have a string literal or identifier name.");
    public static readonly Diagnostic InvalidImportAttributeType = new(1555,
        "An import attributes property must have a string literal type annotation.");
    public static readonly Diagnostic OptionalImportAttribute = new(1556,
        "An import attributes property cannot be optional.");
    public static readonly Diagnostic InvalidImportAttributeKey = new(1557,
        "'{0}' is not a valid key for an import attributes type.");
    public static readonly Diagnostic ReadonlyImportAttribute = new(1558,
        "An import attributes property cannot have a 'readonly' modifier.");
    public static readonly Diagnostic TypeModifierOnTypeOnlyImport = new(2206,
        "The 'type' modifier cannot be used on a named import when 'import type' is used on its import statement.");
    public static readonly Diagnostic TypeModifierOnTypeOnlyExport = new(2207,
        "The 'type' modifier cannot be used on a named export when 'export type' is used on its export statement.");
    public static readonly Diagnostic ModuleNameCollision = new(2441,
        "Duplicate identifier '{0}'. Compiler reserves name '{1}' in top level scope of a module.");
    public static readonly Diagnostic MissingModuleAugmentation = new(2664,
        "Invalid module name in augmentation, module '{0}' cannot be found.");
    public static readonly Diagnostic UntypedModuleAugmentation = new(2665,
        "Invalid module name in augmentation. Module '{0}' resolves to an untyped module at '{1}', which cannot be augmented.");
    public static readonly Diagnostic ExportInModuleAugmentation = new(2666,
        "Exports and export assignments are not permitted in module augmentations.");
    public static readonly Diagnostic ImportInModuleAugmentation = new(2667,
        "Imports are not permitted in module augmentations. Consider moving them to the enclosing external module.");
    public static readonly Diagnostic NonModuleAugmentation = new(2671,
        "Cannot augment module '{0}' because it resolves to a non-module entity.");
    public static readonly Diagnostic Umd_global_in_module = new(2686,
        "'{0}' refers to a UMD global, but the current file is a module. Consider adding an import instead.");
    public static readonly Diagnostic MissingReferencedTypes = new(2688,
        "Cannot find type definition file for '{0}'.");
    public static readonly Diagnostic ImportAttributesModuleKind = new(2823,
        "Import attributes are only supported when the '--module' option is set to 'esnext', 'node18', 'node20', 'nodenext', or 'preserve'.");
    public static readonly Diagnostic ImportDeclarationFileAsValue = new(2846,
        "A declaration file cannot be imported without 'import type'. Did you mean to import an implementation file '{0}' instead?");
    public static readonly Diagnostic ImportAttributesInCommonJs = new(2856,
        "Import attributes are not allowed on statements that compile to CommonJS 'require' calls.");
    public static readonly Diagnostic LocalValueImportConflict = new(2865,
        "Import '{0}' conflicts with local value, so must be declared with a type-only import when 'isolatedModules' is enabled.");
    public static readonly Diagnostic GlobalValueImportConflict = new(2866,
        "Import '{0}' conflicts with global value used in this file, so must be declared with a type-only import when 'isolatedModules' is enabled.");
    public static readonly Diagnostic ImportTypeScriptExtension = new(5097,
        "An import path can only end with a '{0}' extension when 'allowImportingTsExtensions' is enabled.");
    public static readonly Diagnostic NetworkReference = new(5116,
        "Network path '{0}' is not supported.");
    public static readonly Diagnostic MissingReferencedFile = new(6053,
        "File '{0}' not found.");
    public static readonly Diagnostic BadReferenceExtension = new(6054,
        "File '{0}' has an unsupported extension. The only supported extensions are {1}.");
    public static readonly Diagnostic UnresolvedReference = new(6231,
        "Could not resolve the path '{0}' with the extensions: {1}.");
    public static readonly Diagnostic JavaScriptReference = new(6504,
        "File '{0}' is a JavaScript file. Did you mean to enable the 'allowJs' option?");
    public static readonly Diagnostic MissingModuleDeclarationFile = new(7016,
        "Could not find a declaration file for module '{0}'. '{1}' implicitly has an 'any' type.");
    public static readonly Diagnostic StringLiteralModuleNameTarget = new(18057,
        "String literal import and export names are not supported when the '--module' flag is set to 'es2015' or 'es2020'.");
    public static readonly Diagnostic Default_imports_are_not_allowed_in_a_deferred_import = new(18058,
        "Default imports are not allowed in a deferred import.");
    public static readonly Diagnostic Named_imports_are_not_allowed_in_a_deferred_import = new(18059,
        "Named imports are not allowed in a deferred import.");
    public static readonly Diagnostic A_source_phase_import_must_specify_a_local_binding = new(18111,
        "A source phase import must specify a local binding.");
    public static readonly Diagnostic Named_and_namespace_imports_are_not_allowed_in_a_source_phase_import = new(18112,
        "Named and namespace imports are not allowed in a source phase import.");
    public static readonly Diagnostic SourcePhaseImportRequire = new(18115,
        "Source phase imports are not allowed on statements that compile to CommonJS 'require' calls.");
    public static readonly Diagnostic A_deferred_import_must_specify_a_namespace_binding = new(18117,
        "A deferred import must specify a namespace binding.");
}
