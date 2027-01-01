function twice(_: any, c: any) {
    c.addInitializer(function(this: any) { console.log("field", this.x) });
    return (n: number) => n * 2;
}
function init(_: any, c: any) {
    c.addInitializer(function(this: any) { console.log(c.kind, c.static, this.name) });
}
@init class A {
    @init static f() {}
    @twice static x = 2;
    static { this.x = 3 }
}
console.log(A.x);
// > method true A
// > field 4
// > class undefined A
// > 3
