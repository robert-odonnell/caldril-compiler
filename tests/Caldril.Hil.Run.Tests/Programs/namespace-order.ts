// A declaration creates the namespace. A later block extends it in place.
function read() { return Maths.twice(3); }
try { read(); } catch (e) { console.log(e instanceof TypeError); }
try { const early = Maths.twice; } catch (e) { console.log(e instanceof TypeError); }
namespace Maths { export function twice(x: number) { return x * 2; } }
const first = Maths;
console.log(read(), typeof Maths.identity);
namespace Maths { export function identity<T>(x: T) { return x; } export let missing: number; }
console.log(first === Maths, first.identity(7), Maths.missing);
// > true
// > true
// > 6 undefined
// > true 7 undefined
namespace Counter {
    export let current = 4;
    export function step() { current++; }
}
Counter.current = 8;
Counter.step();
console.log(Counter.current);
// > 9
