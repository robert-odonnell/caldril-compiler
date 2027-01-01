// TypeScript experimentalDecorators uses descriptors, parameter wrappers
// and Reflect.metadata. The last decorator runs first.
(Reflect as any).metadata = (name: string, value: any) => () => {
    console.log(name, Array.isArray(value) ? value.map(x => x.name).join() : value.name);
};
function param(_: any, key: any, index: number) { console.log("param", key, index) }
function wrap(_: any, key: string, d: PropertyDescriptor) {
    console.log(key, d.enumerable);
    const old = d.value;
    return { ...d, value(n: number) { return old(n) * 2 } };
}
class C {
    static { console.log("static") }
    constructor(@param x: string) {}
    @wrap f(@param x: number): number { return x + 1 }
}
console.log(new C("a").f(2));
(Reflect as any).decorate = (list: any[], cls: any) => {
    console.log("hook", list.length);
    return class extends cls { static value = 9 };
};
@(() => {}) class D {}
console.log((D as any).value);
// > static
// > design:returntype Number
// > design:paramtypes Number
// > design:type Function
// > param f 0
// > f false
// > design:paramtypes String
// > param undefined 0
// > 6
// > hook 1
// > 9
