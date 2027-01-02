// excludes: JSX
// spec: CMP-HIL-006(50)
/** @jsxRuntime classic */
/** @jsx h */
declare namespace h {
    namespace JSX {
        type Element = string;
        interface IntrinsicElements { card: { id: string; active: boolean } }
    }
}
function h(tag: "card", props: { id: string; active: boolean }, child: string): string {
    return tag + ":" + props.id + ":" + props.active + ":" + child;
}
const text = <card id="a&amp;b" active>one &lt; two</card>;
console.log(text);
// > card:a&b:true:one < two
