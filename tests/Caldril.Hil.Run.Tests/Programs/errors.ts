// A finally completion replaces a pending return only if abrupt.
function f() { try { throw new Error("e") } catch (e: any) { return e.message } finally { console.log("first") } }
console.log(f());
try { (null as any).x } catch (e: any) { console.log(e.name, e instanceof TypeError, e instanceof Error) }
function recurse(): any { return 1 + recurse() }
try { recurse() } catch (e: any) { console.log(e.name) }
try { console.log(x); let x = 2 } catch (e: any) { console.log(e.name) }
console.log(typeof noSuchName);
// > first
// > e
// > TypeError true true
// > RangeError
// > ReferenceError
// > undefined
