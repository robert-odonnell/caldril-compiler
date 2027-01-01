// spec: TS-CLASSVALUE-001(2), TS-CLASSVALUE-006(4)
class Base {
    static count = 2;
    n: number;
    constructor(n: number) { this.n = n; }
    static next() { return ++this.count; }
}
class Left extends Base {}
class Right extends Base { static override count = 10; }
function use(k: typeof Base, other: typeof Base) {
    const first = new k(k.next());
    const second = new k(k.next());
    console.log(k, k.name, k.count, first.n, second.n, first instanceof k, second instanceof other);
}
use(Left, Right);
use(Right, Base);
use(Left, Base);
console.log(Base.count);
// > [class Left] Left 4 3 4 true false
// > [class Right] Right 12 11 12 true true
// > [class Left] Left 6 5 6 true true
// > 2
