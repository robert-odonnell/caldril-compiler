// excludes: a decorator
export {};
const twice = (method: (this: any, n: number) => number, _: unknown) => function (this: any, n: number) { return method.call(this, method.call(this, n)); };
class Adder { by = 5; @twice add(n: number) { return n + this.by; } } console.log(new Adder().add(1));
// > 11
