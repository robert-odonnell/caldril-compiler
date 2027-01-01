// Stage 3 decorators run in reverse. Field initializers run in source order,
// with the extra initializers after each field and after static code.
function field(n: number) {
    return (_: any, c: any) => {
        console.log(c.kind, c.name, n);
        c.addInitializer(function(this: any) { console.log("after", n, c.access.get(this)) });
        return (x: number) => x * 10 + n;
    }
}
function wrap(pair: any, c: any) {
    console.log(c.kind, c.static);
    return {
        init(x: number) { return x * 2 },
        get(this: any) { return pair.get.call(this) + 1 }
    };
}
function replace(cls: any, c: any) {
    c.addInitializer(function(this: any) { console.log("class", this.name, this.s) });
    return class Replacement extends cls {};
}
@replace class A {
    @field(1) @field(2) x = 3;
    @wrap accessor y = 4;
    static s = 1;
    static { console.log("static", this.s) }
}
const a = new A();
console.log(a.x, a.y, Object.hasOwn(a, "y"));
a.y = 5;
console.log(a.y);
// > accessor false
// > field x 2
// > field x 1
// > static 1
// > class Replacement 1
// > after 2 312
// > after 1 312
// > 312 9 false
// > 6
