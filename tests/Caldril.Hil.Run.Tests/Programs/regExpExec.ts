// 22.2.7 RegExpExec calls an overridden exec even in the symbol methods.
let r: any = /x/
r.exec = () => ({0:"Q",length:1, index:1,groups:{key:"named"}})
r.lastIndex = 5
console.log("zzz".match(r)![0],"zzz".replace(r,"$<key>"), "zzz".search(r),r.lastIndex)
r.exec = () => 1
try { r.test("") } catch(e:any) { console.log(e.name) }
// > Q znamedz 1 5
// > TypeError
let calls = 0
class R extends RegExp { exec(s:string) { calls++; return super.exec(s) } }
let x = new R("a","g")
let ms = "aa".matchAll(x)
console.log(calls, ms.next().value![0], calls, x.lastIndex)
calls = 0
console.log("bax".split(x),calls)
// > 0 a 1 0
// > ["b", "x"] 3
