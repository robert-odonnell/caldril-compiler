// excludes: accessors in object literals
export {};
const o = { first: "Ada", last: "L", get name() { return this.first + " " + this.last; }, set name(n: string) { [this.first, this.last] = n.split(" "); } };
o.name = "Grace H"; console.log(o.name, o.last);
// > Grace H H
