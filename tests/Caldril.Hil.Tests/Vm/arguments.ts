function total(start = 10, ...values: number[]): number {
    for (const n of values) start += n;
    return start;
}
const add: (x: number, y: number) => number = x => x + 1;
console.log(total(), total(2, 3, 5), add(6, 8));
// > 10 10 7
