// 10.5 Checks use the target after the trap has returned.
const locked = Object.freeze({x:1})
let count = 0
function invalid(f:()=>any) {
  try { f() } catch(e:any) { if(e instanceof TypeError) count++ }
}
const p:any = new Proxy(locked, {
  get:()=>2,set:()=>true,has:()=>false,deleteProperty:()=>true,
  ownKeys:()=>[],getOwnPropertyDescriptor:()=>({value:2,enumerable:true}),
  defineProperty:()=>true,getPrototypeOf:()=>null,setPrototypeOf:()=>true,isExtensible:()=>true
})
invalid(()=>p.x)
invalid(()=>p.x=3)
invalid(()=>"x" in p)
invalid(()=>delete p.x)
invalid(()=>Object.keys(p))
invalid(()=>Object.hasOwn(p,"x"))
invalid(()=>Object.defineProperty(p,"x",{value:3}))
invalid(()=>Object.getPrototypeOf(p))
invalid(()=>Reflect.setPrototypeOf(p,null))
invalid(()=>Object.isExtensible(p))
invalid(()=>Object.preventExtensions(new Proxy({},{preventExtensions:()=>true})))
invalid(()=>Reflect.ownKeys(new Proxy({},{ownKeys:()=>["a","a"]})))
invalid(()=>Reflect.defineProperty(new Proxy({},{defineProperty:()=>true}),"x",{configurable:false}))
const t = Object.defineProperty({}, "x", {writable:true})
invalid(()=>Reflect.defineProperty(new Proxy(t,{defineProperty:()=>true}),"x",{writable:false}))
invalid(()=>Object.hasOwn(new Proxy(t,{getOwnPropertyDescriptor:()=>({value:1})}),"x"))
const a = Proxy.revocable([], {})
console.log(Array.isArray(a.proxy),Object.prototype.toString.call(a.proxy))
a.revoke()
invalid(()=>Array.isArray(a.proxy))
console.log(count)
// > true [object Array]
// > 16
const target = {a:1}
const q = new Proxy(target, {defineProperty(t,k,d) {
  console.log(k,Object.keys(d).join())
  return Reflect.defineProperty(t,k,d)
}})
q.a=3
Object.freeze(q)
console.log(Object.isFrozen(target),q.a)
// > a value
// > a writable,configurable
// > true 3
