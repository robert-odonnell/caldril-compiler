interface Step { add(n: number): number }
function counter(start: number): Step {
    let total = start;
    return { add(n) { total += n; return total; } };
}
const a = counter(1);
const b = counter(8);
const twice = { apply(x: number) { return x * 2; } };
console.log(a.add(2), b.add(1), a.add(3), twice.apply(7));
// > 3 9 6 14

const rows = Array.from({ length: 3 }, (_, i) => i * i);
console.log(rows.join());
// > 0,1,4
const n: number = -3;
console.log(Array.from({ length: n }, () => 1).length, Array.from({ length: 2.5 }, () => 0).length);
// > 0 2
