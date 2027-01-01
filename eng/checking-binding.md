# Binding and checking

From the compiler root, build once and use the small tests while changing a rule.

```sh
dotnet build Caldril.Compiler.slnx -c Release
RILL_TEST_FORCE=1 dotnet test tests/Caldril.TypeScript.Frontend.Tests -c Release --no-build --filter Area=FrontendRecipes
```

These tests use small flow graphs, masks, interned types and in-memory declarations. Some parse and bind a snippet. None needs a VM, an upstream TypeScript checkout or a complete compiler pass. Rebuild after editing the C# code.

For diagnostics, run `--filter BinderDiagnosticTests`. For a broader check including skipped assignments, use the following command with the native VM built. Some upstream comparisons require the pinned TypeScript checkout.

```sh
RILL_TEST_FORCE=1 dotnet test tests/Caldril.TypeScript.Frontend.Tests -c Release --no-build --filter 'FullyQualifiedName~.Checking.|FullyQualifiedName~.Binding.|FullyQualifiedName~SkippedOperandTests'
```

## Where to change a rule

Source paths are relative to `src/csharp/Caldril.TypeScript.Frontend`.

| Rule | Implementation | Facts the caller supplies |
|---|---|---|
| Declaration conflicts | `Ast/SymbolFlags.cs`, `Exclusions` | Binding supplies the declaration kind. Merging and late binding can supply several kinds. A parameter name has a stricter rule than a variable. Object literal methods disallow overloads. Assignment exceptions and diagnostic order depend on the operation. |
| Logical, conditional and optional joins | `Binding/Binder.Flow.cs`, `ExpressionRegion` | Optional chains inherit outer effects. Other expressions start fresh. A skipped edge can survive even when the ordinary TypeScript graph collapses to the incoming node. See 18e50cf6e. |
| Initializer flow | `Binding/Binder.Flow.cs`, `BindInitializer` | Declaration defaults have an ordinary skip edge. Assignment defaults have it only in the additional flow view. See bfd73b89e. |
| Container state | `Binding/Binder.cs`, `BindContainer` | Restore control targets on exit. An immediately invoked synchronous function keeps its resulting flow. Only containers with the propagation flag carry a nested use of `this` outwards. |
| Grouped switch cases | `Ast/Flow.cs`, `FlowSwitchClauseData` | The same half-open range selects nodes, types and witnesses. An empty range means fallthrough. Discriminant narrowing keeps the resolved `never` sentinel, including case expressions of type `never`. |
| Template inference | `Checking/Relater.TemplateLiterals.cs` | Text and type parts retain their order. An empty delimiter consumes one Unicode code point. Validate bigint spelling before conversion. A test prevents another concrete collection overload from taking over both callers. |
| Call resolution | `Checking/Checker.CallResolution.cs`, `ResolveCallTarget`, and `Checking/Checker.Calls.cs`, `GetArgumentPartition` | Resolve the target before testing candidates. Share arity and applicability across contextual retries. Preserve candidate order, the rest boundary and the diagnostic probe. |
| Type arguments | `Checking/Checker.Members.cs`, `GetTypeArgumentArity`, `FillMissingTypeArguments` and `GetAliasArgumentPair` | Count through the last required parameter. Instantiate dependent defaults in order. Preserve JavaScript implicit-any behavior. Inference and relation checks see the same alias arguments. |
| Iteration | `Checking/Checker.Iteration.cs`, `Probe` and `GetIterationTypesFast` | Probe only the requested protocol, then the shared implementations. Await values on synchronous fallback in an async context. Preserve the extra await for known async iterables in for-await-of. The sync or async resolver supplies global types and resolves yield and return. Structural lookups retain their own diagnostics. |
| Literal reduction | `Checking/Checker.TypeConstruction.cs`, `PrimitiveLiteralBase` and `HasLiteralAndBase` | Widening requires freshness. Comparison can erase enum identity. A union keeps the base and an intersection keeps the literal. Only subtype reduction of a union discards `undefined` beside `void`. |
| Constituent removal | `Checking/Checker.TypeConstruction.cs`, `RemoveConstituents` and `VariablePair` | Remove in reverse order, with a budget checkpoint before each predicate. A constrained variable can occur on either side. Subtype reduction retains its complexity guard, cache and diagnostic path. Template extraction can terminate early. |
| Loop entry | `Binding/Binder.Flow.cs`, `EnterLoop` and `EnterForLoop` | Bind the initializer or iterable before the reachability check. Never build a cycle with just a back edge. A do loop continues at its condition. |
| Computed indexes | `Checking/Checker.DeclaredTypes.cs`, `ComputedIndexKind` and `AppendComputedIndexes` | Class members and object literals supply writable domains separately. Explicit signatures take precedence. `FlushProperties` in `Checker.Expressions.cs` preserves the symbol flag only for the final empty-object fallback. |
| Inferred fields | `Checking/Checker.Flow.cs`, `GetPropertyTypeAtExit` | The constructor has one exit. Static blocks are searched in order until one supplies a useful type. Keep nullable filtering and implicit-any diagnostics together. |
| Conditional types | `Checking/Checker.TypeNodes.cs`, `TryTailRecurse` | The chosen branch supplies its mapper. The direct false-branch shortcut remains separate. Successful transitions replace the root and alias and count recursion only as required by the alias. |
| Variance | `Checking/Relater.cs`, `GetVariancesWorker` | Measure and restart with the same relation. Each relation owns its cache and recursion stack so strict profile comparisons and TypeScript assignability can disagree. |
| Visible imports | `Checking/TypePrinter.Modules.cs`, `IsImportAlias` and `IsVisibleAliasOf` | Look up visibility only after matching the target. A qualified name must also resolve its namespace. Global namespace exports have their own eligibility rule. |
| Assignment before a read | `Profiling/Values.Absence.cs`, `RequiresAssignment` | The type determines whether a read can supply `undefined`. A definite assignment assertion still requires a guard. Local class initializers use the assignment state at class creation from `Captures.Of`. |
| Generic rest arguments | `Profiling/Translation.Generics.cs`, `StorageForCall`, `OnlyInRest` | A call that builds a fresh array at the bound records the binder with the signature. No other parameter, constraint or result may depend on that binder. Constraint checking preserves the types of writable elements. |
| Private marker fields | `Profiling/UnheldParameters.cs`, `IsMark` and `Find` | The declaration writer and type translation share the declaration's parameter positions. Reading a field, initializing it or using the parameter elsewhere prevents marker-only treatment. |
| Imported function and constructor values | `Projects/ProjectContracts.Values.cs` | Lookup uses either the full owner identity or the file namespace and a free-function getter. Static receiver readers follow written arguments in order, with any constructor last. |
| Index constraints | `Checking/Checker.Classes.cs`, `CheckIndexConstraint` | A property supplies its key and non-missing value type. A signature carries its identity to avoid self-comparison. Report the first local declaration or the interface that first combines incompatible bases. |
| Initializers | `Lowering/CheckerTypes.Check.cs`, `CheckInitializer` | Check the expression first. With a declared target, check assignability before storage. Fields already have their layout type. Patterns require checks at each binding. |
| Membership | `Profiling/Values.Keys.cs`, `KnownNames` and `AsksDictionary` | Only an unaliased literal or enum supplies a closed list. Exporting a variable from a library allows external aliases. A dictionary has its own entries only, per TSD-052. Mixed unions can still include ordinary objects. |
| Deleting a member | `Profile/Checker.HeldReads.cs`, `HeldTypeOf` | Use the checker's `IsDeleteTarget` before recording a narrowed read. Evaluate the receiver and computed key. Deleting the member never uses the old value. |
