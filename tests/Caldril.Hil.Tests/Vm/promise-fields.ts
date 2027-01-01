// spec: TS-ASYNC-009(5)
async function get<T>(value: T) { return { value, tag: 1 }; }
const [n, s] = await Promise.all([get(5), get("abc")]);
console.log(n.value + 1, s.value.length, await get(4).then(r => r.value));
// > 6 3 4

// spec: TS-CLASS-028(3)
interface Maybe { read?(): string }
function check(x: Maybe) { console.log(x.read === undefined); }
check({});
check({ read: () => "ok" });
// > true
// > false
export {};
