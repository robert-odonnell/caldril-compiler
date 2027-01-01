// spec: TS-VALUE-002(26), TS-CLASS-013(7), TS-LIBRARY-011(40)
class Failure extends Error {}
class Specific extends Failure { override readonly cause = "set"; }
function has(value: Error) { return "cause" in value; }
const empty = new Failure("none");
const missing = new Failure("missing", { cause: undefined });
const values = [empty, missing];
const errors = new AggregateError(values, "all", { cause: missing });
values.pop();
console.log(has(empty), has(missing), has(new Specific()));
console.log(errors.errors.length, errors.cause === missing, new (class { x = 1; })());
// > false true true
// > 2 true class { x: 1 }
export {};
