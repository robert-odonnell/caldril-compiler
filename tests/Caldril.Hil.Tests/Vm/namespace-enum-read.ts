// spec: TS-MODULE-014(21)
namespace N { export enum E { A = 3 } }
console.log(N.E.A, N.E["A"]);
// > 3 3
