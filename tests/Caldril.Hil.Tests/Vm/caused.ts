// spec: TS-VALUE-002(26)
interface Caused { readonly cause?: unknown }
function present(x: Caused) { return "cause" in x; }
class Failure extends Error {}
console.log(present(new Error()), present(new TypeError("x", { cause: undefined })),
            present(new Failure()), present(new Failure("y", { cause: null })));
// > false true false true
