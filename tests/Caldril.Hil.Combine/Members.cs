namespace Caldril.Hil.Combine;

internal sealed partial record Block
{
    private static Block[] Members() =>
    [
        new("assign", """
            class Target {
                set z(x: number) { console.log("z", x); n += x; }
                set 1(x: number) { console.log("one", x); n = x; }
            }
            Object.assign(new Target(), { z: n, 1: 2 });
            """),
        new("descriptor", """
            class Base {
                get x() { console.log("get"); return n; }
                set x(v: number) { console.log("base"); n = v; }
            }
            class Child extends Base {
                override set x(v: number) { console.log("child"); super.x = v + 1; }
            }
            const item: Base = new Child();
            item.x = n;
            console.log(item.x);
            """),
        new("computed", """
            function key(): "x" { console.log("key"); return "x"; }
            const item = { get x() { console.log("get"); return n; },
                set x(v: number) { console.log("set"); n = v; } };
            item[key()] += (console.log("right"), 1);
            """),
        new("symbol", """
            const key = Symbol("item");
            const item = { [key]: n, "[Symbol.iterator]": 5, x: 2 };
            const { x, ...copy } = item;
            console.log(copy[key], Object.hasOwn(copy, "[Symbol.iterator]"), Symbol.iterator in copy);
            n += x;
            """),
        new("public-key", """
            class Box { ["field.#id"] = n; }
            console.log(Object.keys(new Box()).join());
            """),
        new("optional", """
            const pair: { a?: number, b?: number } = {};
            pair.b = n; pair.a = 2;
            console.log(Object.keys(pair).join(), JSON.stringify({ ...pair }), "toString" in pair);
            """),
        new("namespace", """
            namespace Parts { export const z = 1; }
            function observe(value: object) { console.log(value, Object.keys(value).join(), Object.values(value).join(), JSON.stringify(value)); }
            observe(Parts); console.log("a" in Parts, Object.hasOwn(Parts, "a"));
            namespace Parts { export const a = 2; }
            observe(Parts); console.log("a" in Parts, Object.hasOwn(Parts, "a"), "toString" in Parts);
            n += Parts.a;
            """),
        new("prototype", """
            function has(d: Record<string,number>, k: string) { return k in d; }
            const d: Record<string,number> = { z: n };
            console.log(has(d, "toString"), has(d, "absent"), Object.hasOwn(d, "toString"));
            """),
        new("group", """
            const groups = Object.groupBy([n], (x): string => { console.log("group", x); @ return "x"; });
            console.log("toString" in groups, Object.keys(groups).join());
            """),
        new("class", """
            class Base { static a = 1; static b = 2; value() { return n; } }
            class Sub extends Base {
                static c = 3;
                override value() { console.log("super"); return super.value() + 1; }
            }
            const Type = Sub;
            Type.b = n; n = new Type().value();
            console.log(Base.b, Type.b, JSON.stringify({ ...Type }));
            """),
        new("weak", """
            const k = {};
            const table = new WeakMap<object,object>();
            table.set(k, { x:n });
            console.log((table.get(k) ?? k) === k);
            """),
        new("slice", """
            function copy(xs: readonly unknown[]) { return xs.slice(); }
            const xs = [n];
            const ys = copy(xs);
            ys.push("end");
            console.log(xs.join(), ys.join());
            """),
        new("receiver", """
            class Box { value = n; read() { console.log("method"); @ return this.value + 1; } }
            function apply(box: { read?: () => number }) { return box.read?.(); }
            n = apply(new Box()) ?? n;
            """),
        new("property", """
            const box = { value: n, read: function() { console.log("read"); @ return this.value + 1; } };
            n = box.read?.();
            """),
        new("optional-call", """
            function arg() { console.log("arg"); return n; }
            function read(f?: (x:number) => number) { return f?.(arg()); }
            console.log(read(), read(x => { console.log("call"); @ return x; }));
            """),
    ];
}
