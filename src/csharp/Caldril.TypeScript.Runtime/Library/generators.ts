// spec: CMP-OWNERSHIP-001(4)
// Profile section 10. A generator, and what one resume of it gives, for every project that holds
// one. The compiler makes the objects, and each field is laid out as the program's own calls read it.

export class IteratorResultValue {
    done: boolean = false;
    value: unknown = undefined;
}

// operation: 0 is next, 1 return, 2 throw. An async generator's 3 is a return whose value is a
// function that awaits what was given.
export class GeneratorValue {
    constructor(readonly resume: (operation: number, value: unknown) => IteratorResultValue) {}
}

// Its requests wait in a queue that only the project which made it can see. `iterate` asks on behalf
// of an AsyncIterable<T>, and gives the object that `view` makes of the result.
export class AsyncGeneratorValue {
    constructor(readonly request: (operation: number, value: unknown) => Promise<IteratorResultValue>,
        readonly iterate: (operation: number, view: (result: IteratorResultValue) => object) => Promise<object>) {}
}
