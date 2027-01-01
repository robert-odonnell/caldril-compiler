// spec: VM-FIBER-006(3)
const trace: string[] = [];
const input = Promise.resolve(4);
const next = input.then(n => { trace.push("first"); return n + 1; });
const after = input.then(n => { trace.push("second"); return Promise.resolve(n * 2); });
trace.push("now");
console.log(await next, await after, trace.join(","));
// > 5 8 now,first,second
const failed = Promise.reject<number>("bad");
const caught = failed.catch((reason: unknown) => reason === "bad" ? 7 : 0);
console.log(await caught.finally(() => { trace.push("clean"); }), trace.join(","));
// > 7 now,first,second,clean
try { await input.then(() => { throw "raised"; }, () => 0); }
catch (e) { console.log(e === "raised"); }
// > true
try { await failed.finally(() => { throw "cleanup"; }); }
catch (e) { console.log(e === "cleanup"); }
// > true
const later = (n: number): number | Promise<number> => n > 1 ? Promise.resolve(n + 1) : n;
console.log(await Promise.resolve(1).then(later), await Promise.resolve(2).then(later));
// > 1 3
try { await input.finally(() => Promise.reject("replaced")); }
catch (e) { console.log(e === "replaced"); }
// > true
