// spec: TS-CLASS-015(3), TS-FUNCTION-009(13)
const order: string[] = [];
function read(key: string) {
    order.push(key);
    return order.length;
}
class Example {
    first = read("field");
    constructor({ n }: { n: number } = { n: read("default") }) { order.push(String(n)); }
}
new Example();
new Example({ n: 9 });
console.log(order.join());
// > field,default,2,field,9
function sum([x, y = 2]: number[] = [1], ...tail: number[]) {
    return x + y + tail.length;
}
console.log(sum(), sum(undefined, 3), sum([4, 5]));
// > 3 4 9
