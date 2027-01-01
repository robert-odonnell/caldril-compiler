// spec: TS-MODULE-009(14)
namespace X { export let z = 1; }
const alias = X;
console.log(X);
namespace X { export const a = 3; }
console.log(X);
X.z = 5;
console.log(alias, { get z() { throw new Error("not called"); } });
// > { z: 1 }
// > { z: 1, a: 3 }
// > { z: 5, a: 3 } { z: [Accessor] }
