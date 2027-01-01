import { nowMs } from "caldril:clock";

const start = nowMs();
let sum = 0;
for (let i = 1; i <= 1000; i++) sum += i;
const elapsed = nowMs() - start;
console.log(`${sum} clock-ok=${elapsed >= 0}`);
