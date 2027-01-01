const start = performance.now();
let sum = 0;
for (let i = 1; i <= 1000; i++) sum += i;
const elapsed = performance.now() - start;
console.log(`${sum} clock-ok=${elapsed >= 0}`);
