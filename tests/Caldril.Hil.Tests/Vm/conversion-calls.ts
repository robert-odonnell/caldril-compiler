// spec: VM-EXEC-017(6), TS-FUNCTION-009(13)
const n = Number;
const s = String;
console.log(n(), n(undefined), s().length, s(undefined));
function numberFrom(f: () => number) { return f(); }
function textFrom(f: () => string) { return f(); }
console.log(numberFrom(Number), textFrom(String).length, numberFrom(() => 3), textFrom(() => "text"));
function convert(...items: [value?: number]) {
    console.log(n(...items), s(...items).length);
}
convert();
convert(undefined);
convert(42);
// > 0 NaN 0 undefined
// > 0 0 3 text
// > 0 0
// > NaN 9
// > 42 2
