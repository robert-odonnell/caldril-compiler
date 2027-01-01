// Profile section 10, "Function values". A function that is stored as a function type which passes or takes
// values in another form is called there through an adapter. The weak table with the adapters of each function,
// which the first program that needs one makes, is held here, so that every module of an isolate finds the same ones.
let held: object | null = null;

export function adapterTable(): object | null {
    return held;
}

export function holdAdapterTable(table: object): void {
    held = table;
}

// A method that is read as a value is a function bound to its object. JavaScript gives the same function at each read, so
// each object keeps those that were made of its methods, for as long as the object is there: one for each type that a
// place reads the method at. Where a property stands behind the method, `held` is the function that it held at the read.
// A second weak table has the methods of each object, and for each of the functions the first one that stands for the method.
let methods: object | null = null;

export function methodTable(): object | null {
    return methods;
}

export function holdMethodTable(table: object): void {
    methods = table;
}

class BoundMethod {
    constructor(readonly name: string, readonly type: string, readonly held: object | null, readonly made: object, first: BoundMethod | null) {
        this.first = first;
    }
    readonly first: BoundMethod | null;
}

class BoundMethods {
    readonly all: BoundMethod[] = [];

    keep(method: BoundMethod): void { this.all.push(method); }
}

export function newBoundMethods(): object {
    return new BoundMethods();
}

export function boundMethod(known: object | null, name: string, type: string, held: object | null): object | null {
    if (known instanceof BoundMethods) {
        for (const method of known.all) {
            if (method.name === name && method.type === type && method.held === held) return method.made;
        }
    }
    return null;
}

export function keepBoundMethod(known: object, name: string, type: string, held: object | null, made: object): object {
    if (!(known instanceof BoundMethods)) return made;
    let first: BoundMethod | null = null;
    for (const other of known.all) {
        if (first === null && other.name === name && other.held === held) first = other.first ?? other;
    }
    const method = new BoundMethod(name, type, held, made, first);
    known.keep(method);
    return first ?? method;
}
// Profile section 9, "A stored constructor's instance test". `x instanceof kind` in a library, where `kind` can be a class
// of a program that uses it: each project that links such a library gives the test of each class that it names, once,
// a function from an unknown value to a boolean.
class InstanceTest {
    constructor(readonly kind: object, readonly test: object, readonly next: InstanceTest | null) {}
}

let tests: InstanceTest | null = null;

export function addInstanceTest(kind: object, test: object): void {
    if (instanceTest(kind) === null)
        tests = new InstanceTest(kind, test, tests);
}

export function instanceTest(kind: object): object | null {
    for (let known = tests; known !== null; known = known.next)
        if (known.kind === kind)
            return known.test;
    return null;
}
