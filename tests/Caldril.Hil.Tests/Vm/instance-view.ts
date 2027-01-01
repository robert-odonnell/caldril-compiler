// spec: TS-OBJECT-016(1)
interface Problem { name: string }
class Failure { name = "failed"; constructor(public code: number) {} }
function describe(p: Problem) {
    if (p instanceof Failure) console.log(p.name, p.code);
    else console.log(p.name);
}
describe(new Failure(7));
describe({ name: "ordinary" });
// > failed 7
// > ordinary
