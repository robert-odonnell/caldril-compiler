(globalThis as any).React = {
    createElement(tag: any, props: any, ...children: any[]) { return [tag,props,children] }
};
console.log(<a x={1}>hello<b/></a>);
// > ["a", { x: 1 }, ["hello", ["b", null, []]]]
