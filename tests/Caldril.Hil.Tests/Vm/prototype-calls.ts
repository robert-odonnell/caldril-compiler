// spec: TS-FUNCTION-009(5,20), CMP-HIL-014(1)
function visit(f: (value: string, i: number) => void): void {
  ["left", "right"].forEach((value, i) => f(value, i));
}
visit(console.log);
const values: (row: Record<string, number>) => number[] = Object.values;
console.log(values({ n: 7 }).join());
let effects = 0;
const make = () => { effects++; return new Set([1]); };
const has = make().has;
try { console.log(has(++effects)); }
catch (e) { console.log(e instanceof TypeError, effects); }
const xs: number[] = [];
const append: (a: number) => number = xs.push;
const again = [2].push;
console.log(append === again);
try { append(3); }
catch (e) { console.log(e instanceof TypeError, xs.length); }
// > left 0
// > right 1
// > 7
// > true 2
// > true
// > true 0
