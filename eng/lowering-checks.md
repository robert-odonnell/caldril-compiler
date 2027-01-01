# Checking lowering changes

Every body, at every level, is lowered from the high-level IL by `src/csharp/Caldril.TypeScript.Frontend/HilLowering`: put a new read,
write, call or statement there, or in `Hil/` when the IL cannot yet say it, and test it in `tests/Caldril.Hil.Tests`. `Lowering/`, which this page describes, plans
declarations, layouts, adapters and published helpers for a module that needs typed storage (`Hil/TypedLayout.cs`).

From the compiler root, build once and run the IR and ownership tests while iterating.

```sh
dotnet build Caldril.Compiler.slnx -c Release
RILL_TEST_FORCE=1 dotnet test tests/Caldril.TypeScript.Frontend.Tests -c Release --no-build --filter Area=FrontendRecipes
```

These checks run without a full compiler pass or a VM. Some checker tests parse and bind small declarations. The IR tests inspect the receiver binding, test order, exact generic witness, optional value, fallback and converted result. The source checks catch direct type-test construction, new independent choices, optional-value recipes, empty helper bodies, duplicate signature lookups, code point reads, closure layouts, overload row resolution, parameter substitution, initializer checking, collection mappings and member enumeration. They are text checks and cannot prove equivalence.

## Where a new read belongs

Paths below are under `src/csharp/Caldril.TypeScript.Frontend/Lowering`. The phase 1 brief predates the bracket-read and narrowing fixes in 7a8fe58a0 and f9fdf1a05. The former crash on a quoted union member is why a spelling shares the same path as a dot access.

| Operation | Owners and callers | Facts and exceptions |
|---|---|---|
| Test storage | `Lowerer.TypeTests.cs` | Constructed and foreign types use the exact generic witness. Use `IsOf` when objects stored alike must be distinguished by their contents. Testing any instantiation of a generic class has its own backend witness. |
| Evaluate once | `HeldValues.cs`, `Lowerer.Unions.cs` (`ChainValue`), `Lowerer.Arrays.cs` (`ReadArrayUnion`) | Reuse a stable local. Snapshot it if an index can reassign it. A statement snapshot or a list of ordered arguments still has a distinct lifetime. |
| Select and join | `ReadChoice.cs`, `TestedArms.cs`, `Lowerer.Unions.cs` (`FieldOf`, `ReadMembers`, `DictionaryJoinRead`) | The caller supplies ordered projections, storage, missing-value policy and last-arm proof or fallback. A read narrowed beyond any arm joins wide before its checked conversion. A shared field or getter needs no dispatch. |
| Supply a name | `Lowerer.KeyedAccess.cs` (`ReadKeyed`), `Lowerer.Shapes.Destructuring.cs` (`FieldOf` calls), `Lowerer.Unions.cs` (`PresentLink`) | Fixed names share `FieldOf`. An optional chain guards the entire suffix. Pattern defaults run on undefined. Runtime keys retain their own evaluation and equality tests. |
| Read an index | `Lowerer.Arrays.cs`, `ReadElement`, and `Lowerer.ByteViews.cs`, `TypedArrayViews` | An optional link enters with a present receiver and evaluates its index inside that branch. Preserve the original receiver for open keys and restore a tuple position before the next link. A common typed array kind requires no tag dispatch. |
| Read or write a finite key | `Lowerer.KeyedAccess.cs`, `KeyedReceiver` | Resolve mapped storage and union membership once. Writes keep their own compound assignment, evaluation and aliasing rules. |
| Supply a projection | `Lowerer.ClassUnions.cs`, `Lowerer.ElementViews.cs`, `Lowerer.MethodValues.cs` | Class values use checker-created reads and trap on an unknown class. Readonly arrays can require a wider view. Bound methods preserve the receiver and closure identity. |
| Optional values | `Lowerer.MethodValues.cs` (`OptionalMethod`), `Lowerer.PromiseReactions.cs` (`OptionalHandler`) | Shape, generic, keyed and call-derived methods differ in presence test and binding. Narrow only after defaults or key selection. Handler adaptation tests absence of the handler itself. |
| Render values | `Lowerer.ObjectText.cs` (`MemberTexts`), `Lowerer.Printing.cs`, `Lowerer.Contents.cs`, `Lowerer.Json.cs` | Primitive and declared text share dispatch. Structural display can ask the object itself. JSON uses its planned projection and checks storage collisions. |
| Register helpers | `Lowerer.Helpers.cs` | Five closed helper sites publish the reserved index before lowering a recursive body. Six deferred sites wait for all callers. Templates, captured environments and helpers with fallible bodies retain their own registration rules. |

Object copying, writes, method invocation and general carrier conversion have different effects or representation requirements. In particular, a spread must preserve own members hidden by a view. A read of one known name cannot implement that operation.

## Other shared operations

| Operation | Owners and callers | Facts and exceptions |
|---|---|---|
| Traverse an array or string | `Lowerer.Arrays.cs`, `ForOfArray`, `ForOfString` and `NextCodePoint` | Evaluate the source once. Reload a live length and advance text by the byte width of the code point read. Iterator and async paths supply their cursor write. Bindings and assignments keep their own cleanup and refusal rules. |
| Destructure an array | `Lowerer.Arrays.cs`, `DestructureValue` | Bindings and assignments share the iterator choice, snapshot, positions and independent rest array. Tuple recovery precedes an assignment target. Declaration defaults use binding types. |
| Copy a union | `Lowerer.UnionRests.cs`, `ChooseUnionArms` and `SelectUnionMembers` | Preserve arm order, storage exclusions and the last-arm proof. Copy the first compatible declaration or trap for the affected branch. Rest removes named keys. Spread retains its overwrite and absence rules. |
| Copy an own member | `Lowerer.CopiedAccessors.cs`, `HoldOwnMember`, and `HeldValues.cs`, `HoldMember`, and `Lowerer.Shapes.Destructuring.cs`, `RestFields.AddOwn` | Rest and spread snapshot the member once. A widened view may need a separate presence test. Keep overwrite order, exclusions and checked conversions with the caller. |
| Define a closure | `Lowerer.ClosureEnvironments.cs`, `DefineClosureEnvironment` and `MethodEnvironment` | Keep the receiver before any held function. Generic captures use distinct caller, body and field views of the same vector. Publish the constructed environment after the body to preserve interning order. |
| Instantiate a signature | `Lowerer.Generics.cs`, `InstantiatedParameters` and `InstantiatedSignature` | Substitute parameter types in order. Preserve names where required and stop a lazy comparison at the first mismatch. Class arguments precede method arguments. |
| Resolve type arguments | `Lowerer.Generics.cs`, `TypeArgumentSlots`, `Lowerer.Projects.cs`, `ProjectTypeArguments`, and `../Profiling/Requests.cs` | Reuse planned overload arguments outside active rows. Recheck translated shapes in a row. Hidden slots cannot witness declared constraints. Only imported implicit text calls probe all slots after failure. |
| Register functions | `Lowerer.Functions.cs`, `DeclareFunction` and `ImplementationSlots`, plus `Lowerer.OverloadRows.cs`, `DeclareOverloadRows` and `ResolveRow` | Resolve parameters before the result in the selected generic view and overload row. Constructors have no separate result. Closures keep their own diagnostics. Method receivers and dispatch slots remain with the class. |
| Map project storage | `../Projects/ProjectPositions.cs`, `Open`, and `Lowerer.Storage.cs`, `CollectionStorage` | Opening retains nullability and parameter modes. Check exact representations before falling back to object storage. Map and Set families share arity and class selection. |
| List present names | `Lowerer.MemberOrder.cs`, `PresentNames`, `StoredOrder`, `OnName` and `NameLoop` | Read each presence flag once. Resolve a null order at the caller, then dispatch names in order and advance before running the selected operation. Adopted objects also save the values they read. |
| Test membership | `Lowerer.Shapes.Access.cs`, `HasKnownName`, and `Lowerer.Collections.cs`, `DictionaryHasKey` | `in` evaluates the key first. `Object.hasOwn` evaluates the receiver first. Enums require no receiver evaluation. Dictionaries test entries even when the key is a prototype name or the value is undefined. |
| Read data in field order | `Lowerer.MemberOrder.cs`, `VisitLiteralData` and `VisitClassData` | Read each member once, guard optional or uninitialized fields, and preserve generic storage. Automatic JSON and console output list only public fields. A user-defined toJSON can read private storage. |
| Publish spread keys | `../Profiling/Translation.Shapes.cs`, `HasPrivateIdentifier`, and `Lowerer.Accessors.cs`, `IsCopied` | A JavaScript private identifier has no property key. Never publish the binder's process-specific name. A TypeScript visibility modifier leaves the runtime field intact. |

## Generated contexts and byte comparison

Run `--filter 'ElementReadContextTests|GenericDispatchContextTests|ForOfContextTests|ArrayPatternContextTests|MembershipContextTests|ReproducibleOutputTests'` for optional keys, inferred and explicit calls, live mutation, target effects, Unicode, rest-array identity and private keys. The weekly `UnionReadContextTests` exercise 110 ordered pairs in 23 contexts per pair. Each program runs both arms, checks receiver and getter counts, then checks absence. These tests require the native VM. For a before/after comparison, use the same test sources and filter in both checkouts and give each a fresh output directory.

```sh
RILL_TEST_TIER=all RILL_TS_KEEP_DIR="$OUTPUT" dotnet test tests/Caldril.TypeScript.Frontend.Tests -c Release --no-build --filter UnionReadContextTests
node eng/compare-lowering.mjs "$BEFORE" "$AFTER"
```

Check test results as well. The comparison covers modules kept by the test harness and their references. It ignores the parallel run counter and compares all bytes within each test group, including repeated identical cases. A refusal emits no module.
