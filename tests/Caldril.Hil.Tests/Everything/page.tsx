declare namespace JSX { type Element = object; interface IntrinsicElements { [k: string]: any } }
declare const more: object, Box: any;
const x = 1;
export const page = <a-b c="d" e:f={x} g h={<i />} j=<k/> {...more}>
  text {x} {...[x]} {/* none */} <b>{"c"}</b> <Box.Lid<number> /> <Box.a.b /> <this.x /> <>a</>
</a-b>;
export const generic = <T,>(a: T) => a;
