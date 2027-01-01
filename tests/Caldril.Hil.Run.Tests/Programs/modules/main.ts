import * as ns from "./bridge";
import { bump, n } from "./bridge";
console.log(ns.n, n);
bump();
console.log(ns.n, n, ns.alias);
// > loaded
// > 1 1
// > 2 2 2
// spec: TS-MODULE-009(21)
console.log(ns);
bump();
console.log(ns);
// > { alias: 2, bump: [Function], n: 2 }
// > { alias: 3, bump: [Function], n: 3 }
