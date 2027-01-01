// Profile §6, Object.fromEntries. Overwriting a key preserves its first position.
const pairs: [string, number][] = [["west", 3], ["east", 2], ["west", 5]];
const doubled = Object.fromEntries(pairs.map(([key, value]) => [key, value * 2]));
const literal = Object.fromEntries([["east", 1], ["west", 3], ["east", 4]]);
for (const [key, value] of Object.entries(literal)) console.log(key + " " + value);
for (const [key, value] of Object.entries(doubled)) console.log(key + " " + value);
