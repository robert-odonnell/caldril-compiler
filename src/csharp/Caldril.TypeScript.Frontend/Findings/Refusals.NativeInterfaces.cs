namespace Caldril.TypeScript.Frontend.Findings;

// Native interfaces (profile section 8.9; Projects/NativeInterfaces.cs).
internal static partial class Refusals
{
    public static readonly ProfileRule NativeInterfaceTags = new("native-interface-tags", Out, "8.9",
        "A native interface whose '@library', '@version', '@grants' or '@namespace' tag is malformed or repeated, or whose published name another one has.");

    public static readonly ProfileRule NativeInterfaceDeclaration = new("native-interface-declaration", Out, "8.9",
        "A native interface or map that is not exported or has type parameters, an interface declared more than once, an alias with '@library' of anything but a ReadonlyMap, or of the same one as another, or static members that are not an exported 'declare const' of an object type with the interface's tags.");

    public static readonly ProfileRule NativeCreate = new("native-create", Out, "8.9",
        "'create' used as a value, or called for a type that is not one native interface.");

    public static readonly ProfileRule NativeInterfaceSealed = new("native-interface-sealed", Out, "8.9",
        "A class that implements a native interface, an ordinary interface that extends one, or a native interface that extends an ordinary one.");

    public static readonly ProfileRule NativeInterfaceMemberForm = new("native-interface-member-form", Out, "8.9",
        "A native interface's member without an ordinary name, declared twice, optional, generic or named as an inherited one, a setter that does not match its getter, an index signature beside another member, or a method whose parameter has an initializer.");

    public static readonly ProfileRule NativeMethodValue = new("native-method-value", Out, "8.9",
        "A native handle used for anything but its methods' calls, its properties and its identity: a method read as a value, a member read by key, or the handle spread or tested with 'in'. The static members of a native interface used for anything but their calls.");

    public static readonly ProfileRule NativeConversion = new("native-conversion", Out, "8.9",
        "A type assertion, type predicate, 'instanceof' or '===' between a native handle and a value of another type.");

    public static readonly ProfileRule NativeInterfaceMember = new("native-interface-member", NotBuilt, "8.9",
        "A native interface whose constant declares an index signature or a writable property.");

    public static readonly ProfileRule NativeCrossingType = new("native-crossing-type", NotBuilt, "8.9",
        "A native member's parameter, result, key or value of a type the host is not told: a generic record with a type argument that has no name, an object type with nothing to name it by, a method, an enum, a class or function, a map key that is a structure, a map value that may be absent, a tuple without a fixed length, or a union whose members are not told apart.");

    public static readonly ProfileRule NativeObjectArgument = new("native-object-argument", Out, "8.9",
        "A native method's argument for a parameter of type 'object' that is no plain object, or that has a field that is not a number, string, boolean, native handle, plain object or array of them.") { TypeScript = [2345] };
}
