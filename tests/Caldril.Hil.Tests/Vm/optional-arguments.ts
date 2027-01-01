function search(list: string | string[], from?: number) {
    return list.lastIndexOf("x", from);
}
console.log(search("xx"), search(["x", "x"]), search(["x", "x"], 1));
// > 1 0 1
const list = [1, 1];
console.log(list.lastIndexOf(1), list.lastIndexOf(1, undefined));
// > 1 0
console.log(list.toSpliced(0, undefined).length, list.splice(0, undefined).length, list.splice(0).length);
// > 2 0 2
function cut(end?: number, fill?: string) {
    console.log([1, 2].slice(0, end).length, "ab".slice(0, end).padStart(3, fill));
}
cut();
cut(1, "-");
// > 2  ab
// > 1 --a
