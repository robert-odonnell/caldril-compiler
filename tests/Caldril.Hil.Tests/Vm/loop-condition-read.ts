// spec: TS-VALUE-001(2)
const flags = [true];
let i = 0;
while (flags[i]) i++;
do { i++; } while (flags[i]);
for (let j = 0; flags[j]; j++) i += 10;
console.log(i);
// > 12
