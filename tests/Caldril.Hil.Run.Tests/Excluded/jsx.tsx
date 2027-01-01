// excludes: JSX
/** @jsxRuntime classic */ /** @jsx h */
const h = (tag: any, props: any, ...inner: any[]): any => typeof tag === "function" ? tag({ ...props, inner }) : `<${tag}${Object.entries(props ?? {}).map(([k, v]) => ` ${k}=${v}`).join("")}>${inner.join("")}</${tag}>`;
const Button = (p: any) => <b size={p.size}>{p.inner}</b>; console.log(<Button size={2}>go {1 + 1}</Button>);
// > <b size=2>go ,2</b>
