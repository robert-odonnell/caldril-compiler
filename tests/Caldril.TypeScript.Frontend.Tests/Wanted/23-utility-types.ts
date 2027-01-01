//# infer U extends a conditional type
interface Size { readonly kind: "size"; readonly value: number }
interface Name { readonly kind: "name"; readonly value: string }
type Value<T> = T extends { readonly value: infer V extends (T extends Size ? number : string) } ? V : never;
const size: Value<Size> = 4;
const name: Value<Name> = "door";
console.log(size, name);
//= 4 door
