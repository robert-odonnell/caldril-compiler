// spec: TS-VALUE-002(26)
function show(reason: { readonly name: string; readonly message: string }) {
    console.log(reason.name, reason.message);
}
const problem = new Error("before");
show(problem);
problem.message = "after";
show(problem);
show({ name: "other", message: "literal" });
// > Error before
// > Error after
// > other literal
