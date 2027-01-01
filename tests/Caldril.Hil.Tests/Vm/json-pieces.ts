// spec: INTRINSIC-010(3). The outer object and 127 nested arrays reach the parse limit.
const start = "[".repeat(127);
const end = "]".repeat(127);
console.log(JSON.stringify(JSON.parse('{"n":' + start + '1' + end + ',"n":4,"s":"é,]"}')));
try { JSON.parse(start + '1,' + end); } catch (e) { console.log(e instanceof SyntaxError); }
try { JSON.parse(start + '1' + end + ']'); } catch (e) { console.log(e instanceof SyntaxError); }
// > {"n":4,"s":"é,]"}
// > true
// > true
