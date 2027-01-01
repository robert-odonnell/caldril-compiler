// Class and method replacement, and a field initializer
function twice(f: any, ctx: any) {
    console.log(ctx.kind, ctx.name);
    return function(this: any) { return 2 * f.call(this) }
}
function init(_: any, ctx: any) {
    console.log(ctx.kind, ctx.name);
    return (n: number) => n + 1;
}
class C { @init x = 2; @twice read() { return this.x } }
console.log(new C().read());
// > method read
// > field x
// > 6
