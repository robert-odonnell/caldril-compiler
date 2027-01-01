// spec: VM-VER-010(6)
function total(items: number[], positions: number[]) {
    let sum = 0;
    for (const position of positions) {
        if (items[position] === -1) continue;
        sum += Math.min(3, position);
    }
    return sum;
}
console.log(total([1, -1, 5], [0, 1, 2, 6]));
// > 5
