using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using CheckerType = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Projects;

internal sealed partial class NativeTypes
{
    // spec: CMP-NATIVE-001(1), TS-NATIVE-018(3). The checker can merge
    // structurally equal types. A host handle keeps its identity under a
    // join, a type argument and a checked member access.
    internal string? UnsafeNativeUse(Node node)
    {
        switch (node.Kind)
        {
            case Kind.UnionType:
            case Kind.IntersectionType:
                var arms = node.TypesList!.Select(checker.GetTypeFromTypeNode).ToArray();
                if (arms.FirstOrDefault(t => NativeOf(t) != null) is { } handle &&
                    (node.Kind == Kind.IntersectionType || arms.Any(t => t != handle && !Distinguishable(t))))
                    return $"'{Name(handle)}' is combined with a member the program cannot tell from it. Use separate tagged records.";
                break;
            case Kind.CallExpression:
            case Kind.NewExpression:
                if (node.Kind == Kind.NewExpression && GetTypeOfExpression(node) is TypeReference
                    { Symbol: { Name: "WeakSet" or "WeakMap" } weak } collection && IsLibrary(weak) &&
                    checker.GetTypeArguments(collection) is [var key, ..] && HasHandle(key))
                    return "The key of a WeakMap, and what a WeakSet holds, is an object of the program, no value of the host.";
                if (node.Expression() is { Kind: Kind.PropertyAccessExpression } access &&
                    NativeMap(Present(GetTypeOfExpression(access.Expression()!))) != null &&
                    access.Name()?.Text == "entries" && node.Parent?.Kind != Kind.ForOfStatement)
                    return "Caldril cannot yet keep the iterator that 'entries()' of a host's ReadonlyMap gives. Use it in a for-of loop.";
                if (node.Expression() is { Kind: Kind.PropertyAccessExpression } call &&
                    GetSymbolAtLocation(call.Expression()!) is { Name: "JSON" or "Object" } builtin && IsLibrary(builtin) &&
                    call.Name()?.Text is "stringify" or "keys" or "values" or "entries" or "getOwnPropertyNames" &&
                    node.ArgumentsList is [var first, ..] && HasHandle(GetTypeOfExpression(first)))
                    return "A native handle has no enumerable fields. Read its declared properties explicitly.";
                break;
            case Kind.BinaryExpression when node.OperatorTokenSlot!.Kind == Kind.InKeyword &&
                Beside(node.RightSlot!) is { } native:
                if (node.LeftSlot is not { Kind: Kind.StringLiteral or Kind.NoSubstitutionTemplateLiteral } member)
                    return "Test a declared member of this native union by name.";
                if (Present(GetTypeOfExpression(node.RightSlot!)) is { } receiver &&
                    !receiver.Distributed().Any(t => checker.GetPropertyOfType(t, member.Text) != null) &&
                    NativeIndexerOf(native) == null)
                    return $"This union declares no member '{member.Text}'. Test a declared member.";
                break;
            case Kind.DeleteExpression when node.Expression() is { Kind: Kind.ElementAccessExpression or Kind.PropertyAccessExpression } property &&
                NativeTypeAt(property.Expression()!) != null:
                return "'delete' removes an entry of a dictionary, and this is no such entry. It belongs to a native handle.";
            case Kind.ForInStatement when HasHandle(GetTypeOfExpression(node.Expression()!)):
                return "A native handle has no enumerable fields.";
            case Kind.ElementAccessExpression when NativeMap(Present(GetTypeOfExpression(node.Expression()!))) != null:
                return $"Caldril cannot yet read '[Symbol.iterator]' of a value of type '{Name(GetTypeOfExpression(node.Expression()!))}'. Use a for-of loop.";
            case Kind.PropertyAccessExpression:
                var owner = node.Expression()!;
                var name = node.Name()!.Text;
                if (NativeTypeAt(owner) is { } direct && NativeMemberOf(direct, name) == null && NativeIndexerOf(direct) == null)
                    return $"The native interface '{direct.Name}' declares no member '{name}'.";
                if (Beside(owner) is { } arm)
                {
                    if (NativeMemberOf(arm, name) is { Member.Kind: Kind.MethodSignature })
                        return "Narrow the value to one member first, then call its method.";
                    if (IsAssignmentTarget(node) && (NativeIndexerOf(arm) != null ||
                        node.Parent?.Kind is Kind.ArrayLiteralExpression or Kind.PropertyAssignment))
                        return "Narrow the receiver before writing through this union.";
                }
                break;
            case Kind.BinaryExpression when node.OperatorTokenSlot!.Kind is Kind.QuestionQuestionToken or Kind.BarBarToken:
                var result = GetTypeOfExpression(node);
                if (ChangesIdentity(node.RightSlot!, result) ||
                    Present(GetTypeOfExpression(node.LeftSlot!)) is { } left && HasHandle(left) && ChangesIdentity(left, result))
                    return NominalOnly;
                break;
            case Kind.ConditionalExpression:
                var target = GetTypeOfExpression(node);
                if (ChangesIdentity(node.WhenTrueSlot!, target) || ChangesIdentity(node.WhenFalseSlot!, target))
                    return NominalOnly;
                break;
            case Kind.ArrayLiteralExpression when !IsAssignmentTarget(node) && node.ElementsList is { } elements:
                var array = GetTypeOfExpression(node);
                if (checker.GetElementTypeOfArrayType(array) is { } item &&
                    elements.Any(element => element.Kind != Kind.SpreadElement && ChangesIdentity(element, item)))
                    return NominalOnly;
                break;
            case Kind.ObjectLiteralExpression when checker.GetContextualTypeOf(node) is { } context &&
                context.Distributed().Any(t => NativeOf(t) != null && checker.TakesEntries(t)):
                for (var next = node.Parent; next != null; next = next.Parent)
                {
                    if (next.Kind is Kind.SatisfiesExpression or Kind.SpreadElement)
                        return NominalOnly;
                    if (next.Kind is not (Kind.PropertyAssignment or Kind.ObjectLiteralExpression or Kind.ArrayLiteralExpression or
                        Kind.ParenthesizedExpression or Kind.ConditionalExpression or Kind.BinaryExpression)) break;
                }
                break;
        }
        return null;
    }

    private const string NominalOnly = "Only the host makes a value of a native interface. " +
        "Only a handle with a string index signature alone is made from an object. " +
        "Write a fresh literal where the handle is expected. A dictionary can be copied only as an argument of a native method.";

    private bool ChangesIdentity(Node node, CheckerType target) => ChangesIdentity(GetTypeOfExpression(node), target);

    private bool ChangesIdentity(CheckerType source, CheckerType target) =>
        source != target && (HasHandle(source) || HasHandle(target)) &&
        !checker.IsTypeProfileAssignableTo(source, target, ProfileRules.NativeInterfaces);

    private bool HasHandle(CheckerType type) => type.Distributed().Any(t => NativeOf(t) != null);

    private bool IsLibrary(Symbol symbol) => symbol.Declarations is { Count: > 0 } declarations &&
        declarations.All(d => GetSourceFileOfNode(d) is { } file && !IsProjectFile(file));

    private bool Distinguishable(CheckerType type) =>
        (type.Flags & TypeFlags.Primitive) != 0 || (type.Flags & TypeFlags.Object) != 0 && NativeOf(type) == null &&
        (checker.IsArrayOrTupleType(type) || (type.Symbol?.Flags & SymbolFlags.Class) == SymbolFlags.Class ||
            type.Symbol is { Name: "Promise" or "PromiseLike" } task && IsLibrary(task) ||
            checker.GetSignaturesOfType(type, SignatureKind.Call).Count != 0 ||
            PlainRecord(type) && checker.GetPropertiesOf(type).Count != 0);
}
