let read: any;
function capture(_: any, ctx: any) {
    console.log(ctx.kind, ctx.private, ctx.static, ctx.name);
    read = ctx.access.get;
}
class Outer {
    @capture #value = 1;
    static #method() { return 2 }
    static value() { return this.#method() }
    inner() {
        return new class {
            #value = 3;
            check(o: Outer) { return this.#value + o.#value }
        };
    }
}
const o = new Outer();
console.log(read(o), Outer.value());
try { read({}) } catch (e: any) { console.log(e.name) }
// The inner #value hides the outer name in its entire class body.
try { o.inner().check(o) } catch (e: any) { console.log(e.name) }
// > field true false #value
// > 1 2
// > TypeError
// > TypeError
