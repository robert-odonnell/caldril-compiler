// Regular expressions have JavaScript's syntax, its places in UTF-16 units, and a lastIndex.
const text = "a🐱é中🐱b12-34";
const show = (found: RegExpExecArray | null) => found === null ? "null" : `${found.index}:${found.length}:${found[0].length}`;
console.log(show(/é/.exec(text)), show(/./.exec("🐱")), show(/./u.exec("🐱")), show(/^.$/.exec("🐱")), show(/^.$/u.exec("🐱")));
console.log(text.search(/\d/), text.search("中"), text.replace(/[^a-z]/g, "_"), text.replace(/[^a-z]/gu, "_"));

const digits = /(\d)(\d)/g;
console.log(show(digits.exec(text)), digits.lastIndex, show(digits.exec(text)), digits.lastIndex, show(digits.exec(text)), digits.lastIndex);
digits.lastIndex = 11;
console.log(digits.test(text), digits.lastIndex, digits.source, digits.flags, digits.global, digits.sticky);
const next = /\d/y;
next.lastIndex = 9;
console.log(next.test(text), next.lastIndex, next.test(text), next.test(text), next.lastIndex);

const dated = /(?<year>\d{4})-(?<month>\d\d)(-\d\d)?/.exec("on 2026-12 then");
console.log(dated?.index, dated?.[1], dated?.groups?.year, dated?.groups?.month, dated?.[3], dated?.input.length);
console.log("2026-12".replace(/(\d+)-(\d+)/, "$2/$1 $& $$ [$`|$'] $3 $<x>"), "2026-12".replace(/(?<y>\d+)-(?<m>\d+)/, "$<m>.$<y>$<none>"));
console.log("a-b-c".replace("-", "+"), "a-b-c".replaceAll("-", "$&$&"), "a-b".replace("-", at => `<${at}>`), "abc".replaceAll("", "."));
console.log("x1y22".replace(/([a-z])(\d+)/g, (all: string, letter: string, digits: string, at: number) => `${letter}${digits.length}@${at}(${all})`));
console.log("aBc".replace(/b/i, one => one + one), "ſ".replace(/s/i, "x"), "ſ".replace(/s/iu, "x"), "K".replace(/k/i, "x") === "K", /\u212a/iu.test("k"));

console.log((text.match(/\d+/g) ?? []).join(), text.match(/x/g) === null, text.match(/(\d)-(\d)/)?.slice(1).join());
for (const one of text.matchAll(/(\d)(\d)/g)) console.log(one.index, one[0], one[1], one[2]);
console.log([..."a1b2".matchAll(/[a-z](\d)/g)].map(one => one[1]).join());
console.log("a1b22c".split(/\d+/).join(), "a1b2".split(/(\d)/).join(), "🐱".split(/(?:)/).length, "🐱".split(/(?:)/u).length, "abc".split(/b/, 1).join());

console.log(/[\w.\-]+/.exec("a-.b!")?.[0], /a\{,2\}/.test("a{,2}"), /\-_/.test("-_"), /\]/.test("]"), /\cJ/.test("\n"), /(?:(?=a))*b/.test("b"));
console.log(new RegExp("a/b[/]\n").source, String(new RegExp("")), `${new RegExp("a+", "gi")}`, new RegExp(/x/g, "i").flags, new RegExp(/x/g).flags);
try { for (const source of ["("]) new RegExp(source); } catch (error) { console.log(error instanceof SyntaxError); }
try { "a".replaceAll(/a/, "b"); } catch (error) { console.log(error instanceof TypeError); }
// > 3:1:1 0:1:1 0:1:2 null 0:1:2
// > 8 4 a______b_____ a____b_____
// > 8:3:2 10 11:3:2 13 null 0
// > true 13 (\d)(\d) g true false
// > true 10 false false 0
// > 3 2026 2026 12 undefined 15
// > 12/2026 2026-12 $ [|] $3 $<x> 12.2026
// > a+b-c a--b--c a<->b .a.b.c.
// > x1@0(x1)y2@2(y22)
// > aBBc ſ x false true
// > 12,34 true 2,3
// > 8 12 1 2
// > 11 34 3 4
// > 1,2
// > a,b,c a,1,b,2, 2 1 a
// > a-.b true true true true true
// > a\/b[/]\n /(?:)/ /a+/gi i g
// > true
// > true
