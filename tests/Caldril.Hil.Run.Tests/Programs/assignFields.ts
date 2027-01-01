class A {
    y = this.x;
    constructor(public x: number) {}
}
console.log(new A(2));
// > A { x: 2, y: 2 }
