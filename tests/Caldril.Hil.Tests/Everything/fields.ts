// spec: CMP-HIL-006(7)
export {};
const existing = { a: 1 };
Object.assign(existing, { a: 2 });
Object.assign(existing, { b: 3 });
Object.defineProperty(existing, "b", { value: 4 });
function countFields() { return 1; }
Object.assign(countFields, { n: 1 });
Object.defineProperty(countFields, "n", { value: 2 });
class FieldLeft {}
class FieldRight {}
const FieldBase = FieldLeft;
class FieldChild extends FieldBase {}
class FieldChoice extends (true ? FieldLeft : FieldRight) {}
