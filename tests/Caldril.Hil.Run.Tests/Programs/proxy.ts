const o = {a: 1, b: 2};
const p = new Proxy(o, {
    get(t,k,r) { return Reflect.get(t,k,r) * 2 },
    set(t,k,v,r) { return Reflect.set(t,k,v+1,r) },
    ownKeys() { return ["b","a"] }
});
p.a = 3;
console.log(o.a, p.a, Object.keys(p), "b" in p);
const r = Proxy.revocable(o, {});
r.revoke();
try { r.proxy.b } catch(e:any) { console.log(e.name) }
// > 4 8 ["b", "a"] true
// > TypeError
