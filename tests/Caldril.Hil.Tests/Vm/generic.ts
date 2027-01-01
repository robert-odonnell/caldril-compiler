function keep<T>(value: T): T { return value; }
class Box<T> {
    constructor(readonly value: T) {}
    get(): T { return this.value; }
}
console.log(keep(42), keep("hi"), new Box(12).get(), new Box("ok").get());
// > 42 hi 12 ok
