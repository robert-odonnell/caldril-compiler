function joined(items: readonly unknown[]) { return items.join(); }
const entry: { toString?: () => string } = {};
console.log(joined([1, "end"]));
console.log(joined([entry]));
entry.toString = () => "custom";
console.log(joined([entry]));
// > 1,end
// > [object Object]
// > custom
