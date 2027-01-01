// spec: TS-JSON-001(46)
try { JSON.parse("[1]", () => { throw "reviver"; }); } catch (e) { console.log(e); }
try { JSON.stringify([1], () => { throw "replacer"; }); } catch (e) { console.log(e); }
try { JSON.parse("[1,]", () => { console.log("early"); }); } catch (e) { console.log("syntax"); }
console.log(JSON.stringify(1, () => undefined));
const empty: unknown = JSON.parse("1", () => undefined);
console.log(empty);
// > reviver
// > replacer
// > syntax
// > undefined
// > undefined
