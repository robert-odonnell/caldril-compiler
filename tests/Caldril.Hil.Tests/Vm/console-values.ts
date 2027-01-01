// spec: TS-PATTERN-026(4), TS-ASSIGN-016(7)
const { log } = console;
const another = console;
const print = another.log;
let names;
names = [];
names.push("A");
const read = () => names.join();
print(read(), 2);
names.push("B");
log(read(), log === print, log === console.error);
// > A 2
// > A,B true false
