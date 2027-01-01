// spec: TS-LIBRARY-005(2), TS-PATTERN-026(4)
function count(...args: unknown[]) { console.log(args.length); }
const object: { count: (s: string) => void } = { count };
object.count(String(5));
const each: (x: number) => void = count;
[1].forEach(each);
let say: (s: string) => void;
say = count;
say("x");
// > 1
// > 3
// > 1
