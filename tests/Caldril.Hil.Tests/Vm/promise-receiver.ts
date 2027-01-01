// spec: TS-FUNCTION-009(13), TS-LIBRARY-012(2)
const reject: (reason: string) => Promise<number> = Promise.reject;
const resolve: (n: number) => Promise<number> = Promise.resolve;
const race: (xs: Promise<number>[]) => Promise<number> = Promise.race;
try { reject("reason"); } catch (e) { if (e instanceof TypeError) console.log(e.message); }
try { resolve(1); } catch (e) { if (e instanceof TypeError) console.log(e.message); }
try { race([]); } catch (e) { if (e instanceof TypeError) console.log(e.message); }
const box = { resolve };
try { box.resolve(2); } catch (e) { if (e instanceof TypeError) console.log(e.message); }
console.log(resolve === Promise.resolve, await Promise.resolve(3));
// > Value is not a constructor
// > Expected an object
// > Expected an object
// > Value is not a constructor
// > true 3
