// ShadowRealm proposal 3.4.1, evaluate and GetWrappedValue.
let inner = new ShadowRealm();
let twice = inner.evaluate("callback => callback(callback(3))");
console.log(twice(n => n * 2));
try { inner.evaluate("({})"); } catch (error) { console.log(error instanceof TypeError); }
try { inner.evaluate("if ("); } catch (error) { console.log(error instanceof SyntaxError); }
// > 12
// > true
// > true
