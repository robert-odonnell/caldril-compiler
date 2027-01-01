// An annotation does not box a primitive.
function keep(value: {}): object { return value; }
const empty: object = {};
console.log(typeof keep(3), typeof keep(false), keep(empty) === empty);
// > number boolean true
