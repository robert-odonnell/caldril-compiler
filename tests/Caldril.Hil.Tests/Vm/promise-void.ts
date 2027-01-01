// spec: TS-VALUE-011(21), TS-ASYNC-005(24)
const give: () => void = () => 42;
const later: () => void = () => Promise.resolve(3);
const result: Promise<void> = Promise.resolve(1).then(give);
console.log(await result);
console.log(await Promise.resolve().then(later));
console.log(await Promise.reject("x").catch(give));
console.log(await Promise.resolve(give()));
console.log(await Promise.resolve(), await Promise.resolve(2).then(() => {}));
export {};
// > 42
// > 3
// > 42
// > 42
// > undefined undefined
