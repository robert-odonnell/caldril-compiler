// spec: TS-ASSIGN-011(9), TS-OBJECT-005(1)
type Option = { readonly type: "a", readonly short?: string } | { readonly type: "b", readonly short?: string };
function read(option: Option) { console.log(option.short, "short" in option); }
read({ type: "a" });
read({ type: "b", short: "x" });
// > undefined false
// > x true
