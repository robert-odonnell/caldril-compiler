// spec: CMP-HIL-014(1), TS-FUNCTION-009(23)
const left = new Set<number>(), right = new Set<number>();
const add = left.add;
let evaluated = 0;
console.log(add === right.add, typeof add);
try { add(++evaluated); } catch (e) { console.log(e instanceof TypeError, evaluated, left.size); }
const strip = " a ".trim;
try { console.log(strip()); } catch (e) { console.log(e instanceof TypeError); }
// > true function
// > true 1 0
// > true
