/** @jsxRuntime classic */ /** @jsx ui.make */
const ui = { make(tag: string, props: any, ...children: any[]) { return [this === ui, tag, props, children] } };
const items = [2, 3];
console.log(<a {...{ n: 1 }}>{...items}</a>, <b>{...items}</b>);
// > [true, "a", { n: 1 }, [2, 3]] [true, "b", null, [2, 3]]
