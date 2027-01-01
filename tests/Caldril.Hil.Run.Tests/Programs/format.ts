console.log((1234.5678).toPrecision(6), (0.00001).toPrecision(1), (9.95).toPrecision(2))
console.log((0).toExponential(), (100).toExponential(), (1.25).toExponential(1), (-0).toPrecision(3))
console.log((0.1).toString(3), (1.5).toString(2), (0.000000012).toExponential(), (1e23).toPrecision(20))
// > 1234.57 0.00001 9.9
// > 0e+0 1e+2 1.3e+0 0.00
// > 0.0022002200220022002200220022002201 1.1 1.2e-8 9.9999999999999991611e+22
console.log("ΑΣ ΑΣΑ".toLowerCase(), "ﬀ".toUpperCase(), "a".anchor('"'), escape("ü"), unescape("%u0041"))
const lone = String.fromCharCode(0xd83d)
console.log(lone.isWellFormed(), lone.toWellFormed().charCodeAt(0), "😀".isWellFormed())
console.log(JSON.parse('"\\ud83d"') === lone, JSON.stringify(lone))
console.log(JSON.parse("1e+3", (k,v,ctx) => ctx.source))
// > ας ασα FF <a name="&quot;">a</a> %FC A
// > false 65533 true
// > true "\ud83d"
// > 1e+3
for (const bad of ["01", "1.", "-.5", "1e", "[1,]", '{"x":0,}', '"\\x41"', 'true false']) {
  try { JSON.parse(bad); console.log("accepted",bad) } catch (e:any) { if (e.name !== "SyntaxError") console.log(e.name) }
}
