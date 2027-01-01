const increment = (n: number) => n + 1;
function parity(offset: number) {
    function even(n: number): boolean {
        return n === offset || odd(n - 1);
    }
    function odd(n: number): boolean {
        return n !== offset && even(n - 1);
    }
    return even;
}
function total(k: number): number {
    function sum(n: number): number {
        return n > 0 ? n + sum(n - 1) : k;
    }
    return increment(sum(3));
}
console.log(parity(2)(6), parity(1)(6), total(3));
// > true false 10
