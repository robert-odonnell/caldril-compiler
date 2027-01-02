// excludes: copying what the type does not show
export {};
const data = { visible: "a", hidden: "b" };
const part: { visible: string } = data;
const copy = { first: "x", ...part, last: "y" };
part.visible = "c";
console.log(Object.keys(copy).join(), copy.visible, part.visible);
// > first,visible,hidden,last a c
