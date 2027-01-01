// spec: TS-SYNTAX-016(7), TS-MODULE-014(3)
enum Code { Start = 2, Label = "start", End = 5 }
const table = Code;
console.log(table.Start, table[5], table.Label, table === Code);
namespace Meter {
    export let count = 0;
    export function advance() { count++; }
}
const meter = Meter;
Meter.advance();
console.log(meter === Meter, meter.count);
// > 2 End start true
// > true 1
export {};
