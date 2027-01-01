import * as all from "./export-values.ts";

function keys(object: object) { return Object.keys(object).join(); }
console.log(Object.keys(all).join(), keys(all), "toString" in all);
// > 10,2,a,z 10,2,a,z false

namespace Local {
    export const z = 0;
    export const a = 1;
}
console.log(Object.keys(Local).join(), "toString" in Local);
// > z,a true
