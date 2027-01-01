# Archived TypeScript programs

These examples are kept outside the frontend test project so neither the program corpus nor the source drift check runs them. Their original sources and expected output are preserved for reference.

These designs are outside the Caldril TypeScript profile. Their use of TypeScript features does not by itself justify extending the compiler.

- `endpoint-builder` exposes a writable `T` as `T | undefined`. A caller could write `undefined` through the wider reference. Use immutable parse results.
- `entity-mixins` builds the base class of `Article` by calling `Tagged(Deletable(Entity))`. Caldril requires classes and inheritance to be known at compile time. Use explicit inheritance or composition for this behaviour.
- `job-queue` uses a computed property to replace one of several differently typed listener lists. Use a typed list for each event and update it directly.
- `request-scope` asserts that a factory returning `unknown` will return the type requested by the caller. Preserve the factory type or check each result.
- `route-server` casts an array through `unknown` to a handler's argument tuple. Decode the parameters in order and check their types and count.
- `schema-kit` promises that a spread satisfies both input schemas even when the second replaces a field of the first. The [runnable version](../Caldril.TypeScript.Frontend.Tests/Programs/schema-kit) validates each field explicitly at levels 2, 3 and 4.
- `state-store` combines differently typed slices by rebuilding state from a dictionary and asserting the result type. An explicit reducer can update `todos` and `filter` directly and reuse the original state when neither changes.
- `typed-client` builds a dictionary of loosely typed functions and asserts that it implements every route's signature. Define typed methods for the individual routes.
