// Deferred import evaluation, GetModuleNamespace and GetModuleExportsList.
import defer * as later from "./give.mjs";
console.log(later.then, Object.prototype.toString.call(later));
console.log(later.value);
console.log((await import.defer("./give.mjs")) === later);
console.log((await import("./give.mjs")).then);
// > undefined [object Deferred Module]
// > loaded
// > 19
// > true
// > 9
