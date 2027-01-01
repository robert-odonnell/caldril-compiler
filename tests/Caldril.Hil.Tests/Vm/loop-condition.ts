// spec: TS-SYNTAX-012(40), TS-SYNTAX-012(41)
const list = [1, 2];
let sum = 0;
for (let i = 0; i < list.length; ++i) {
    if (i === 0) { list.push(3); continue; }
    sum += list[i]!;
}
for (let i = 0; i < 0; ++i) sum++;
let turns = 0;
do { turns++; } while (turns < 0);
console.log(sum, turns);
// > 5 1
