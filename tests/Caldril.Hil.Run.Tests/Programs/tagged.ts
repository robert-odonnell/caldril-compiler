// GetTemplateObject keeps one frozen pair of arrays per site.
let previous: any;
const obj = {
    tag(t: TemplateStringsArray, x: number) {
        console.log(this === obj, t === previous, Object.isFrozen(t), Object.isFrozen(t.raw));
        console.log(t.length, t[0] === "\n", t.raw[0] === "\\n", x, t[1], t.raw[1]);
        previous = t;
    }
};
function run(x: number) { obj.tag`\n${x}\x` }
run(1);
run(2);
console.log(String.raw`${1}${2}a`);
// > true false true true
// > 2 true true 1 undefined \x
// > true true true true
// > 2 true true 2 undefined \x
// > 12a
