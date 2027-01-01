using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.Hil;

internal static class MissingFeature
{
    // spec: CMP-HIL-001(2). A missing implementation and a level
    // restriction call for different changes to the program.
    // spec: CMP-HIL-006(6)
    internal static string Explain(string reason, Op? op)
    {
        if (reason.StartsWith("HIL ", StringComparison.Ordinal) || reason.StartsWith("Caldril ", StringComparison.Ordinal)) return Declaration(reason);
        var use = reason switch
        {
            // spec: CMP-HIL-007(4). Describe the source construct, including for checked module layouts.
            "a key of a ClassTypeParameter" or "a key of a FunctionTypeParameter" =>
                "indexing a mapped object with an unresolved type parameter",
            "a private dispatch interface" => "a private record view outside the published layout",
            "a conversion from ClassTypeParameter to Shape" or "a conversion from Shape to ClassTypeParameter" =>
                "moving a generic value between its own slot and its structural constraint",
            "a generic async function" => "an async function with generic type parameters",
            "a generic async generator" => "an async generator with generic type parameters",
            "a generic generator" => "a generator with generic type parameters",
            "generic class initialization" => "a generic class with a base class or field initializers",
            "a template with hidden arguments" => "a generic function that needs extra arguments or captures",
            "a local template application" => "calling a generic function in its defining module",
            "a runtime export during bootstrap" => "a call to the runtime library while compiling that library",
            "local class" or "repeated class" => "a class declared inside a function or loop",
            "file assignment flag" => "checking whether this module variable has been initialized",
            "override bridge" => "an override with a different signature",
            "called arrow" => "a direct call to this arrow function",
            "method presence" => "testing the presence of this optional method",
            "static copy" => "this static class member",
            "open imported base" => "a generic base class from another module",
            "narrowed field" => "this field with a narrowed type",
            "missing class" or "unfinished private class" => "this class declaration",
            "missing function" or "multiple entries for one body" => "this function declaration",
            "missing constructor entry" => "this constructor",
            "missing static field" => "this static field",
            "missing file binding" => "this module variable",
            "declared function value" => "using this declared function as a value",
            "additional structural view" or "pending class work" => "using this class through another object type",
            "unfinished key witness" => "checking the properties selected by this key",
            "unfinished helper" => "the additional operations required by this expression",
            "signature mismatch" or "parameter count" => "this function with its declared signature",
            "async result" => "this async return type",
            "a call of something not known" => "this call with an unresolved target",
            "an unrelated class as a literal" => "assigning this value to a different class type",
            "a conversion from Foreign to Shape" => "using an imported object through this interface",
            _ when reason.StartsWith("the imported class ", StringComparison.Ordinal) => $"using {reason} with these type arguments",
            _ when reason.StartsWith("the linked base ", StringComparison.Ordinal) && !reason.StartsWith("the linked base storage ", StringComparison.Ordinal) =>
                $"extending the imported class {reason["the linked base ".Length..]}",
            "a record without its checked view " => "an empty object without a fixed set of fields",
            _ when reason.StartsWith("a record without its checked view ", StringComparison.Ordinal) =>
                $"a record with the fields {reason["a record without its checked view ".Length..]}",
            _ when reason.StartsWith("unbound dispatch slot ", StringComparison.Ordinal) => "this class's virtual methods",
            _ when reason.StartsWith("checked input ", StringComparison.Ordinal) => "checking the type of this parameter",
            _ when reason.StartsWith("missing field ", StringComparison.Ordinal) => $"access to {reason[8..]}",
            _ when reason.StartsWith("incompatible ", StringComparison.Ordinal) || reason.Contains(" storage ", StringComparison.Ordinal) =>
                "representing this declaration and its uses with the same type",
            "Array.concat" => "Array.concat with these argument types",
            "arrays with different item storage" => "sharing an array between these element types",
            "a function signature needing an adapter" => "using this function with a different parameter or return type",
            "a conversion from Constructed to Constructed" => "converting between these two generic types",
            "a conversion from Class to Constructed" => "using this class as a generic collection",
            "a test of a structural type" => "checking all members of this object type at run time",
            "a check without a shape" => "testing this inferred type at run time",
            "a boxed native value without its scalar type" => "converting this native value to a primitive",
            "a map spread without pair storage" => "spreading this Map into an array of key and value pairs",
            "a key of a byte view" => "this indexed access on a byte view",
            "a promise of an open structural view" => "a Promise whose result has no fixed set of properties",
            "a new structural view on an imported class" => "using an imported class through a different interface",
            "a call without a member in the view" => "calling a method missing from the receiver type",
            "Object.assign needs a known target layout" => "Object.assign with a target whose properties are unknown",
            "an object copy without a literal layout" => "copying an object with unknown fields",
            "a symbol missing from its literal layout" => "a symbol property absent from the declared object type",
            "flat to a structural view" => "flat with a result other than an array",
            "flatMap to another item storage" => "flatMap with different callback and result element types",
            "a changed slot in a chain of imported overrides" => "overriding an imported method with a different signature",
            "an open position in a linked base" or "a nominal or structural slot in a linked base" =>
                "inheriting a member of this type from an imported class",
            _ when reason.StartsWith("a nonstandard inherited slot for ", StringComparison.Ordinal) =>
                $"overriding the imported member '{reason["a nonstandard inherited slot for ".Length..]}'",
            _ when reason.StartsWith("the linked base storage ", StringComparison.Ordinal) =>
                "using this member type in an imported base class",
            _ when reason.StartsWith("the field layout of ", StringComparison.Ordinal) =>
                $"accessing the fields of {reason["the field layout of ".Length..]}",
            "a type without storage" or "a type without its shape" or "a result without its shape" =>
                "representing this inferred type at run time",
            "a witness with an unresolved dependency" => "checking all dependencies of this object type",
            "a name of the host as a value" when op?.Name != null => $"using '{op.Name}' as a value",
            "a name of the host as a value" => "using this global as a value",
            "a value that a step does not give yet" => "reading the result of this expression",
            "a view with a missing method" or "a method without a slot" or "a method without a receiver layout" =>
                "resolving this method on the declared receiver type",
            "a view with a missing field" or "a member without a field" => "reading a field missing from the declared type",
            "a view with an unknown key" => "checking a property whose key is known only at run time",
            "an instance of a library class" => "constructing this library class",
            "a settled record without a shared carrier" => "combining these promise result types",
            "a non-primitive isolate capture" => "capturing an object or function in an isolate",
            "await of a declared user thenable" => "await on an object whose then method does not match PromiseLike<T>",
            "a reaction returning a possible user thenable" or "returning a possible user thenable" =>
                "a promise result that might define its own then method",
            "a literal without an array type" => "inferring the element type of this array literal",
            "a literal whose type omits members" => "an object literal with undeclared members",
            "an open literal" => "an object literal with unknown keys",
            "a variable spread at a fixed call" => "spreading a variable number of arguments into a fixed parameter list",
            "a linked declaration and its contract need the same storage" => "a declaration that disagrees with its compiled module",
            _ when reason.StartsWith("fault: ", StringComparison.Ordinal) =>
                op?.Target is Target.Library call ? $"this form of {call.Name}" : "this combination of argument and result types",
            _ when reason.StartsWith("a conversion from ", StringComparison.Ordinal) => "converting between these source and destination types",
            _ => reason,
        };
        return $"Caldril cannot yet compile {use.TrimEnd('.')}. {Types(reason, op)}{Advice(reason, op)}";
    }

    // spec: CMP-HIL-001(2). Describe the types the author sees. A call
    // can have several conversions, so do not guess which one failed.
    private static string Types(string reason, Op? op)
    {
        if (op is { Kind: OpKind.View, From.Text: { Length: > 0 } from, Name: { Length: > 0 } to } && from != to)
        {
            var member = op.Path is { Length: > 0 } path ? $" at '{path}'" : "";
            return $"The source type is '{from}' and the destination is '{to}'{member}. ";
        }
        if (op is not { Kind: OpKind.Call or OpKind.New }) return "";
        if (reason == "Array.concat" && op.Operands is [var list] && op.Parts is [var argument])
            return $"The array has type '{list.TypeOf.Text}' and the argument has type '{argument.Value.TypeOf.Text}'. ";
        if (reason == "a function signature needing an adapter" &&
            op.Parts.Where(part => part.Value.TypeOf.Kinds == Kinds.Function).Take(2).ToArray() is [var callback])
        {
            if (callback.Value is Operand.Code { Function: var code })
            {
                var parameters = string.Join(", ", code.Parameters.Select(p => (p.IsRest ? "..." : "") + p.Type.Text));
                if (parameters.Length > 160) return "";
                return $"The callback takes ({parameters}) and returns '{code.Result.Text}'. ";
            }
            if (callback.Value.TypeOf.Text != "function")
                return $"The function argument has type '{callback.Value.TypeOf.Text}'. ";
        }
        return "";
    }

    private static string Advice(string reason, Op? op)
    {
        bool Has(string word) => reason.Contains(word, StringComparison.OrdinalIgnoreCase);

        // spec: CMP-HIL-005(7)
        if (reason == "binding a possibly missing dictionary entry to a required local")
            return "Include undefined in the dictionary value type or test the lookup directly.";
        if (reason == "unfinished key witness")
            return "Narrow to a single record type and copy the required fields by name.";
        if (reason == "Array.concat")
            return "Declare the same element type for both inputs or append each item to a fresh array.";
        if (reason == "Object.assign needs a known target layout" || reason == "an object copy without a literal layout")
            return "Declare the target fields and copy each property explicitly.";
        if (reason == "a computed property of a collection") return "Select the property by its name or use the collection's entry methods.";
        if (reason == "a key of a byte view") return "Use a numeric index on a typed array or a DataView getter with a byte offset.";
        if (reason == "a structural view of byte storage") return "Use the byte view directly or copy the required properties into a record.";
        if (reason == "a map spread without pair storage") return "Iterate with for (const [key, value] of map) and process the entries directly.";
        if (reason == "flat to a structural view" || reason == "flatMap to another item storage")
            return "Collect the results in a loop using an array with an explicit element type.";
        if (reason is "a key of a ClassTypeParameter" or "a key of a FunctionTypeParameter")
            return "Use a concrete key and value type or access each declared property directly.";
        if (reason.StartsWith("argument ", StringComparison.Ordinal) && reason.Contains("linked method", StringComparison.Ordinal))
            return "Expose a function with concrete parameter types and rebuild its defining module.";
        if (reason == "a private dispatch interface")
            return "Declare a named record type and use it consistently at the call and return sites.";
        if (reason is "a conversion from ClassTypeParameter to Shape" or "a conversion from Shape to ClassTypeParameter")
            return "Keep the same type parameter on both sides, or pass the required fields separately.";
        if (reason is "a captured generic receiver" or "a mutable generic capture")
            return "Pass the needed value as a parameter to a named function.";
        if (reason == "a generic async generator")
            return "Use an async function returning a typed page of items and a continuation key.";
        if (reason == "a generic async function" || reason == "a generic declaration without a separate function body")
            return "Move the implementation into a named function with concrete parameter and return types.";
        if (reason.StartsWith("the imported class ", StringComparison.Ordinal))
            return "Export a factory and operations with concrete types from the defining module.";
        if (Has("linked base") || Has("imported overrides") || Has("inherited slot") || Has("imported class"))
            return "Keep the subclass in the base class's module or wrap an instance instead of extending the class.";
        if (Has("operator") || op?.Kind is OpKind.Binary or OpKind.Unary)
            return "Narrow each operand and use an operator supported by both types.";
        if (Has("with without")) return "Remove with and name the receiver explicitly.";
        if (Has("global") || Has("host as a value"))
            return "Use an arrow function that calls the global directly.";
        if (Has("text method") || Has("String.") || Has("of texts"))
            return "Use a string receiver with explicit string or number arguments.";
        if (Has("import()") || Has("external module") || Has("CommonJS") || Has("a script"))
            return "Use a static import or export and include the module in the project.";
        if (Has("JSX")) return "Call the component or element factory directly.";
        if (Has("cooked template")) return "Use a valid escape or escape the backslash in the template.";
        if (Has("regular expression") || Has("Unicode escape") || Has("flag v"))
            return "Use complete escapes and a pattern without backreferences, inline flags or Unicode sets.";
        if (Has("isolate")) return "Use a top-level function and pass data as text.";
        if (Has("JSON")) return "Build a plain data object and serialize it without a replacer.";
        if (reason == "await of a declared user thenable")
            return "Implement PromiseLike<T> with both callbacks or wrap the operation in a Promise.";
        if (Has("thenable") || Has("promise") || Has("await") || Has("reaction") || Has("executor"))
            return "Use a Promise with one explicit result type and return a value without a custom then method.";
        if (Has("async generator")) return "Read the items with for await...of inside an async function.";
        if (Has("iterator") || Has("iterable") || Has("generator") || Has("delegate"))
            return "Read the items in a loop and collect them in an explicitly typed array.";
        if (Has("spread") || Has("rest parameter"))
            return op?.Kind is OpKind.Call or OpKind.New || Has("argument") || Has("parameter")
                ? "Pass the arguments separately or accept one typed array."
                : "List the fields to copy explicitly or append each item in a loop.";
        if (Has("array callback") || Has("collection callback")) return "Use a callback that declares the item type and returns the required result type.";
        if (Has("typed array") || Has("byte view") || Has("buffer") || Has("DataView"))
            return "Use one concrete view type, an ArrayBuffer and numeric offsets.";
        if (Has("Array.sort") || Has("Array.toSorted"))
            return "Supply a comparison function that returns a number.";
        if (Has("array") || Has("flatMap") || Has("flat to") || Has("reduction") || Has("join"))
            return "Use the same explicit element type at both sites. A loop can convert items into a new array if a copy is intended.";
        if (Has("groupBy")) return "Group the items in a loop using a Map of arrays.";
        if (Has("weak")) return "Use a declared object type for keys and insert each key separately.";
        if (Has("map") || Has("collection") || Has("dictionary") || Has("entries") || Has("pair"))
            return "Specify the key and value types and add each entry separately.";
        if (Has("signature") || Has("callback") || Has("function") || Has("closure") || Has("capture") || Has("overload"))
            return "Write a function with the exact parameter and return types required here and call the original inside it.";
        if (Has("linked") || Has("namespace") || Has("module") || Has("imported") || Has("publishing") || Has("project"))
            return "Expose a function with concrete parameter and return types and rebuild its defining module.";
        if (Has("computed class member"))
            return "Declare the member with a fixed property name.";
        if (Has("class") || Has("constructor") || Has("super") || Has("override") || Has("base ") || Has("static "))
            return "Name the class and its base at module scope and declare its fields and methods directly.";
        if (Has("method") || Has("receiver") || Has("accessor"))
            return "Call the method directly on a receiver with a declared type.";
        if (Has("symbol")) return "Use a declared symbol constant or a named text property.";
        if (Has("shape") || Has("structural") || Has("view") || Has("object") || Has("key") || Has("field") ||
            Has("member") || Has("literal") || Has("property") || Has("predicate") || Has("witness"))
            return "Declare the required fields explicitly and check a discriminating property before using a narrower type.";
        if (Has("timer")) return "Pass a function with no required arguments and a numeric delay.";
        if (Has("Date.toLocale")) return "Use toISOString() for UTC text or pass the date to a formatting service.";
        if (Has("Date") || Has("calendar")) return "Pass a numeric timestamp to new Date and supply numeric components explicitly.";
        if (Has("bigint")) return "Convert both operands to the same numeric type before the operation.";
        if (Has("error")) return "Construct the error directly with a string message.";
        if (Has("type") || Has("storage") || Has("conversion") || Has("generic") || Has("carrier"))
            return "Use one concrete type at the declaration and at this use, or convert the value explicitly.";
        if (Has("finally")) return "Save the result in a local variable and leave the loop after the finally block.";
        if (Has("variable") || Has("binding")) return "Declare and initialize the binding before the code that reads it.";
        if (op?.Target is Target.Library || Has("library") || Has("argument") || Has("call") || Has("global"))
            return "Call a named function directly with separate arguments of the declared types.";
        return "Split the expression into explicitly typed local variables and perform each operation separately.";
    }

    internal static string Declaration(string reason)
    {
        if (reason.StartsWith("A project boundary", StringComparison.Ordinal))
            return $"{reason} Remove suppression comments and fix the reported type errors before exporting.";
        if (reason.Contains("not an intrinsic", StringComparison.Ordinal))
            return $"{reason} Remove the intrinsic annotation and implement the function in TypeScript.";
        if (!reason.StartsWith("HIL ", StringComparison.Ordinal)) return reason;
        var message = reason.Replace("HIL ", "Caldril ", StringComparison.Ordinal);
        var advice = reason switch
        {
            _ when reason.Contains("native", StringComparison.Ordinal) || reason.Contains("host", StringComparison.Ordinal) =>
                "Use a non-generic native interface with fixed parameter types.",
            _ when reason.Contains("class", StringComparison.Ordinal) || reason.Contains("generic", StringComparison.Ordinal) ||
                reason.Contains("nested", StringComparison.Ordinal) =>
                "Keep the generic class private and export functions with concrete types.",
            _ => "Export a named function with a fixed parameter list and an explicit return type.",
        };
        return $"{message} {advice}";
    }
}
