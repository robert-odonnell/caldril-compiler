// What goes by way of the HIL to a module and runs on the VM: numbers, texts, booleans, functions, loops and what a module keeps.
import { grow, size } from "./size.ts";
function fib(n: number): number { return n < 2 ? n : fib(n - 1) + fib(n - 2); }
function big(n: number): string { if (n > 9 && n % 2 === 0) return "big and even"; else if (n > 9) return "big"; return `small ${n}`; }
let total = 0;
function add(n: number): void { total += n; }
outer: for (let i = 0; i < 5; i++) {
  for (let j = 0; j < 5; j++) { if (j === 2) continue outer; if (i === 3) break outer; add(i * j); }
}
let k = 0;
do { k++; if (k === 2) continue; } while (k < 4);
console.log(fib(15), big(12), big(11), big(3), total, k);
console.log(0.1 + 0.2, 1e21, -0, 7 & 3, 1 << 5, -1 >>> 28, 2 ** 10, ~5, "a" + 1 + true, "a" < "b", !"", size);
grow(); grow();
console.log(size, `${size > 2 ? "more" : "less"}`, 0 / 0, 5 % 3);
// > 610 big and even big small 3 3 4
// > 0.30000000000000004 1e+21 -0 3 32 15 1024 -6 a1true true true 1
// > 3 more NaN 2
