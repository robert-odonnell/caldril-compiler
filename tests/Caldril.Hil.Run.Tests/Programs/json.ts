console.log(JSON.stringify({z: undefined, t: "α", 2: [NaN,,3], 1: true}));
console.log(JSON.parse('{"x":2}', (k,v) => k === "x" ? v+1 : v));
try { JSON.parse("}") } catch(e: any) { console.log(e.name) }
const a:any = {}; a.a = a;
try { JSON.stringify(a) } catch(e: any) { console.log(e.name) }
// > {"1":true,"2":[null,null,3],"t":"α"}
// > { x: 3 }
// > SyntaxError
// > TypeError
