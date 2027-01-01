// ECMA-262 19.2.1.1, the caller's this environment and private names.
class Base { get value() { return 4; } }
class Child extends Base {
    #field = 3;
    constructor() { eval("super()"); console.log(eval("new.target") === Child); }
    read() { return eval("super.value + this.#field"); }
}
console.log(new Child().read());
// > true
// > 7
