declare const tag: (...a: any[]) => any, wild: any, sym: unique symbol, thing: { a: number; toString(): string; [Symbol.iterator](): Iterator<1> };
tag`a`; tag`${"a"}`; tag`${1}${2}b`; tag`\n${wild}\x`; tag`a\\x
b`; thing.toString`\u{1F600}`;
let count: any = "1"; ++count; count++; const old = count--; wild.a++; for (count++; count++; count++); const both = [wild[wild.b]++, --wild.a];
export const claimed = (wild as number)?.toString(), chained = (wild as { a: { b(): 1 } })?.a?.b(), member = (thing?.toString)();
export const lone = "\uD800a\uDC00", pair = "😀", inTemplate = `\uD800${lone}`;
export const proto = { __proto__: thing }, notProto = { ["__proto__"]: thing }, __proto__ = 1, short = { __proto__ }, method = { __proto__() { } }, quoted = { "__proto__": null };
export const { ["a, b"]: x1, a: x2, [Symbol.iterator]: x3, "": x4, [sym]: x5, ...rest } = wild;
export const keys = { "[Symbol.iterator]": 1, [Symbol.iterator]: 2, "#p": 3, ["#q"]: 4 }, readsText = keys["[Symbol.iterator]"], readsSymbol = keys[Symbol.iterator], readsHash = keys["#p"];
keys["[Symbol.iterator]"] = 1; keys["#p"]++; "#p" in keys; class Odd { "#p" = 1; "[x]"() { } #p = 2; both() { return #p in this && this["#p"] + this.#p; } }
