// spec: TS-OBJECT-009(8), TS-SYNTAX-007(2), TS-TEXT-004(1)
class Label {
    constructor(private name: string) {}
    toString() { return this.name; }
}
const label: unknown = new Label("red");
console.log(String(label), `[${label}]`, [label].map(String).join());
let old: TemplateStringsArray | undefined;
function inspect(strings: TemplateStringsArray, x: number) {
    console.log(strings === old, strings.join("|"), strings.raw.join("|"), x);
    old = strings;
}
for (const n of [1, 2]) inspect`a\x62${n}c`;
console.log(String.raw`a\x62${label}c`);
// > red [red] red
// > false ab|c a\x62|c 1
// > true ab|c a\x62|c 2
// > a\x62redc
export {};
