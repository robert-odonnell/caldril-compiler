// spec: CMP-HIL-006(7)
export {};
const existing = { a: 1 };
Object.assign(existing, { a: 2 });
Object.assign(existing, { b: 3 }); // ban: adding an undeclared field
Object.defineProperty(existing, "b", { value: 4 }); // ban: adding an undeclared field
function countFields() { return 1; }
Object.assign(countFields, { n: 1 }); // ban: fields on functions
Object.defineProperty(countFields, "n", { value: 2 }); // ban: fields on functions
class FieldLeft {}
class FieldRight {}
const FieldBase = FieldLeft;
class FieldChild extends FieldBase {}
class FieldChoice extends (true ? FieldLeft : FieldRight) {} // ban: a base chosen at run time
