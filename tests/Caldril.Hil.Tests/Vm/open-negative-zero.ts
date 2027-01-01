// spec: TS-LIBRARY-011(26)
const values: unknown = [-0, 0];
console.log(values, JSON.stringify(values));
// > [-0, 0] [0,0]
