abstract class A { abstract a: number; declare only: number; empty?: number; static other?: number }
class B extends A { a = 2 }
console.log(Object.keys(new B()), Object.keys(A));
// > ["empty", "a"] ["other"]
