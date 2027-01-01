// spec: TS-VALUE-001(2)
const holder: { w: string | null } = { w: "a" };
holder.w = "x";
const reset = (): void => { holder.w = null; };
reset();
const { w } = holder;
console.log(w);
// > null
