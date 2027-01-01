// 22.2.2 RepeatMatcher clears every enclosed capture on each turn.
console.log(/(a|(b))*/.exec("aba"), /^(a|(b))\2$/.test("a"))
console.log(/(\2)(x)/.exec("x"), /(?<=([ab]+)([bc]+))$/.exec("abc"))
console.log("aab".replace(/(?<a>a+)(b)/, "$<a>:$2:$01:$12"))
// > ["aba", "a", undefined] true
// > ["x", "", "x"] ["", "a", "bc"]
// > aa:b:aa:aa2
let m = /(?<x>.)?(z)/du.exec("😃z")!
console.log(m.indices, m.indices!.groups!.x === m.indices![1], m.groups!.x.length)
console.log(/^\p{Script=Greek}+$/u.test("Σπ"), /\p{Lu}/u.test("A"), /[a-z]/iu.test("K"), /[a-z]/i.test("K"))
console.log(new RegExp("[[a-z]--[aeiou]]+", "v").exec("abca"), new RegExp("[a&&[ab]]", "v").test("a"))
console.log(new RegExp("[\\q{a|abc|ab}]", "v").exec("abc"), new RegExp("\\p{RGI_Emoji}", "v").test("👩‍🚀"))
// > [[0, 3], [0, 2], [2, 3]] true 2
// > true true true false
// > ["bc"] true
// > ["abc"] true
console.log(new RegExp("(?i:a)b").test("Ab"), /a.*?b/s.exec("a123b4b"), /^(?:(?!x).)*$/.test("aaa"))
console.log(/(a)?\1b/.test("b"), /^.$/u.test("😄"), /^.$/.test("😄"), [..."😄".matchAll(/(?:)/gu)].map(m => m.index))
console.log("a,b;c".split(/([,;])/), "ab".split(/(?:)/), "a".split(undefined,0))
// > true ["a123b"] true
// > true true false [0, 2]
// > ["a", ",", "b", ";", "c"] ["a", "b"] []
for (let [p,f] of [["(",""], ["[z-a]",""], ["x**",""], ["\\1","u"], ["(?<a>x)(?<a>y)",""], ["[a--b&&c]","v"], ["a","uu"], ["","uv"], ["\\p{NotValid}","u"]]) {
  try { new RegExp(p,f); console.log("bad",p) } catch(e:any) { if (e.name !== "SyntaxError") console.log(e.name) }
}
console.log((RegExp as any).escape("Ab,c/d-[x]"))
// > \x41b\x2cc\/d\x2d\[x\]
// 22.2.1 permits an empty list on one side of the modifier dash.
console.log(new RegExp("(?i-:a)").test("A"))
try {new RegExp("(?-:a)")} catch(e:any) {console.log(e.name)}
// > true
// > SyntaxError
// 22.2.2.7.3 and 22.2.2.9.5 fold both input and class members.
console.log(new RegExp("\\p{ASCII}", "iv").test("K"), new RegExp("[\\q{a|b}]", "iv").test("A"))
// > true true
