declare const missing: number;
console.log(typeof missing);
try { console.log(missing) } catch (e: any) { console.log(e.name) }
try { undeclared = 2 } catch (e: any) { console.log(e.name) }
// > undefined
// > ReferenceError
// > ReferenceError
