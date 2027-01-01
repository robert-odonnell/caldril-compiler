const token = {}
function fail() {throw token}
class A { field = fail() }
class B extends A { constructor() { super() } }
class C { constructor() { throw token } }
for(const ctor of [A,B,C]) {
    try { new ctor() } catch(e) { console.log(e === token) }
}
try { class D { static field = fail() } } catch(e) { console.log(e === token) }
try { Reflect.construct(Object, [], (()=>0) as any) } catch(e:any) { console.log(e.name) }
// > true
// > true
// > true
// > true
// > TypeError
