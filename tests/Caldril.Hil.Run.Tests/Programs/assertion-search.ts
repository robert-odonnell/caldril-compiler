// A required character can rule out a repeat, even inside a positive assertion.
// A negative assertion can succeed precisely because that character is missing.
const run = "a".repeat(128);
console.log(/(?=(a*)*b)a/.test(run), /(?!(a*)*b)a/.test("a"));
console.log(/(?=(a*)*b)a/.test(run + "b"));
console.log(/(?<=(a+))$/.exec(run)?.[1].length, /(?<=a)$/y.test(run));
console.log(/(?<=a)$/m.exec(run + "\nb")?.index);
// > false true
// > true
// > 128 false
// > 128
