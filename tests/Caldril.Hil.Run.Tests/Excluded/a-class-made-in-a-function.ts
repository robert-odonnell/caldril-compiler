// excludes: a class made in a function
export {};
const Counted = (Base: new () => object) => { let made = 0; return class extends Base { id = ++made; }; }; const A = Counted(Object), B = Counted(Object); new A(); console.log(new A().id, new B().id, new A() instanceof B);
// > 2 1 false
